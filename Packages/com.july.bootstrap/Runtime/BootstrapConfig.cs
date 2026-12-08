using System;
using July.Logging;
using July.Platform;
using July.Release;
using YooAsset;
using UnityEngine;

namespace July.Bootstrap
{
    /// <summary>标准启动配置组合，直接持有各模块的配置，无需项目额外映射。</summary>
    [Serializable]
    public sealed class BootstrapConfig
    {
        [InspectorName("部署配置")]
        public DeploymentConfig Deployment = new();
        public AnalyticsStartupConfig Analytics = new();
        public PlatformConfig Platform = new();
        public ResourceStartupConfig Resource = new();
        public HotUpdateConfig HotUpdate = new();
        public LogChannel EnabledLogChannels = LogChannel.All;

        internal void Validate(BootstrapOptions options = null)
        {
            if (Deployment == null || Deployment.ConfigServerUrls == null || Analytics == null || Platform == null ||
                Resource == null || Resource.StartupDownloadTags == null || HotUpdate == null)
                throw new ArgumentException("Bootstrap configuration sections must be assigned.");
            if (!Enum.IsDefined(typeof(ReleaseEnvironment), Deployment.Environment))
                throw new ArgumentException("Unknown release environment.");
            if (options?.AnalyticsChannels != null)
            {
                foreach (var channel in options.AnalyticsChannels)
                    if (channel == null) throw new ArgumentException("Analytics channels cannot contain null.");
            }
            var hasExplicitAnalytics = options?.AnalyticsChannels != null && options.AnalyticsChannels.Count > 0;
            if (!hasExplicitAnalytics && Analytics.Enabled &&
                (string.IsNullOrWhiteSpace(Analytics.AppId) || string.IsNullOrWhiteSpace(Analytics.ServerUrl)))
                throw new ArgumentException("Enabled analytics requires AppId and ServerUrl.");
            if (Resource.PlayMode != EPlayMode.EditorSimulateMode && Resource.PlayMode != EPlayMode.OfflinePlayMode &&
                Resource.PlayMode != EPlayMode.HostPlayMode && Resource.PlayMode != EPlayMode.WebPlayMode)
                throw new ArgumentException("Unsupported standard resource play mode.");
            if (string.IsNullOrWhiteSpace(Resource.PackageName))
                throw new ArgumentException("Resource package name is required.");
            var tags = HotUpdate.EmbeddedAssemblies ? Resource.StartupDownloadTags : Resource.RequiredDownloadTags;
            foreach (var tag in tags)
                if (string.IsNullOrWhiteSpace(tag)) throw new ArgumentException("Startup resource tags cannot be empty.");
            if (string.IsNullOrWhiteSpace(HotUpdate.RegistrarAssembly) || string.IsNullOrWhiteSpace(HotUpdate.RegistrarType))
                throw new ArgumentException("Registrar assembly and type are required.");
            if (!HotUpdate.EmbeddedAssemblies)
                BootstrapAssemblyLoader.Normalize(HotUpdate.AdditionalAotMetadataAssemblies);
        }
    }

}
