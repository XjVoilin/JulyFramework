using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Arch;
using July.Audio;
using July.Logging;
using UnityEngine;

namespace July.Platform.Web
{
    /// <summary>
    /// Default runtime pause & mute hook coordinating AudioListener, IAudioSystem, and Time.timeScale.
    /// Separates gameplay suspension (ad / blur / portal pause) from platform audio muting (CrazyGames muteAudio)
    /// so muting never freezes Time.timeScale and overlapping events never leak state.
    /// </summary>
    public sealed class UnityWebPortalPauseHook : IWebPortalPauseHook
    {
        private int _suspendDepth;
        private float _savedTimeScale = 1f;
        private bool _savedAudioListenerPause;

        private bool _portalAudioMuted;
        private float _savedAudioListenerVolume = 1f;

        private bool _masterMuteOverridden;
        private bool _savedMasterMuted;
        private bool _hadAudioSystem;

        public void SuspendForAdOrBlur()
        {
            _suspendDepth++;
            if (_suspendDepth == 1)
            {
                _savedTimeScale = Time.timeScale;
                _savedAudioListenerPause = AudioListener.pause;
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }

            SyncMasterAudioMute();
        }

        public void ResumeAfterAdOrFocus()
        {
            if (_suspendDepth <= 0) return;
            _suspendDepth--;
            if (_suspendDepth == 0)
            {
                Time.timeScale = _savedTimeScale;
                AudioListener.pause = _savedAudioListenerPause;
            }

            SyncMasterAudioMute();
        }

        public void SetPortalAudioMuted(bool muted)
        {
            if (_portalAudioMuted == muted) return;
            _portalAudioMuted = muted;

            if (_portalAudioMuted)
            {
                _savedAudioListenerVolume = AudioListener.volume;
                AudioListener.volume = 0f;
            }
            else
            {
                AudioListener.volume = _savedAudioListenerVolume;
            }

            SyncMasterAudioMute();
        }

        private void SyncMasterAudioMute()
        {
            var shouldMute = _suspendDepth > 0 || _portalAudioMuted;
            if (shouldMute == _masterMuteOverridden) return;

            var audio = ArchContext.Current?.TryGetSystem<IAudioSystem>();
            if (shouldMute)
            {
                _masterMuteOverridden = true;
                _hadAudioSystem = audio != null;
                if (audio != null)
                {
                    _savedMasterMuted = audio.IsMasterMuted;
                    audio.IsMasterMuted = true;
                }
            }
            else
            {
                _masterMuteOverridden = false;
                if (_hadAudioSystem && audio != null)
                    audio.IsMasterMuted = _savedMasterMuted;
                _hadAudioSystem = false;
            }
        }
    }

    /// <summary>
    /// Portal-agnostic safety shell enforcing reentrancy protection, interstitial cooldown,
    /// automatic audio/time suspension, browser focus & portal pause handling, platform muteAudio override,
    /// and JS callback timeout guard.
    /// </summary>
    public sealed class WebPortalService : IWebPortalService
    {
        private readonly IWebPortalDriver _driver;
        private readonly WebPortalOptions _options;
        private readonly IWebPortalPauseHook _pauseHook;
        private readonly Func<double> _clockSeconds;
        private readonly bool _listenApplicationFocus;

        private double _bootTimeSeconds;
        private double _lastInterstitialSeconds = double.NegativeInfinity;
        private bool _loadingNotified;
        private bool _isAdShowing;
        private bool _isGameplayActive;
        private bool _isBlurred;
        private bool _isPortalPaused;
        private bool _isPortalAudioMuted;
        private bool _isSuspended;
        private bool _isShutdown;

        public WebPortalKind PortalKind => _driver.Kind;
        public bool IsAdShowing => _isAdShowing;
        public bool IsGameplayActive => _isGameplayActive;
        public bool IsPortalAudioMuted => _isPortalAudioMuted;
        public bool IsPortalPaused => _isPortalPaused;

        public event Action<bool> PortalAudioMutedChanged;
        public event Action<bool> PortalPausedChanged;

        public WebPortalService(
            IWebPortalDriver driver,
            WebPortalOptions options = null,
            IWebPortalPauseHook pauseHook = null,
            Func<double> clockSeconds = null,
            bool listenApplicationFocus = true)
        {
            _driver = driver ?? throw new ArgumentNullException(nameof(driver));
            _options = options ?? WebPortalOptions.Default;
            _pauseHook = pauseHook ?? new UnityWebPortalPauseHook();
            _clockSeconds = clockSeconds ?? (() => Time.realtimeSinceStartupAsDouble);
            _listenApplicationFocus = listenApplicationFocus;
        }

        public void Init()
        {
            _bootTimeSeconds = _clockSeconds();
            _driver.PortalAudioMutedChanged += OnDriverPortalAudioMutedChanged;
            _driver.PortalPausedChanged += OnDriverPortalPausedChanged;
            if (_listenApplicationFocus)
                Application.focusChanged += OnApplicationFocusChanged;
        }

        public UniTask PostInitAsync()
        {
            return _driver.InitializeAsync(CancellationToken.None);
        }

        public void NotifyLoadingFinished()
        {
            if (_loadingNotified || _isShutdown) return;
            _loadingNotified = true;
            SafeInvoke(() => _driver.NotifyLoadingFinished(), nameof(NotifyLoadingFinished));
        }

