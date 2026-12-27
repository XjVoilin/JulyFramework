using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Logging;

namespace July.Platform.Web
{
    public sealed class MockWebPortalDriver : IWebPortalDriver
    {
        private readonly WebPortalOptions _options;

        public WebPortalKind Kind => WebPortalKind.Mock;

        public event Action<bool> PortalAudioMutedChanged;
        public event Action<bool> PortalPausedChanged;

        public MockWebPortalDriver(WebPortalOptions options = null)
        {
            _options = options ?? WebPortalOptions.Default;
        }

        public UniTask InitializeAsync(CancellationToken ct)
        {
            JLogger.Log("[WebPortal:Mock] Initialized.");
            return UniTask.CompletedTask;
        }

        public void SimulatePortalAudioMuted(bool muted) => PortalAudioMutedChanged?.Invoke(muted);
        public void SimulatePortalPaused(bool paused) => PortalPausedChanged?.Invoke(paused);

        public void NotifyLoadingFinished() => JLogger.Log("[WebPortal:Mock] LoadingFinished");
        public void NotifyGameplayStart() => JLogger.Log("[WebPortal:Mock] GameplayStart");
        public void NotifyGameplayStop() => JLogger.Log("[WebPortal:Mock] GameplayStop");
        public void NotifyHappyTime() => JLogger.Log("[WebPortal:Mock] HappyTime");

        public async UniTask<bool> RequestInterstitialAsync(CancellationToken ct)
        {
            if (_options.MockAdDelaySeconds > 0f)
                await UniTask.Delay(TimeSpan.FromSeconds(_options.MockAdDelaySeconds), ignoreTimeScale: true, cancellationToken: ct);
            var ok = _options.MockBehavior != WebPortalMockBehavior.AdLoadFailed;
            JLogger.Log($"[WebPortal:Mock] Interstitial -> {ok}");
            return ok;
        }

        public async UniTask<bool> RequestRewardedAsync(CancellationToken ct)
        {
            if (_options.MockAdDelaySeconds > 0f)
                await UniTask.Delay(TimeSpan.FromSeconds(_options.MockAdDelaySeconds), ignoreTimeScale: true, cancellationToken: ct);
            var ok = _options.MockBehavior == WebPortalMockBehavior.AlwaysComplete;
            JLogger.Log($"[WebPortal:Mock] Rewarded -> {ok} (behavior={_options.MockBehavior})");
            return ok;
        }

        public void Shutdown() { }
    }
}
