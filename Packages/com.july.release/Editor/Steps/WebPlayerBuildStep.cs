using System;
using System.IO;
using System.Linq;
using July.Release;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace July.Release.Editor
{
    /// <summary>
    /// 独立 Web 平台的标准 Unity WebGL 出包步骤：使用 BuildPipeline.BuildPlayer 导出，
    /// 并支持在构建期间临时应用自定义 WebGL 模板（如 PROJECT:StarCoreWeb），结束后恢复原设置。
    /// </summary>
    public sealed class WebPlayerBuildStep : BuildStep
    {
        private const string ProjectTemplatePrefix = "PROJECT:";
        private const string ApplicationTemplatePrefix = "APPLICATION:";

        public override string Name => "WebGL 标准出包";

        public override string Validate(BuildContext context)
        {
            if (context.Platform != PlatformKeys.Web)
                return $"WebGL 标准出包仅支持 {PlatformKeys.Web} 平台，当前为: {context.Platform}";

            var scenesError = ValidateScenes(GetEnabledScenes());
            if (scenesError != null) return scenesError;

            var template = ResolveWebGLTemplate(context, ReleaseProject.LoadBuildConfig());
            var templateError = ValidateWebGLTemplate(template, "Assets/WebGLTemplates");
            if (templateError != null) return templateError;

            return ReleaseProject.ExportProcessors.Validate(context, ReleaseProject.LoadBootConfig());
        }

        public override bool Execute(BuildContext context)
        {
            PlatformBuildPaths.CleanExportDirectory(ReleaseConventions.ExportRoot, context.Platform, context.CoreVersion);
            CleanBurstCache();

            var exportDirectory = PlatformBuildPaths.GetExportDirectory(context);
            Directory.CreateDirectory(exportDirectory);

            var template = ResolveWebGLTemplate(context, ReleaseProject.LoadBuildConfig());
            var originalTemplate = PlayerSettings.WebGL.template;
            var changedTemplate = !string.IsNullOrWhiteSpace(template) &&
                                  !string.Equals(originalTemplate, template, StringComparison.Ordinal);

            BuildReport report;
            try
            {
                if (changedTemplate)
                {
                    PlayerSettings.WebGL.template = template;
                    Debug.Log($"[WebBuild] 应用 WebGL 模板: {template}");
                }

                var options = new BuildPlayerOptions
                {
                    scenes = GetEnabledScenes(),
                    locationPathName = exportDirectory,
                    target = BuildTarget.WebGL,
                    options = context.Development ? BuildOptions.Development : BuildOptions.None,
                };

                using (TMPFontSwapper.UseLaunchFont())
                    report = UnityEditor.BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (changedTemplate)
                {
                    PlayerSettings.WebGL.template = originalTemplate;
                    AssetDatabase.SaveAssets();
                }
            }

            if (report == null || report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                var status = report?.summary.result.ToString() ?? "NullReport";
                Debug.LogError($"[WebBuild] WebGL 出包失败: {status}");
                return false;
            }

            var artifacts = PlatformBuildPaths.LocateWebArtifacts(exportDirectory);
            if (string.IsNullOrEmpty(artifacts.IndexHtmlPath))
            {
                Debug.LogError($"[WebBuild] WebGL 出包完成但未找到 index.html: {exportDirectory}");
                return false;
            }

            context.Artifacts = artifacts;
            ReleaseProject.ExportProcessors.Process(context, ReleaseProject.LoadBootConfig(), artifacts);
            Debug.Log($"[WebBuild] WebGL 出包成功 → {exportDirectory}");
            return true;
        }

        internal static string ResolveWebGLTemplate(BuildContext context, BuildConfig config)
        {
            if (!string.IsNullOrWhiteSpace(context?.WebGLTemplate))
                return context.WebGLTemplate.Trim();
            if (!string.IsNullOrWhiteSpace(config?.web?.webGLTemplate))
                return config.web.webGLTemplate.Trim();
            return string.Empty;
        }

        internal static string ValidateWebGLTemplate(string template, string projectTemplatesRoot)
        {
            if (string.IsNullOrWhiteSpace(template))
                return null;

            if (template.StartsWith(ProjectTemplatePrefix, StringComparison.Ordinal))
            {
                var name = template.Substring(ProjectTemplatePrefix.Length);
                if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name.Contains(".."))
                    return $"WebGL 项目模板名称非法: {template}";
                var templateDir = Path.Combine(projectTemplatesRoot, name);
                if (!Directory.Exists(templateDir))
                    return $"WebGL 项目模板不存在: {templateDir}（配置值: {template}）";
                return null;
            }

            if (template.StartsWith(ApplicationTemplatePrefix, StringComparison.Ordinal))
            {
                var name = template.Substring(ApplicationTemplatePrefix.Length);
                return string.IsNullOrWhiteSpace(name) ? $"WebGL 内置模板名称非法: {template}" : null;
            }

            return $"WebGL 模板必须以 \"{ProjectTemplatePrefix}\" 或 \"{ApplicationTemplatePrefix}\" 开头，当前为: {template}";
        }

        internal static string ValidateScenes(string[] scenes)
        {
            if (scenes == null || scenes.Length == 0)
                return "Build Settings 中没有启用任何场景，无法执行 WebGL 出包。";
            foreach (var scene in scenes)
            {
                if (string.IsNullOrWhiteSpace(scene) || !File.Exists(scene))
                    return $"Build Settings 中启用的场景不存在: {scene}";
            }
            return null;
        }

        private static string[] GetEnabledScenes() =>
            EditorBuildSettings.scenes
                .Where(scene => scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
                .Select(scene => scene.path)
                .ToArray();

        private static void CleanBurstCache()
        {
            var burstOutputDir = Path.Combine("Temp", "BurstOutput");
            if (!Directory.Exists(burstOutputDir)) return;

            Debug.Log($"[WebBuild] 清理 Burst 缓存: {burstOutputDir}");
            Directory.Delete(burstOutputDir, true);
        }
    }
}
