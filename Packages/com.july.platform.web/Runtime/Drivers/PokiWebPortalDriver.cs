using System;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace July.Platform.Web
{
    public sealed class PokiWebPortalDriver : IWebPortalDriver
    {
        public WebPortalKind Kind => WebPortalKind.Poki;
        public event Action<bool> PortalAudioMutedChanged { add { } remove { } }
        public event Action<bool> PortalPausedChanged { add { } remove { } }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void JulyPoki_Init(string goName);
        [DllImport("__Internal")] private static extern void JulyPoki_LoadingFinished();
        [DllImport("__Internal")] private static extern void JulyPoki_GameplayStart();
        [DllImport("__Internal")] private static extern void JulyPoki_GameplayStop();
        [DllImport("__Internal")] private static extern void JulyPoki_CommercialBreak(string goName);
        [DllImport("__Internal")] private static extern void JulyPoki_RewardedBreak(string goName);
#endif

        public UniTask InitializeAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            var task = receiver.WaitInitAsync(ct);
            JulyPoki_Init(WebPortalCallbackReceiver.GameObjectName);
            return task.AsUniTask();
#else
            return UniTask.CompletedTask;
#endif
        }

        public void NotifyLoadingFinished()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyPoki_LoadingFinished();
#endif
        }

        public void NotifyGameplayStart()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyPoki_GameplayStart();
#endif
        }

        public void NotifyGameplayStop()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            JulyPoki_GameplayStop();
#endif
        }

        public void NotifyHappyTime() { /* Poki SDK does not define happytime */ }

        public UniTask<bool> RequestInterstitialAsync(CancellationToken ct)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var receiver = WebPortalCallbackReceiver.EnsureInstance();
            var task = receiver.WaitAdResultAsync(ct);
            JulyPoki_CommercialBreak(WebPortalCallbackReceiver.GameObjectName);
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
            JulyPoki_RewardedBreak(WebPortalCallbackReceiver.GameObjectName);
            return task;
#else
            return UniTask.FromResult(false);
#endif
        }

        public void Shutdown() { }
    }
}
