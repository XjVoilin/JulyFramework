using System;
using System.IO;
using System.Linq;
using July.Build;
using July.Release;
using July.Release.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;
using BuildContext = July.Release.Editor.BuildContext;
using BuildStep = July.Release.Editor.BuildStep;

namespace July.Release.Tests
{
    public sealed class WebReleaseTests
    {
        private string _tempDir;
        private BuildConfig _config;
        private MinimalRuntimeConfig _runtime;
        private AssetBundleCollectorSetting _collectors;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "JulyWebReleaseTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            _config = ScriptableObject.CreateInstance<BuildConfig>();
            _runtime = ScriptableObject.CreateInstance<MinimalRuntimeConfig>();
            _collectors = ScriptableObject.CreateInstance<AssetBundleCollectorSetting>();
            _config.bootConfig = _runtime;
            _config.collectorSettings = _collectors;
            _config.cloudUrl = string.Empty;
            _config.aot.sourceDirectory = "missing-aot-dir";
            _collectors.Packages.Add(new AssetBundleCollectorPackage { PackageName = "DefaultPackage" });
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            UnityEngine.Object.DestroyImmediate(_config);
            UnityEngine.Object.DestroyImmediate(_runtime);
            UnityEngine.Object.DestroyImmediate(_collectors);
        }

        [Test]
        public void PlatformKeysAndDefineMap_IncludeWebWithoutMiniGameDefines()
        {
            CollectionAssert.Contains(PlatformKeys.Options, PlatformKeys.Web);
            Assert.IsTrue(PlatformPreparation.PlatformDefineMap.TryGetValue(PlatformKeys.Web, out var webDefines));
            Assert.IsEmpty(webDefines);
            Assert.AreEqual(BuildTarget.WebGL, PlatformPreparation.GetBuildTarget(PlatformKeys.Web));
            Assert.AreEqual(BuildTargetGroup.WebGL, PlatformPreparation.GetBuildTargetGroup(PlatformKeys.Web));

            var releaseDefines = PlatformPreparation.GetExpectedDefines(new[] { "CUSTOM_DEFINE" }, PlatformKeys.Web, debug: false);
            CollectionAssert.AreEqual(new[] { "CUSTOM_DEFINE" }, releaseDefines);
            Assert.IsFalse(releaseDefines.Any(d => d.Contains("MINIGAME")));
            Assert.IsFalse(releaseDefines.Contains("JULYGF_DEBUG"));

            var debugDefines = PlatformPreparation.GetExpectedDefines(new[] { "CUSTOM_DEFINE" }, PlatformKeys.Web, debug: true);
            CollectionAssert.AreEqual(new[] { "CUSTOM_DEFINE", "JULYGF_DEBUG" }, debugDefines);
        }

        [Test]
        public void WebBuildPreset_SkipsHybridClrAotUploadMiniGameAndTuanjieSteps()
        {
            var steps = PipelinePresets.WebBuild();
            CollectionAssert.AreEqual(new[]
            {
                "ReleaseConfigurationStep",
                "PlatformDefinesValidationStep",
                "AssetBundleBuildStep",
                "WebPlayerBuildStep",
            }, steps.Select(s => s.GetType().Name));

            var abStep = steps.OfType<AssetBundleBuildStep>().Single();
            Assert.AreEqual(AssetBundleOutputMode.StreamingAssets, abStep.OutputMode);

            Assert.IsFalse(steps.Any(s =>
                s is HybridCLRInstallStep ||
                s is HybridCLRGenerateAllStep ||
                s is HybridCLRHotUpdateStep ||
                s is AOTBackupStep ||
                s is AOTBackupArchiveStep ||
                s is AOTBackupRestoreStep ||
                s is AotSourceHashStep ||
                s is CloudUploadStep ||
                s is DataFileUploadStep ||
                s is PreloadInjectionStep ||
                s is PreloadJsonUpdateStep ||
                s is MiniGameBuildStep ||
                s is TuanjieBuildEnvironmentStep ||
                s is WebGLDebugSymbolStep));

            var abOnly = PipelinePresets.WebBuild(ab: true, player: false);
            CollectionAssert.AreEqual(new[] { "ReleaseConfigurationStep", "PlatformDefinesValidationStep", "AssetBundleBuildStep" },
                abOnly.Select(s => s.GetType().Name));

            var playerOnly = PipelinePresets.WebBuild(ab: false, player: true);
            CollectionAssert.AreEqual(new[] { "ReleaseConfigurationStep", "PlatformDefinesValidationStep", "WebPlayerBuildStep" },
                playerOnly.Select(s => s.GetType().Name));
        }

