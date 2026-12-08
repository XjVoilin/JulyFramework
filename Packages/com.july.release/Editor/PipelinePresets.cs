using System.Collections.Generic;

namespace July.Release.Editor
{
    /// <summary>
    /// 预定义的流水线步骤配方。Window 和 CI 共用，确保编排逻辑只在一处维护。
    /// </summary>
    public static class PipelinePresets
    {
        public static List<BuildStep> FullBuild(
            bool hybridCLR = true, bool ab = true,
            bool upload = false, bool miniGame = false)
        {
            var steps = new List<BuildStep>
            {
                new ReleaseConfigurationStep(ab, hybridCLR, miniGame, upload),
                new PlatformDefinesValidationStep(),
            };
            if (hybridCLR)
            {
                steps.Add(new HybridCLRInstallStep());
                steps.Add(new HybridCLRGenerateAllStep());
            }
            if (ab)
            {
                steps.Add(new AssetBundleBuildStep());
                steps.Add(new AOTBackupStep());
                steps.Add(new AOTBackupArchiveStep());
            }

            if (miniGame) steps.Add(new WebGLDebugSymbolStep());
            if (miniGame) steps.Add(new MiniGameBuildStep());
            if (upload) steps.Add(new CloudUploadStep());
            if (miniGame && upload) steps.Add(new DataFileUploadStep());
            if (miniGame) steps.Add(new PreloadInjectionStep(upload));
            AddBuildEnvironmentStep(steps);
            return steps;
        }

        /// <summary>面板配方与 CI 单步入口共用，在首次需要生成元数据或主包前配置环境。</summary>
        internal static void AddBuildEnvironmentStep(List<BuildStep> steps)
        {
            var index = steps.FindIndex(step => step is HybridCLRGenerateAllStep || step is MiniGameBuildStep);
            if (index >= 0)
                steps.Insert(index, new TuanjieBuildEnvironmentStep());
        }

        public static List<BuildStep> HotUpdate(bool ab = true, bool upload = false)
        {
            var steps = new List<BuildStep>
            {
                new ReleaseConfigurationStep(ab, true, false, upload),
                new PlatformDefinesValidationStep(),
                new AOTBackupRestoreStep(),
                new AotSourceHashStep(),
                new HybridCLRHotUpdateStep(),
            };
            if (ab) steps.Add(new AssetBundleBuildStep());
            if (upload) steps.Add(new CloudUploadStep());
            if (upload) steps.Add(new PreloadJsonUpdateStep());
            return steps;
        }

        /// <summary>
        /// 独立 Web 平台出包预设：跳过 HybridCLR、AOT 备份/哈希、COS 上传、小游戏预下载/出包和 Tuanjie 环境步骤；
        /// 构建 AB 并内置到 StreamingAssets/yoo/&lt;Package&gt;，再接标准 Unity WebGL BuildPlayer。
        /// </summary>
        public static List<BuildStep> WebBuild(bool ab = true, bool player = true)
        {
            var steps = new List<BuildStep>
            {
                new ReleaseConfigurationStep(ab, hybridClr: false, player: player, upload: false),
                new PlatformDefinesValidationStep(),
            };
            if (ab) steps.Add(new AssetBundleBuildStep(AssetBundleOutputMode.StreamingAssets));
            if (player) steps.Add(new WebPlayerBuildStep());
            return steps;
        }
    }
}