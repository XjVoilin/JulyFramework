using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Analytics;
using July.Arch;
using July.Launch;
using July.Persistence;
using July.Platform;
using July.Release;
using July.UI;
using UnityEngine;

namespace July.Bootstrap
{
    internal sealed class BootArchStep : ILaunchStep
    {
        private readonly PlatformConfig _platform;
        private readonly AnalyticsStartupConfig _analytics;
        private readonly DeploymentConfig _deployment;
        private readonly IPlatformAdapter _platformAdapter;
        private readonly IReadOnlyList<IAnalyticsChannel> _analyticsChannels;
        private readonly IAnalyticsChannelProvider _analyticsProvider;
        public string Name => "Initialize Foundation";

        internal BootArchStep(
            PlatformConfig platform,
            AnalyticsStartupConfig analytics,
            DeploymentConfig deployment,
            IPlatformAdapter platformAdapter = null,
            IReadOnlyList<IAnalyticsChannel> analyticsChannels = null,
            IAnalyticsChannelProvider analyticsProvider = null)
        {
            _platform = platform;
            _analytics = analytics;
            _deployment = deployment;
            _platformAdapter = platformAdapter;
            _analyticsChannels = analyticsChannels;
            _analyticsProvider = analyticsProvider;
        }

        public async UniTask<bool> ExecuteAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            // 先设置默认本地存储，再由注入的 IPlatformAdapter.ConfigureAsync 按需异步初始化 SDK 并覆写适配器；
            // 整个过程在业务系统注册和 SaveSystem.OnInitializeAsync 存档恢复之前完成。
#if JULYGF_DY_MINIGAME
            PlatformPreferences.SetAdapter(new TikTokPreferencesAdapter());
#else
            PlatformPreferences.UseUnityPlayerPrefs();
#endif
            var arch = ArchContext.Current;
            arch.RegisterSystem(CreateAnalytics());
            var platform = new PlatformSystem(_platformAdapter ?? CreatePlatformAdapter());
            arch.RegisterSystem(platform);
            arch.RegisterSystem(new PlatformSafeAreaBridgeSystem(platform));
            await arch.InitializeAsync(ct);
            ct.ThrowIfCancellationRequested();
            return true;
        }

        private AnalyticsSystem CreateAnalytics()
        {
            if (_analyticsChannels != null && _analyticsChannels.Count > 0)
            {
                var system = new AnalyticsSystem();
                foreach (var channel in _analyticsChannels)
                    if (channel != null) system.RegisterChannel(channel);
                return system;
            }

            if (!_analytics.Enabled)
                return new AnalyticsSystem();

            var provider = _analyticsProvider ?? BootstrapAnalytics.DefaultProvider;
            if (provider == null)
                throw new InvalidOperationException(
                    "Analytics is enabled, but no analytics channel or provider is registered. " +
                    "Install com.july.analytics.thinkingdata or inject channels via BootstrapOptions.");

            var resolvedEnv = ReleaseConfigSnapshot.ResolveEnvironment(_deployment.Environment);
            var created = provider.CreateChannel(_analytics, resolvedEnv);
            return created != null ? new AnalyticsSystem(created) : new AnalyticsSystem();
        }

        private IPlatformAdapter CreatePlatformAdapter()
        {
#if JULYGF_WX_MINIGAME
            return new WeChatPlatformAdapter(3, _platform);
#elif JULYGF_DY_MINIGAME
            return new TikTokPlatformAdapter(4, _platform);
#else
            return new DefaultPlatformAdapter(1);
#endif
        }
    }

    internal sealed class PlatformSafeAreaBridgeSystem : SystemBase
    {
        private readonly IPlatformSystem _platform;
        internal PlatformSafeAreaBridgeSystem(IPlatformSystem platform) => _platform = platform;
        protected override UniTask OnInitializeAsync()
        {
            SafeAreaAdapter.SafeAreaOverride = () =>
                _platform.GetService<IDeviceService>()?.GetSafeArea() ?? Screen.safeArea;
            return UniTask.CompletedTask;
        }
        protected override void OnShutdown() => SafeAreaAdapter.SafeAreaOverride = null;
    }
}
