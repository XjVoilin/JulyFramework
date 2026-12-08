using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Launch;
using July.Config;
using July.Logging;
using July.Release;
using YooAsset;

namespace July.Bootstrap
{
    internal sealed class FetchConfigStep : ILaunchStep
    {
        private readonly DeploymentConfig _config;
        private readonly EPlayMode _playMode;
        private readonly LogChannel _logChannels;
        public string Name => "Fetch Config";
        internal FetchConfigStep(DeploymentConfig config, EPlayMode playMode, LogChannel logChannels)
        { _config = config; _playMode = playMode; _logChannels = logChannels; }

        public async UniTask<bool> ExecuteAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var config = _config;
#if JULYGF_DY_MINIGAME && !JULYGF_WX_MINIGAME
            const string platform = PlatformKeys.TikTok;
#elif UNITY_WEBGL && !UNITY_EDITOR && !JULYGF_WX_MINIGAME
            const string platform = PlatformKeys.Web;
#else
            const string platform = PlatformKeys.WeChat;
#endif
            var snapshot = new ReleaseConfigSnapshot(config.Environment, config.CdnBaseUrl, config.ConfigServerUrls.Get, platform);
#if UNITY_EDITOR
            var remote = ShouldFetchRemote(config.UseLocalConfig, _playMode, isEditor: true);
#else
            var remote = ShouldFetchRemote(config.UseLocalConfig, _playMode, isEditor: false);
#endif
            if (remote && !snapshot.TryApplyCached(WebGLConfigCache.GetCachedJson()))
            {
                try { await snapshot.FetchAsync(cancellationToken: ct); }
                catch (InvalidOperationException error)
                {
                    ct.ThrowIfCancellationRequested();
                    JLogger.LogError($"[FetchConfig] {error}");
                    return false;
                }
            }
            else if (!remote) snapshot.FillDefaults();
            ct.ThrowIfCancellationRequested();
            var result = new LaunchInfo(snapshot.Env, snapshot.ServerUrl, snapshot.PlanVersion,
                snapshot.IsAudit, remote ? snapshot.GetRemoteMainURL() : string.Empty);
            July.Arch.ArchContext.Current.GetStore<LaunchStore>().SetResult(result);
            JLogger.InitLogChannels(_logChannels);
            return true;
        }

        internal static bool ShouldFetchRemote(bool useLocalConfig, EPlayMode playMode, bool isEditor)
        {
            if (useLocalConfig) return false;
            return !isEditor || playMode == EPlayMode.HostPlayMode || playMode == EPlayMode.WebPlayMode;
        }
    }
}
