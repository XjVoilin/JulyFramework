using System;
using System.Collections.Generic;
using July.Analytics;
using July.Platform;
using July.Release;

namespace July.Bootstrap
{
    /// <summary>可序列化的统计启动配置，不绑定具体第三方 SDK 包。</summary>
    [Serializable]
    public sealed class AnalyticsStartupConfig
    {
        public bool Enabled;
        public string AppId = string.Empty;
        public string ServerUrl = string.Empty;
        public bool EnableLog = true;
    }

    /// <summary>按启动配置创建统计通道的提供者接口（例如可选的 ThinkingData 桥接包）。</summary>
    public interface IAnalyticsChannelProvider
    {
        IAnalyticsChannel CreateChannel(AnalyticsStartupConfig config, ReleaseEnvironment resolvedEnvironment);
    }

    /// <summary>可选统计提供者注册表，使 Bootstrap 无需硬依赖任何具体统计 SDK。</summary>
    public static class BootstrapAnalytics
    {
        public static IAnalyticsChannelProvider DefaultProvider { get; private set; }

        public static void RegisterDefaultProvider(IAnalyticsChannelProvider provider)
            => DefaultProvider = provider ?? throw new ArgumentNullException(nameof(provider));

        internal static void ResetDefaultProvider() => DefaultProvider = null;
    }

    /// <summary>启动流水线的可选运行时注入项；所有字段均可留空以沿用框架默认行为。</summary>
    public sealed class BootstrapOptions
    {
        /// <summary>可选：覆盖默认按宏选型的平台适配器。BootArchStep 会异步等待其 ConfigureAsync，早于业务系统与存档恢复。</summary>
        public IPlatformAdapter PlatformAdapter { get; set; }

        /// <summary>可选：显式注入统计通道；非空时直接注册到 AnalyticsSystem，不要求配置 AppId/ServerUrl。</summary>
        public IReadOnlyList<IAnalyticsChannel> AnalyticsChannels { get; set; }

        /// <summary>可选：覆盖默认统计通道提供者（仅在未显式注入 AnalyticsChannels 且 Analytics.Enabled 为 true 时使用）。</summary>
        public IAnalyticsChannelProvider AnalyticsChannelProvider { get; set; }
    }
}