        public void NotifyGameplayStart()
        {
            if (_isShutdown || _isGameplayActive) return;
            _isGameplayActive = true;
            if (!_isSuspended)
                SafeInvoke(() => _driver.NotifyGameplayStart(), nameof(NotifyGameplayStart));
        }

        public void NotifyGameplayStop()
        {
            if (_isShutdown || !_isGameplayActive) return;
            _isGameplayActive = false;
            if (!_isSuspended)
                SafeInvoke(() => _driver.NotifyGameplayStop(), nameof(NotifyGameplayStop));
        }

        public void NotifyHappyTime()
        {
            if (_isShutdown) return;
            SafeInvoke(() => _driver.NotifyHappyTime(), nameof(NotifyHappyTime));
        }

        public async UniTask<bool> ShowInterstitialAsync(CancellationToken ct = default)
        {
            if (_isShutdown || _isAdShowing) return false;

            var now = _clockSeconds();
            if (now - _bootTimeSeconds < _options.FirstInterstitialDelaySeconds)
            {
                JLogger.Log("[WebPortal] Interstitial skipped: within first-session grace period.");
                return false;
            }

            if (now - _lastInterstitialSeconds < _options.InterstitialCooldownSeconds)
            {
                JLogger.Log("[WebPortal] Interstitial skipped: within cooldown window.");
                return false;
            }

            var shown = await RunAdGuardedAsync(_driver.RequestInterstitialAsync, "Interstitial", ct);
            if (shown)
                _lastInterstitialSeconds = _clockSeconds();
            return shown;
        }

        public UniTask<bool> ShowRewardedAsync(CancellationToken ct = default)
        {
            if (_isShutdown || _isAdShowing) return UniTask.FromResult(false);
            return RunAdGuardedAsync(_driver.RequestRewardedAsync, "Rewarded", ct);
        }

        public void Shutdown()
        {
            if (_isShutdown) return;
            _isShutdown = true;
            _driver.PortalAudioMutedChanged -= OnDriverPortalAudioMutedChanged;
            _driver.PortalPausedChanged -= OnDriverPortalPausedChanged;
            if (_listenApplicationFocus)
                Application.focusChanged -= OnApplicationFocusChanged;

            _isAdShowing = false;
            _isBlurred = false;
            _isPortalPaused = false;
            if (_isSuspended)
            {
                _isSuspended = false;
                _pauseHook.ResumeAfterAdOrFocus();
            }

            if (_isPortalAudioMuted)
            {
                _isPortalAudioMuted = false;
                _pauseHook.SetPortalAudioMuted(false);
            }

            SafeInvoke(() => _driver.Shutdown(), nameof(Shutdown));
        }

        private async UniTask<bool> RunAdGuardedAsync(
            Func<CancellationToken, UniTask<bool>> driverCall,
            string label,
            CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return false;

            _isAdShowing = true;
            SyncSuspensionState("Ad");

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1f, _options.AdTimeoutSeconds)));
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
            try
            {
                return await driverCall(linkedCts.Token);
            }
            catch (OperationCanceledException)
            {
                if (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
                    JLogger.LogWarning($"[WebPortal] {label} ad timed out after {_options.AdTimeoutSeconds:F0}s (possible AdBlock).");
                return false;
            }
            catch (Exception ex)
            {
                JLogger.LogWarning($"[WebPortal] {label} ad failed safely: {ex.Message}");
                return false;
            }
            finally
            {
                _isAdShowing = false;
                if (!_isShutdown)
                    SyncSuspensionState("Ad");
            }
        }

        private void OnApplicationFocusChanged(bool hasFocus)
        {
            if (_isShutdown) return;
            var blurred = !hasFocus;
            if (_isBlurred == blurred) return;
            _isBlurred = blurred;
            SyncSuspensionState("Focus");
        }

        private void OnDriverPortalPausedChanged(bool paused)
        {
            if (_isShutdown || _isPortalPaused == paused) return;
            _isPortalPaused = paused;
            SyncSuspensionState("PortalPause");
            SafeInvoke(() => PortalPausedChanged?.Invoke(paused), nameof(PortalPausedChanged));
        }

        private void OnDriverPortalAudioMutedChanged(bool muted)
        {
            if (_isShutdown || _isPortalAudioMuted == muted) return;
            _isPortalAudioMuted = muted;
            _pauseHook.SetPortalAudioMuted(muted);
            SafeInvoke(() => PortalAudioMutedChanged?.Invoke(muted), nameof(PortalAudioMutedChanged));
        }

        private void SyncSuspensionState(string source)
        {
            var shouldSuspend = _isAdShowing || _isBlurred || _isPortalPaused;
            if (shouldSuspend == _isSuspended) return;

            _isSuspended = shouldSuspend;
            if (shouldSuspend)
            {
                if (_isGameplayActive)
                    SafeInvoke(() => _driver.NotifyGameplayStop(), $"GameplayStopOn{source}");
                _pauseHook.SuspendForAdOrBlur();
            }
            else
            {
                _pauseHook.ResumeAfterAdOrFocus();
                if (_isGameplayActive)
                    SafeInvoke(() => _driver.NotifyGameplayStart(), $"GameplayStartAfter{source}");
            }
        }

        private static void SafeInvoke(Action action, string label)
        {
            try { action(); }
            catch (Exception ex) { JLogger.LogWarning($"[WebPortal] {label} error: {ex.Message}"); }
        }
    }
}
