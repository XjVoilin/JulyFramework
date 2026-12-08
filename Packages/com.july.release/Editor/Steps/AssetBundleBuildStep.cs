using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace July.Release.Editor
{
    public enum AssetBundleOutputMode
    {
        /// <summary>默认小游戏/热更模式：沿用 YooAsset 面板的内置拷贝设置，并同步产物到本地 CDN 目录。</summary>
        Cdn,
        /// <summary>独立 Web 自包含模式：跳过 HybridCLR 收集器校验，清空并拷贝全部 AB 与 Catalog 到 StreamingAssets/yoo/&lt;Package&gt;，不写本地 CDN。</summary>
        StreamingAssets,
    }

    /// <summary>
    /// 构建 AssetBundle；按输出模式拷贝到本地 CDN 目录或内置到 StreamingAssets/yoo/&lt;Package&gt;。
    /// 写入 ctx.PackageVersion / ABOutputDir 及对应输出目录供后续步骤和 UI 读取。
    /// </summary>
    public sealed class AssetBundleBuildStep : BuildStep
    {
        public AssetBundleOutputMode OutputMode { get; }

        public AssetBundleBuildStep() : this(AssetBundleOutputMode.Cdn) { }

        public AssetBundleBuildStep(AssetBundleOutputMode outputMode) => OutputMode = outputMode;

        public override string Name => OutputMode == AssetBundleOutputMode.StreamingAssets
            ? "AB 构建 + 内置到 StreamingAssets"
            : "AB 构建 + 拷贝到本地 CDN";

        public override string Validate(BuildContext ctx)
        {
            if (OutputMode == AssetBundleOutputMode.StreamingAssets)
            {
                ReleaseProject.LoadBuildConfig().GetCollectorPackage();
                return null;
            }

            HybridCLRBuildHelper.ValidateCollectorDirectories();
            return null;
        }

        public override bool Execute(BuildContext ctx)
        {
            ReleaseAssetBundleBuilder.EnsureAvailable();
            ctx.PackageVersion = BuildUtils.NewPackageVersion();

            EBuildinFileCopyOption copyOption;
            string copyParams;
            if (OutputMode == AssetBundleOutputMode.StreamingAssets)
            {
                // WebPlayMode 的 DefaultWebServerFileSystem 依赖 YooAsset 清空拷贝全部 AB 并生成 BuildinCatalog。
                copyOption = EBuildinFileCopyOption.ClearAndCopyAll;
                copyParams = string.Empty;
            }
            else
            {
                copyOption = AssetBundleBuilderSetting.GetPackageBuildinFileCopyOption(
                    BuildUtils.PackageName, BuildUtils.YooAssetPipelineType);
                copyParams = AssetBundleBuilderSetting.GetPackageBuildinFileCopyParams(
                    BuildUtils.PackageName, BuildUtils.YooAssetPipelineType);
            }

            // ── 构建 AB（临时替换 TMP 字体，避免 Font_Main 通过 TMP Settings 污染依赖图）──
            var buildResult = RunBuild(ctx, copyOption, copyParams);

            if (!buildResult.Success)
            {
                Debug.LogError($"[AB] 构建失败: {buildResult.ErrorInfo}");
                return false;
            }

            ctx.ABOutputDir = buildResult.OutputPackageDirectory;
            PostBuildSanityCheck(ctx.ABOutputDir);

            if (OutputMode == AssetBundleOutputMode.StreamingAssets)
            {
                ctx.StreamingAssetsOutputDir = Path.GetFullPath(
                    Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), BuildUtils.PackageName));
                Debug.Log($"[AB] 构建完成并内置到 StreamingAssets Pkg:{ctx.PackageVersion} → {ctx.StreamingAssetsOutputDir}");
                return true;
            }

            // ── 拷贝到 CDN ──
            ctx.CdnOutputDir = BuildUtils.GetCdnPath(ctx.Env, ctx.Platform, ctx.CoreVersion, ctx.PlanVersion);
            ctx.CdnSnapshotBefore = BuildUtils.SnapshotDirectory(ctx.CdnOutputDir);
            BuildUtils.CopyDirectory(ctx.ABOutputDir, ctx.CdnOutputDir);
            ctx.CdnSnapshotAfter = BuildUtils.SnapshotDirectory(ctx.CdnOutputDir);

            Debug.Log($"[AB] 构建完成 Pkg:{ctx.PackageVersion} → {ctx.CdnOutputDir}");
            return true;
        }

        private static BuildResult RunBuild(BuildContext ctx,
            EBuildinFileCopyOption copyOption, string copyParams)
        {
            var outputRoot = AssetBundleBuilderHelper.GetDefaultBuildOutputRoot();
            var packageRoot = $"{outputRoot}/{ctx.Target}/{BuildUtils.PackageName}";

            if (Directory.Exists(packageRoot))
            {
                foreach (var old in Directory.GetDirectories(packageRoot))
                {
                    Debug.Log($"[AB] 清理旧构建产物: {old}");
                    Directory.Delete(old, true);
                }
            }

            return ReleaseAssetBundleBuilder.BuildRelease(ctx, copyOption, copyParams);
        }

        private static void PostBuildSanityCheck(string abOutputDir)
        {
            if (!Directory.Exists(abOutputDir)) return;

            var allBundles = Directory.GetFiles(abOutputDir, "*.bundle");
            int shareCount = 0;
            foreach (var f in allBundles)
            {
                if (Path.GetFileName(f).StartsWith("share_"))
                    shareCount++;
            }

            Debug.Log($"[AB 检查] 总包数: {allBundles.Length}, share 包数: {shareCount}");

            if (shareCount > 30)
                Debug.LogWarning($"[AB 检查] share 包数量 {shareCount} 偏高（阈值 30），考虑调整 CustomTaskGetBuildMap_SBP.MergeDepth");

            if (allBundles.Length > 80)
                Debug.LogWarning($"[AB 检查] 总 AB 数量 {allBundles.Length} 偏高（阈值 80），请排查是否有新增碎片");
        }
    }
}
