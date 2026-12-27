using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace July.Platform.Web
{
    /// <summary>itch.io web embed driver (no ad SDK; clean no-op callbacks).</summary>
    public sealed class ItchWebPortalDriver : IWebPortalDriver
    {
        public WebPortalKind Kind => WebPortalKind.Itch;
        public event Action<bool> PortalAudioMutedChanged { add { } remove { } }
        public event Action<bool> PortalPausedChanged { add { } remove { } }
        public UniTask InitializeAsync(CancellationToken ct) => UniTask.CompletedTask;
        public void NotifyLoadingFinished() { }
        public void NotifyGameplayStart() { }
        public void NotifyGameplayStop() { }
        public void NotifyHappyTime() { }
        public UniTask<bool> RequestInterstitialAsync(CancellationToken ct) => UniTask.FromResult(false);
        public UniTask<bool> RequestRewardedAsync(CancellationToken ct) => UniTask.FromResult(false);
        public void Shutdown() { }
    }
}
