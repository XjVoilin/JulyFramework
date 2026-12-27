using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace July.Platform.Web
{
    /// <summary>
    /// Persistent GameObject receiver used by WebGL .jslib plugins to route async SDK callbacks
    /// back into managed C# UniTasks & lifecycle events via SendMessage("__JulyWebPortalBridge", ...).
    /// </summary>
    internal sealed class WebPortalCallbackReceiver : MonoBehaviour
    {
        public const string GameObjectName = "__JulyWebPortalBridge";

        private static WebPortalCallbackReceiver _instance;
        private UniTaskCompletionSource<bool> _pendingInit;
        private UniTaskCompletionSource<bool> _pendingAd;

        public event Action<bool> PortalAudioMutedChanged;
        public event Action<bool> PortalPausedChanged;

        public static WebPortalCallbackReceiver EnsureInstance()
        {
            if (_instance != null) return _instance;
            var go = new GameObject(GameObjectName);
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WebPortalCallbackReceiver>();
            return _instance;
        }

        public static WebPortalCallbackReceiver Current => _instance;

        public UniTask<bool> WaitInitAsync(CancellationToken ct)
        {
            _pendingInit?.TrySetCanceled();
            var tcs = new UniTaskCompletionSource<bool>();
            _pendingInit = tcs;
            return WaitWithCancelAsync(tcs, ct, () => { if (_pendingInit == tcs) _pendingInit = null; });
        }

        public UniTask<bool> WaitAdResultAsync(CancellationToken ct)
        {
            _pendingAd?.TrySetCanceled();
            var tcs = new UniTaskCompletionSource<bool>();
            _pendingAd = tcs;
            return WaitWithCancelAsync(tcs, ct, () => { if (_pendingAd == tcs) _pendingAd = null; });
        }

        // Invoked from .jslib via SendMessage("__JulyWebPortalBridge", "OnPortalInitResult", "1"|"0")
        public void OnPortalInitResult(string result)
        {
            var tcs = _pendingInit;
            _pendingInit = null;
            tcs?.TrySetResult(result == "1");
        }

        // Invoked from .jslib via SendMessage("__JulyWebPortalBridge", "OnAdResult", "1"|"0")
        public void OnAdResult(string result)
        {
            var tcs = _pendingAd;
            _pendingAd = null;
            tcs?.TrySetResult(result == "1");
        }

        // Invoked from .jslib via SendMessage("__JulyWebPortalBridge", "OnPortalAudioMuteChanged", "1"|"0")
        public void OnPortalAudioMuteChanged(string value)
        {
            PortalAudioMutedChanged?.Invoke(value == "1");
        }

        // Invoked from .jslib via SendMessage("__JulyWebPortalBridge", "OnPortalPauseChanged", "1"|"0")
        public void OnPortalPauseChanged(string value)
        {
            PortalPausedChanged?.Invoke(value == "1");
        }

        private static async UniTask<bool> WaitWithCancelAsync(
            UniTaskCompletionSource<bool> tcs,
            CancellationToken ct,
            Action cleanup)
        {
            using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
            try { return await tcs.Task; }
            finally { cleanup(); }
        }

        private void OnDestroy()
        {
            _pendingInit?.TrySetCanceled();
            _pendingAd?.TrySetCanceled();
            PortalAudioMutedChanged = null;
            PortalPausedChanged = null;
            if (_instance == this) _instance = null;
        }
    }
}
