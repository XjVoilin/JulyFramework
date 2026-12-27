using System;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace July.Platform.Web
{
    public sealed class YandexWebPortalDriver : IWebPortalDriver
    {
        public WebPortalKind Kind => WebPortalKind.Yandex;

        public event Action<bool> PortalAudioMutedChanged { add { } remove { } }
#if UNITY_WEBGL && !UNITY_EDITOR
        public event Action<bool> PortalPausedChanged;
#else
        public event Action<bool> PortalPausedChanged { add { } remove { } }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void JulyYandex_Init(string goName);
        [DllImport("__Internal")] private static extern void JulyYandex_LoadingReady();
        [DllImport("__Internal")] private static extern void JulyYandex_GameplayStart();
        [DllImport("__Internal")] private static extern void JulyYandex_GameplayStop();
        [DllImport("__Internal")] private static extern void JulyYandex_ShowFullscreenAd(string goName);
        [DllImport("__Internal")] private static extern void JulyYandex_ShowRewardedAd(string goName);
        [DllImport("__Internal")] private static extern void JulyYandex_Shutdown();

        private WebPortalCallbackReceiver _subscribedReceiver;
#endif

        public UniTask InitializeAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            BindReceiver(receiver);
            var task = receiver.WaitInitAsync(ct);
            JulyYandex_Init(WebPortalCallbackReceiver.GameObjectName);
            return task.AsUniTask();
#else
            return UniTask.CompletedTask;
#endif
        }

        public void NotifyLoadingFinished()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyYandex_LoadingReady();
#endif
        }

        public void NotifyGameplayStart()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyYandex_GameplayStart();
#endif
        }

        public void NotifyGameplayStop()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyYandex_GameplayStop();
#endif
        }

        public void NotifyHappyTime() { /* Yandex SDK does not define happytime */ }

        public UniTask<bool> RequestInterstitialAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            var task = receiver.WaitAdResultAsync(ct);
            JulyYandex_ShowFullscreenAd(WebPortalCallbackReceiver.GameObjectName);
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
            JulyYandex_ShowRewardedAd(WebPortalCallbackReceiver.GameObjectName);
            return task;
#else
            return UniTask.FromResult(false);
#endif
        }

        public void Shutdown()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            UnbindReceiver();
            JulyYandex_Shutdown();
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void BindReceiver(WebPortalCallbackReceiver receiver)
        {
            if (_subscribedReceiver == receiver) return;
            UnbindReceiver();
            _subscribedReceiver = receiver;
            if (_subscribedReceiver != null)
                _subscribedReceiver.PortalPausedChanged += HandlePortalPausedChanged;
        }

        private void UnbindReceiver()
        {
            if (_subscribedReceiver == null) return;
            _subscribedReceiver.PortalPausedChanged -= HandlePortalPausedChanged;
            _subscribedReceiver = null;
        }

        private void HandlePortalPausedChanged(bool paused)
        {
            PortalPausedChanged?.Invoke(paused);
        }
#endif
    }
}
