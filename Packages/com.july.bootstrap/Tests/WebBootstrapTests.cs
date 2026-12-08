using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Analytics;
using July.Arch;
using July.Launch;
using July.Logging;
using July.Persistence;
using July.Platform;
using July.Release;
using NUnit.Framework;
using UnityEngine;
using YooAsset;

namespace July.Bootstrap.Tests
{
    public sealed class WebBootstrapTests
    {
        private LaunchStoreTestConfig _projectConfig;

        [SetUp]
        public void SetUp() => _projectConfig = ScriptableObject.CreateInstance<LaunchStoreTestConfig>();

        [TearDown]
        public void TearDown()
        {
            PlatformPreferences.UseUnityPlayerPrefs();
            UnityEngine.Object.DestroyImmediate(_projectConfig);
        }

        [Test]
        public void EmbeddedAssembliesMode_SkipsLoadStartupAssembliesStepAndAcceptsEmptyAotList()
        {
            var arch = new ArchContext();
            try
            {
                arch.RegisterStore(new LaunchStore(_projectConfig));
                var pipeline = new LaunchPipeline();
                var config = CreateValidConfig(embedded: true);
                config.HotUpdate.AdditionalAotMetadataAssemblies = null;
                config.Resource.StartupDownloadTags = Array.Empty<string>();

                Bootstrap.Configure(pipeline, config, new RegistrarStepsTests.TestView(), generatedAotAssemblies: null);
                Assert.That(pipeline.Count, Is.EqualTo(9));
                Assert.Throws<InvalidOperationException>(() => pipeline.Add(new DummyStep()));

                // 3-arg convenience overload also works for embedded mode.
                var pipeline2 = new LaunchPipeline();
                Bootstrap.Configure(pipeline2, config, new RegistrarStepsTests.TestView());
                Assert.That(pipeline2.Count, Is.EqualTo(9));

                // 4-arg BootstrapOptions overload also works cleanly for embedded mode without AOT assembly list.
                var pipeline3 = new LaunchPipeline();
                Bootstrap.Configure(pipeline3, config, new RegistrarStepsTests.TestView(),
                    new BootstrapOptions { PlatformAdapter = new DefaultPlatformAdapter(5) });
                Assert.That(pipeline3.Count, Is.EqualTo(9));
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void HotUpdateMode_RemainsTenStepsAndRejectsNullAotAssemblies()
        {
            var arch = new ArchContext();
            try
            {
                arch.RegisterStore(new LaunchStore(_projectConfig));
                var config = CreateValidConfig(embedded: false);
                var pipeline = new LaunchPipeline();

                Assert.Throws<ArgumentNullException>(() =>
                    Bootstrap.Configure(pipeline, config, new RegistrarStepsTests.TestView(), generatedAotAssemblies: null));
                Assert.That(pipeline.Count, Is.Zero);

                // Calling the 4-arg BootstrapOptions overload in non-embedded mode fails fast because AOT assemblies are required.
                Assert.Throws<ArgumentNullException>(() =>
                    Bootstrap.Configure(pipeline, config, new RegistrarStepsTests.TestView(), new BootstrapOptions()));
                Assert.That(pipeline.Count, Is.Zero);
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void LocalConfigMode_NeverFetchesRemoteAndPublishesDefaultLaunchInfo()
        {
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: true, EPlayMode.WebPlayMode, isEditor: false), Is.False);
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: true, EPlayMode.HostPlayMode, isEditor: true), Is.False);
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: false, EPlayMode.WebPlayMode, isEditor: false), Is.True);
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: false, EPlayMode.EditorSimulateMode, isEditor: false), Is.True);
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: false, EPlayMode.EditorSimulateMode, isEditor: true), Is.False);
            Assert.That(FetchConfigStep.ShouldFetchRemote(useLocalConfig: false, EPlayMode.WebPlayMode, isEditor: true), Is.True);

            var arch = new ArchContext();
            try
            {
                var store = new LaunchStore(_projectConfig);
                arch.RegisterStore(store);
                var deployment = new DeploymentConfig
                {
                    Environment = ReleaseEnvironment.Prod,
                    UseLocalConfig = true,
                    CdnBaseUrl = string.Empty,
                    ConfigServerUrls = new ConfigServerUrls(),
                };
                var step = new FetchConfigStep(deployment, EPlayMode.WebPlayMode, LogChannel.All);
                var succeeded = step.ExecuteAsync(default).GetAwaiter().GetResult();

                Assert.That(succeeded, Is.True);
                Assert.That(store.Current.Env, Is.EqualTo(ReleaseEnvironment.Prod));
                Assert.That(store.Current.ServerUrl, Is.EqualTo(string.Empty));
                Assert.That(store.Current.RemoteUrl, Is.EqualTo(string.Empty));
                Assert.That(store.Current.PlanVersion, Is.EqualTo(Application.version));
                Assert.That(store.Current.IsAudit, Is.False);
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void LocalConfigMode_RespectsPreCancelledTokenWithoutPublishingLaunchInfo()
        {
            var arch = new ArchContext();
            using var cts = new CancellationTokenSource();
            try
            {
                var store = new LaunchStore(_projectConfig);
                arch.RegisterStore(store);
                cts.Cancel();

                var deployment = new DeploymentConfig { UseLocalConfig = true };
                var step = new FetchConfigStep(deployment, EPlayMode.WebPlayMode, LogChannel.All);
                Assert.Throws<OperationCanceledException>(() => step.ExecuteAsync(cts.Token).GetAwaiter().GetResult());
                Assert.Throws<InvalidOperationException>(() => { _ = store.Current; });
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void InitResourceStep_WebGLResolvesToWebPlayModeWithDefaultWebServerFileSystem()
        {
            foreach (var configured in new[] { EPlayMode.EditorSimulateMode, EPlayMode.OfflinePlayMode, EPlayMode.HostPlayMode, EPlayMode.WebPlayMode })
            {
                Assert.That(
                    InitResourceStep.ResolvePlayMode(configured, isEditor: false, isMiniGame: false, isWebGL: true),
                    Is.EqualTo(EPlayMode.WebPlayMode),
                    $"WebGL player must force WebPlayMode for {configured}");
            }

            Assert.That(
                InitResourceStep.ResolvePlayMode(EPlayMode.EditorSimulateMode, isEditor: true, isMiniGame: false, isWebGL: true),
                Is.EqualTo(EPlayMode.EditorSimulateMode));
            Assert.That(
                InitResourceStep.ResolvePlayMode(EPlayMode.EditorSimulateMode, isEditor: false, isMiniGame: false, isWebGL: false),
                Is.EqualTo(EPlayMode.OfflinePlayMode));

            var parameters = InitResourceStep.CreateWebServerInitializeParameters();
            Assert.That(parameters, Is.InstanceOf<WebPlayModeParameters>());
            var webParams = (WebPlayModeParameters)parameters;
            Assert.That(webParams.WebServerFileSystemParameters, Is.Not.Null);
            Assert.That(webParams.WebRemoteFileSystemParameters, Is.Null);
        }

        [Test]
        public void BootArchStep_AwaitsInjectedAsyncWebAdapterAndInstallsPreferencesBeforeSaveRestore()
        {
            var arch = new ArchContext();
            try
            {
                var sdkInitGate = new UniTaskCompletionSource();
                var memoryPrefs = new InMemoryPreferencesAdapter();
                memoryPrefs.SetString("Save_StarTree", "{\"cores\":99}");
                var webAdapter = new AsyncWebPlatformAdapter(sdkInitGate, memoryPrefs);

                var step = new BootArchStep(
                    new PlatformConfig(),
                    new AnalyticsStartupConfig { Enabled = false },
                    new DeploymentConfig { UseLocalConfig = true },
                    platformAdapter: webAdapter);

                var task = step.ExecuteAsync(default);
                Assert.That(task.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(webAdapter.ConfigureStarted, Is.True);
                Assert.That(webAdapter.PreferencesInstalled, Is.False);

                // Completing async Web SDK init installs the custom preferences adapter inside ConfigureAsync.
                sdkInitGate.TrySetResult();
                Assert.That(task.GetAwaiter().GetResult(), Is.True);
                Assert.That(webAdapter.PreferencesInstalled, Is.True);
                Assert.That(arch.GetSystem<IPlatformSystem>().PlatformType, Is.EqualTo(webAdapter.PlatformType));

                // Subsequent save system initialization reads from the adapter installed during BootArchStep.
                Assert.That(PlatformPreferences.GetString("Save_StarTree"), Is.EqualTo("{\"cores\":99}"));
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void BootArchStep_CancellationDuringInjectedAdapterConfigure_ShutsDownAdapter()
        {
            var arch = new ArchContext();
            using var cts = new CancellationTokenSource();
            try
            {
                var sdkInitGate = new UniTaskCompletionSource();
                var webAdapter = new AsyncWebPlatformAdapter(sdkInitGate, new InMemoryPreferencesAdapter());
                var step = new BootArchStep(
                    new PlatformConfig(),
                    new AnalyticsStartupConfig { Enabled = false },
                    new DeploymentConfig { UseLocalConfig = true },
                    platformAdapter: webAdapter);

                var task = step.ExecuteAsync(cts.Token);
                cts.Cancel();

                Assert.Throws<OperationCanceledException>(() => task.GetAwaiter().GetResult());
                Assert.That(webAdapter.ShutdownCalled, Is.True);
                Assert.That(webAdapter.PreferencesInstalled, Is.False);
            }
            finally { arch.Shutdown(); }
        }

        [Test]
        public void Analytics_OptionalChannelsProviderAndValidationBoundaries()
        {
            var previousProvider = BootstrapAnalytics.DefaultProvider;
            var arch = new ArchContext();
            try
            {
                BootstrapAnalytics.ResetDefaultProvider();

                // 1. Explicit channel injection works even when Analytics.Enabled is false and no provider exists.
                var customChannel = new RecordingAnalyticsChannel();
                var config = CreateValidConfig(embedded: true);
                config.Analytics.Enabled = false;
                var options = new BootstrapOptions { AnalyticsChannels = new IAnalyticsChannel[] { customChannel } };
                Assert.DoesNotThrow(() => config.Validate(options));

                var step = new BootArchStep(config.Platform, config.Analytics, config.Deployment,
                    analyticsChannels: options.AnalyticsChannels);
                Assert.That(step.ExecuteAsync(default).GetAwaiter().GetResult(), Is.True);
                Assert.That(customChannel.Initialized, Is.True);

                LaunchTelemetry.Report("boot_test");
                Assert.That(customChannel.TrackedEvents, Does.Contain("launch"));

                // 2. Null channel inside AnalyticsChannels is rejected at validation boundary.
                var invalidOptions = new BootstrapOptions { AnalyticsChannels = new IAnalyticsChannel[] { null } };
                Assert.Throws<ArgumentException>(() => config.Validate(invalidOptions));

                // 3. Enabled analytics without AppId/ServerUrl fails validation.
                config.Analytics.Enabled = true;
                config.Analytics.AppId = string.Empty;
                config.Analytics.ServerUrl = string.Empty;
                Assert.Throws<ArgumentException>(() => config.Validate());

                // 4. Enabled analytics with valid config but no provider fails fast.
                config.Analytics.AppId = "app-id";
                config.Analytics.ServerUrl = "https://analytics.example";
                Assert.DoesNotThrow(() => config.Validate());
                arch.Shutdown();

                arch = new ArchContext();
                var missingProviderStep = new BootArchStep(config.Platform, config.Analytics, config.Deployment);
                Assert.Throws<InvalidOperationException>(() => missingProviderStep.ExecuteAsync(default).GetAwaiter().GetResult());
                arch.Shutdown();

                // 5. Supplied IAnalyticsChannelProvider creates and initializes the channel cleanly.
                arch = new ArchContext();
                var providerChannel = new RecordingAnalyticsChannel();
                var provider = new StubAnalyticsProvider(providerChannel);
                var withProviderStep = new BootArchStep(config.Platform, config.Analytics, config.Deployment,
                    analyticsProvider: provider);
                Assert.That(withProviderStep.ExecuteAsync(default).GetAwaiter().GetResult(), Is.True);
                Assert.That(provider.ReceivedConfig, Is.SameAs(config.Analytics));
                Assert.That(providerChannel.Initialized, Is.True);
            }
            finally
            {
                arch.Shutdown();
                if (previousProvider != null) BootstrapAnalytics.RegisterDefaultProvider(previousProvider);
                else BootstrapAnalytics.ResetDefaultProvider();
            }
        }

        private static BootstrapConfig CreateValidConfig(bool embedded) => new()
        {
            Deployment = new DeploymentConfig { UseLocalConfig = true },
            Analytics = new AnalyticsStartupConfig { Enabled = false },
            HotUpdate = new HotUpdateConfig
            {
                EmbeddedAssemblies = embedded,
                RegistrarAssembly = "Game.Runtime",
                RegistrarType = "Game.HotUpdateRegistrar",
            }
        };

        private sealed class DummyStep : ILaunchStep
        {
            public string Name => "Dummy";
            public UniTask<bool> ExecuteAsync(CancellationToken ct) => UniTask.FromResult(true);
        }

        private sealed class AsyncWebPlatformAdapter : IPlatformAdapter
        {
            private readonly UniTaskCompletionSource _sdkReady;
            private readonly IPlatformPreferencesAdapter _preferences;
            public int PlatformType => 5;
            public bool ConfigureStarted { get; private set; }
            public bool PreferencesInstalled { get; private set; }
            public bool ShutdownCalled { get; private set; }

            public AsyncWebPlatformAdapter(UniTaskCompletionSource sdkReady, IPlatformPreferencesAdapter preferences)
            {
                _sdkReady = sdkReady;
                _preferences = preferences;
            }

            public async UniTask ConfigureAsync(PlatformServiceRegistry registry, CancellationToken cancellationToken)
            {
                ConfigureStarted = true;
                await _sdkReady.Task.AttachExternalCancellation(cancellationToken);
                PlatformPreferences.SetAdapter(_preferences);
                PreferencesInstalled = true;
                await new DefaultPlatformAdapter(PlatformType).ConfigureAsync(registry, cancellationToken);
            }

            public void VibrateShort(VibrateType type) { }
            public void VibrateLong() { }
            public void Shutdown() => ShutdownCalled = true;
        }

        private sealed class InMemoryPreferencesAdapter : IPlatformPreferencesAdapter
        {
            private readonly Dictionary<string, string> _strings = new(StringComparer.Ordinal);
            private readonly Dictionary<string, int> _ints = new(StringComparer.Ordinal);
            private readonly Dictionary<string, float> _floats = new(StringComparer.Ordinal);

            public string GetString(string key, string defaultValue = "") =>
                _strings.TryGetValue(key, out var value) ? value : defaultValue;
            public void SetString(string key, string value) => _strings[key] = value;
            public int GetInt(string key, int defaultValue = 0) =>
                _ints.TryGetValue(key, out var value) ? value : defaultValue;
            public void SetInt(string key, int value) => _ints[key] = value;
            public float GetFloat(string key, float defaultValue = 0f) =>
                _floats.TryGetValue(key, out var value) ? value : defaultValue;
            public void SetFloat(string key, float value) => _floats[key] = value;
            public bool HasKey(string key) => _strings.ContainsKey(key) || _ints.ContainsKey(key) || _floats.ContainsKey(key);
            public void DeleteKey(string key) { _strings.Remove(key); _ints.Remove(key); _floats.Remove(key); }
            public void DeleteAll() { _strings.Clear(); _ints.Clear(); _floats.Clear(); }
            public void Save() { }
        }

        private sealed class RecordingAnalyticsChannel : IAnalyticsChannel
        {
            public bool Initialized { get; private set; }
            public List<string> TrackedEvents { get; } = new();

            public void Initialize() => Initialized = true;
            public void Track(string eventName, Dictionary<string, object> parameters) => TrackedEvents.Add(eventName);
            public void SetUserId(string userId) { }
            public void SetUserProperties(Dictionary<string, object> properties) { }
            public void Flush() { }
            public void SetLogEnabled(bool enabled) { }
            public void Shutdown() => Initialized = false;
        }

        private sealed class StubAnalyticsProvider : IAnalyticsChannelProvider
        {
            private readonly IAnalyticsChannel _channel;
            public AnalyticsStartupConfig ReceivedConfig { get; private set; }

            public StubAnalyticsProvider(IAnalyticsChannel channel) => _channel = channel;

            public IAnalyticsChannel CreateChannel(AnalyticsStartupConfig config, ReleaseEnvironment resolvedEnvironment)
            {
                ReceivedConfig = config;
                return _channel;
            }
        }
    }
}
