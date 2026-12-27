using System;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace July.Platform.Web
{
    public sealed class CrazyGamesWebPortalDriver : IWebPortalDriver
    {
        public WebPortalKind Kind => WebPortalKind.CrazyGames;

#if UNITY_WEBGL && !UNITY_EDITOR
        public event Action<bool> PortalAudioMutedChanged;
#else
        public event Action<bool> PortalAudioMutedChanged { add { } remove { } }
#endif
        public event Action<bool> PortalPausedChanged { add { } remove { } }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void JulyCG_Init(string goName);
        [DllImport("__Internal")] private static extern void JulyCG_LoadingStop();
        [DllImport("__Internal")] private static extern void JulyCG_GameplayStart();
        [DllImport("__Internal")] private static extern void JulyCG_GameplayStop();
        [DllImport("__Internal")] private static extern void JulyCG_HappyTime();
        [DllImport("__Internal")] private static extern void JulyCG_RequestAd(string goName, string adType);
        [DllImport("__Internal")] private static extern void JulyCG_Shutdown();

        private WebPortalCallbackReceiver _subscribedReceiver;
#endif

        public UniTask InitializeAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            BindReceiver(receiver);
            var task = receiver.WaitInitAsync(ct);
            JulyCG_Init(WebPortalCallbackReceiver.GameObjectName);
            return task.AsUniTask();
#else
            return UniTask.CompletedTask;
#endif
        }

        public void NotifyLoadingFinished()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyCG_LoadingStop();
#endif
        }

        public void NotifyGameplayStart()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyCG_GameplayStart();
#endif
        }

        public void NotifyGameplayStop()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyCG_GameplayStop();
#endif
        }

        public void NotifyHappyTime()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyCG_HappyTime();
#endif
        }

        public UniTask<bool> RequestInterstitialAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            var task = receiver.WaitAdResultAsync(ct);
            JulyCG_RequestAd(WebPortalCallbackReceiver.GameObjectName, "midgame");
            return task;
#else
            return UniTask.FromResult(false);
#endif
        }

        public UniTask<bool> RequestRewardedAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            var task = receiver.WaitAdResultAsync(ct);
            JulyCG_RequestAd(WebPortalCallbackReceiver.GameObjectName, "rewarded");
            return task;
#else
            return UniTask.FromResult(false);
#endif
        }

        public void Shutdown()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            UnbindReceiver();
            JulyCG_Shutdown();
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void BindReceiver(WebPortalCallbackReceiver receiver)
        {
            if (_subscribedReceiver == receiver) return;
            UnbindReceiver();
            _subscribedReceiver = receiver;
            if (_subscribedReceiver != null)
                _subscribedReceiver.PortalAudioMutedChanged += HandlePortalAudioMutedChanged;
        }

        private void UnbindReceiver()
        {
            if (_subscribedReceiver == null) return;
            _subscribedReceiver.PortalAudioMutedChanged -= HandlePortalAudioMutedChanged;
            _subscribedReceiver = null;
        }

        private void HandlePortalAudioMutedChanged(bool muted)
        {
            PortalAudioMutedChanged?.Invoke(muted);
        }
#endif
    }
}