        [Test]
        public void BuildToolSelection_RoutesWebPlatformToWebBuildPreset()
        {
            var selection = new BuildToolSelection { Mode = ReleaseBuildMode.Full };
            var steps = selection.CreateSteps(PlatformKeys.Web);
            CollectionAssert.AreEqual(new[]
            {
                "ReleaseConfigurationStep",
                "PlatformDefinesValidationStep",
                "AssetBundleBuildStep",
                "WebPlayerBuildStep",
            }, steps.Select(s => s.GetType().Name));

            // Even when Mode is HotUpdate (e.g. switched from a mini-game platform), Web still builds full player and sets CoreVersion = PlanVersion.
            selection.Mode = ReleaseBuildMode.HotUpdate;
            selection.AotBaseline = "0.9.0";
            var hotModeSteps = selection.CreateSteps(PlatformKeys.Web);
            CollectionAssert.AreEqual(new[]
            {
                "ReleaseConfigurationStep",
                "PlatformDefinesValidationStep",
                "AssetBundleBuildStep",
                "WebPlayerBuildStep",
            }, hotModeSteps.Select(s => s.GetType().Name));
            Assert.IsTrue(selection.ShouldExportPlayer(PlatformKeys.Web));

            var webContext = new BuildContext { Platform = PlatformKeys.Web, PlanVersion = "1.2.3" };
            selection.ApplyTo(webContext);
            Assert.IsNull(webContext.AOTBackupVersion);
            Assert.AreEqual("1.2.3", webContext.CoreVersion);
            Assert.IsNull(webContext.Validate());

            selection.CustomSteps = true;
            selection.AssetBundles = false;
            selection.MiniGame = true;
            var playerOnly = selection.CreateSteps(PlatformKeys.Web);
            CollectionAssert.AreEqual(new[] { "ReleaseConfigurationStep", "PlatformDefinesValidationStep", "WebPlayerBuildStep" },
                playerOnly.Select(s => s.GetType().Name));
        }

        [Test]
        public void WebConfigurationCheck_DoesNotRequireHybridClrCdnOrMiniGameBuilder()
        {
            var ctx = new BuildContext
            {
                Platform = PlatformKeys.Web,
                Env = "Prod",
                CoreVersion = "1.0.0",
                PlanVersion = "1.0.0",
                CdnUrl = string.Empty,
                CloudUrl = string.Empty,
            };

            // bundles=false, hybridClr=false, player=true, upload=false should pass cleanly without COS/CDN/AOT/HotFix.
            Assert.IsEmpty(ReleaseConfigurationCheck.Inspect(_config, ctx, bundles: false, hybridClr: false, player: true, upload: false));

            // CreateProfile(requireHybridClr: false) works without HotFix / AOTMeta collector groups.
            var profile = _config.CreateProfile(requireHybridClr: false);
            Assert.AreEqual("DefaultPackage", profile.PackageName);
            Assert.IsNull(profile.HybridCLR);

            // Missing collector package fails explicitly.
            _collectors.Packages.Clear();
            Assert.Throws<InvalidOperationException>(() => _config.GetCollectorPackage());
        }

        [Test]
        public void WebConfigurationCheck_RejectsWeChatPerfAnalysisAndInvalidTemplate()
        {
            var ctx = new BuildContext
            {
                Platform = PlatformKeys.Web,
                CoreVersion = "1.0.0",
                PlanVersion = "1.0.0",
                WeChatPerfAnalysis = true,
            };
            StringAssert.Contains("WeChat", ctx.Validate());

            ctx.WeChatPerfAnalysis = false;
            ctx.WebGLTemplate = "PROJECT:DoesNotExistTemplate";
            var errors = ReleaseConfigurationCheck.Inspect(_config, ctx, bundles: false, hybridClr: false, player: true, upload: false);
            Assert.IsTrue(errors.Any(e => e.Contains("DoesNotExistTemplate")));
        }

