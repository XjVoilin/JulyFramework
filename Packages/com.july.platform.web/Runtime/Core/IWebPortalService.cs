using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace July.Platform.Web
{
    /// <summary>
    /// Business-facing contract for overseas WebGL portals (Yandex / CrazyGames / Poki / itch.io).
    /// Gameplay code calls ONLY these methods and never touches portal-specific JS SDKs directly.
    /// </summary>
    public interface IWebPortalService : IPlatformService
    {
        WebPortalKind PortalKind { get; }
        bool IsAdShowing { get; }
        bool IsGameplayActive { get; }

        /// <summary>
        /// True when the host portal requests global audio muting (e.g. CrazyGames SDK settings.muteAudio).
        /// Takes priority over in-game audio preferences.
        /// </summary>
        bool IsPortalAudioMuted { get; }

        /// <summary>
        /// True when the host portal requests gameplay suspension (e.g. Yandex game_api_pause).
        /// </summary>
        bool IsPortalPaused { get; }

        event Action<bool> PortalAudioMutedChanged;
        event Action<bool> PortalPausedChanged;

        void NotifyLoadingFinished();
        void NotifyGameplayStart();
        void NotifyGameplayStop();
        void NotifyHappyTime();

        /// <summary>
        /// Shows a midgame / interstitial ad if cooldown & grace period allow.
        /// Returns true if shown, false if skipped by cooldown, blocked, or failed. Never throws on ad error.
        /// </summary>
        UniTask<bool> ShowInterstitialAsync(CancellationToken ct = default);

        /// <summary>
        /// Shows a voluntary rewarded video ad.
        /// Returns true ONLY when the player completed the ad and earned the reward.
        /// </summary>
        UniTask<bool> ShowRewardedAsync(CancellationToken ct = default);
    }

    /// <summary>Low-level portal driver implemented per platform (Mock, Itch, CrazyGames, Poki, Yandex).</summary>
    public interface IWebPortalDriver
    {
        WebPortalKind Kind { get; }
        event Action<bool> PortalAudioMutedChanged;
        event Action<bool> PortalPausedChanged;
        UniTask InitializeAsync(CancellationToken ct);
        void NotifyLoadingFinished();
        void NotifyGameplayStart();
        void NotifyGameplayStop();
        void NotifyHappyTime();
        UniTask<bool> RequestInterstitialAsync(CancellationToken ct);
        UniTask<bool> RequestRewardedAsync(CancellationToken ct);
        void Shutdown();
    }

    /// <summary>Cross-cutting audio & time suspension hook (injectable for pure unit tests).</summary>
    public interface IWebPortalPauseHook
    {
        void SuspendForAdOrBlur();
        void ResumeAfterAdOrFocus();
        void SetPortalAudioMuted(bool muted);
    }
}
