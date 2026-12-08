using July.Analytics;
using July.Release;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]

namespace July.Bootstrap
{
    /// <summary>
    /// 可选 ThinkingData 统计桥接：仅当项目安装了 com.july.analytics.thinkingdata 时编译并自动注册。
    /// 卸载该包后本程序集由 defineConstraints 自动跳过，不阻塞业务工程编译。
    /// </summary>
    [Preserve]
    internal sealed class ThinkingDataBootstrapChannelProvider : IAnalyticsChannelProvider
    {
        [Preserve]
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            BootstrapAnalytics.RegisterDefaultProvider(new ThinkingDataBootstrapChannelProvider());
        }

        public IAnalyticsChannel CreateChannel(AnalyticsStartupConfig config, ReleaseEnvironment resolvedEnvironment)
        {
            var options = new ThinkingDataOptions(config.AppId, config.ServerUrl)
            {
                IsProduction = resolvedEnvironment == ReleaseEnvironment.Prod,
                ForwardUnityErrors = true,
#if JULYGF_DEBUG
                EnableLog = config.EnableLog,
#else
                EnableLog = false,
#endif
            };
            return new ThinkingDataChannel(options);
        }
    }
}