        [Test]
        public void WebPlayerBuildStep_ValidatesPlatformScenesAndTemplates()
        {
            var step = new WebPlayerBuildStep();
            var nonWeb = new BuildContext { Platform = PlatformKeys.WeChat, CoreVersion = "1.0.0", PlanVersion = "1.0.0" };
            StringAssert.Contains(PlatformKeys.Web, step.Validate(nonWeb));

            Assert.IsNotNull(WebPlayerBuildStep.ValidateScenes(Array.Empty<string>()));
            Assert.IsNotNull(WebPlayerBuildStep.ValidateScenes(new[] { Path.Combine(_tempDir, "Missing.unity") }));
            var scenePath = Path.Combine(_tempDir, "Launch.unity");
            File.WriteAllText(scenePath, "scene");
            Assert.IsNull(WebPlayerBuildStep.ValidateScenes(new[] { scenePath }));

            var templatesRoot = Path.Combine(_tempDir, "WebGLTemplates");
            Directory.CreateDirectory(Path.Combine(templatesRoot, "StarCoreWeb"));
            Assert.IsNull(WebPlayerBuildStep.ValidateWebGLTemplate("", templatesRoot));
            Assert.IsNull(WebPlayerBuildStep.ValidateWebGLTemplate("APPLICATION:Default", templatesRoot));
            Assert.IsNull(WebPlayerBuildStep.ValidateWebGLTemplate("PROJECT:StarCoreWeb", templatesRoot));
            Assert.IsNotNull(WebPlayerBuildStep.ValidateWebGLTemplate("PROJECT:Missing", templatesRoot));
            Assert.IsNotNull(WebPlayerBuildStep.ValidateWebGLTemplate("PROJECT:../Escape", templatesRoot));
            Assert.IsNotNull(WebPlayerBuildStep.ValidateWebGLTemplate("INVALID:StarCoreWeb", templatesRoot));

            _config.web.webGLTemplate = "PROJECT:FromConfig";
            var ctx = new BuildContext { Platform = PlatformKeys.Web };
            Assert.AreEqual("PROJECT:FromConfig", WebPlayerBuildStep.ResolveWebGLTemplate(ctx, _config));
            ctx.WebGLTemplate = "PROJECT:FromContext";
            Assert.AreEqual("PROJECT:FromContext", WebPlayerBuildStep.ResolveWebGLTemplate(ctx, _config));
        }

        [Test]
        public void WebBuildReportAndExportCleanup_UseIndexHtmlAndWebDirectory()
        {
            var exportDir = Path.Combine(_tempDir, PlatformKeys.Web, "1.0.0");
            Directory.CreateDirectory(exportDir);
            var indexPath = Path.Combine(exportDir, "index.html");
            File.WriteAllText(indexPath, "<html></html>");

            var artifacts = PlatformBuildPaths.LocateWebArtifacts(exportDir);
            Assert.AreEqual(indexPath, artifacts.IndexHtmlPath);
            Assert.AreEqual(indexPath, artifacts.EntryArtifactPath);
            Assert.IsNull(artifacts.GameJsPath);

            var ctx = new BuildContext
            {
                Platform = PlatformKeys.Web,
                Env = "Prod",
                Target = BuildTarget.WebGL,
                CoreVersion = "1.0.0",
                PlanVersion = "1.0.0",
                Artifacts = artifacts,
            };
            var success = new July.Build.BuildRunner(new SilentHost()).Run(ctx, new IBuildStep[] { new PassStep() });
            var report = ReleaseBuildReport.Create(ctx, success, "WebBuild", upload: false);
            Assert.IsTrue(report.succeeded);
            Assert.AreEqual(PlatformKeys.Web, report.platform);
            Assert.AreEqual(exportDir, report.packageDirectory);

            File.Delete(indexPath);
            Assert.Throws<InvalidDataException>(() => ReleaseBuildReport.Create(ctx, success, "WebBuild", upload: false));

            // CleanExportDirectory supports Web without touching other platforms.
            var weChatDir = Path.Combine(_tempDir, PlatformKeys.WeChat, "1.0.0");
            Directory.CreateDirectory(weChatDir);
            File.WriteAllText(Path.Combine(weChatDir, "keep.js"), "ok");
            PlatformBuildPaths.CleanExportDirectory(_tempDir, PlatformKeys.Web, "1.0.0");
            Assert.IsFalse(Directory.Exists(exportDir));
            Assert.IsTrue(File.Exists(Path.Combine(weChatDir, "keep.js")));
        }

        private sealed class SilentHost : IBuildHost
        {
            public bool Confirm(July.Build.BuildContext context, int count) => true;
            public void SaveAssets() { }
            public void RefreshAssets() { }
            public void ShowProgress(string name, int index, int count) { }
            public void ClearProgress() { }
            public void Log(string message) { }
            public void LogError(string message) { }
        }

        private sealed class PassStep : BuildStep
        {
            public override string Name => "Pass";
            public override string Validate(BuildContext context) => null;
            public override bool Execute(BuildContext context) => true;
        }
    }
}
