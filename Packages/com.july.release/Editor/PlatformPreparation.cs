using System;
using System.Collections.Generic;
using System.Linq;
using July.Release;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace July.Release.Editor
{
    /// <summary>窗口与 CI 共用的平台设置；宏变更后需要重新编译，再执行构建。</summary>
    public static class PlatformPreparation
    {
        internal static string[] BaseDefines => ReleaseProject.LoadBuildConfig().baseDefines;

        internal const string WeChatPerfDefine = "ENABLE_WX_PERF_FEATURE";

        internal static readonly string[] DebugDefines = { "JULYGF_DEBUG" };

        internal static readonly Dictionary<string, string[]> PlatformDefineMap = new()
        {
            { PlatformKeys.WeChat, new[] { "JULYGF_WX_MINIGAME" } },
            { PlatformKeys.TikTok, CreateTikTokDefines() },
            { PlatformKeys.Web, Array.Empty<string>() },
        };

        static string[] CreateTikTokDefines()
        {
            var defines = new List<string> { "JULYGF_DY_MINIGAME" };
#if TUANJIE_1_5_OR_NEWER
            // BuildForTuanjie 会注入该宏。提前纳入标准集合，确保 HybridCLR、
            // AOT hash 和最终小游戏主包始终使用同一编译环境。
            defines.Add("TTSDK_MIX_ENGINE");
#endif
            return defines.ToArray();
        }

        internal static string[] GetExpectedDefines(string platform, bool debug, bool weChatPerfAnalysis = false)
            => GetExpectedDefines(BaseDefines, platform, debug, weChatPerfAnalysis);

        internal static string[] GetExpectedDefines(string[] baseDefines, string platform, bool debug, bool weChatPerfAnalysis = false)
        {
            var defines = new List<string>(baseDefines ?? Array.Empty<string>());
            if (PlatformDefineMap.TryGetValue(platform, out var platformDefines))
                defines.AddRange(platformDefines);
            if (debug)
                defines.AddRange(DebugDefines);

            // 此宏由性能选项独占，不能通过项目 baseDefines 常驻。
            defines.RemoveAll(value => value == WeChatPerfDefine);
            if (weChatPerfAnalysis)
                defines.Add(WeChatPerfDefine);

            return defines
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
        }

        internal static bool AreDefinesCurrent(string platform, bool debug, bool weChatPerfAnalysis = false)
        {
            var current = GetCurrentDefines(platform);
            var expected = new HashSet<string>(
                GetExpectedDefines(platform, debug, weChatPerfAnalysis), StringComparer.Ordinal);
            return current.SetEquals(expected);
        }

        internal static string DescribeDefineMismatch(string platform, bool debug, bool weChatPerfAnalysis = false)
        {
            var current = GetCurrentDefines(platform);
            var expected = new HashSet<string>(
                GetExpectedDefines(platform, debug, weChatPerfAnalysis), StringComparer.Ordinal);

            if (current.SetEquals(expected))
                return null;

            var missing = expected.Except(current).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            var extra = current.Except(expected).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            var details = new List<string>();
            if (missing.Length > 0)
                details.Add($"缺少: {string.Join(", ", missing)}");
            if (extra.Length > 0)
                details.Add($"多余: {string.Join(", ", extra)}");
            return string.Join("；", details);
        }

        static HashSet<string> GetCurrentDefines(string platform)
        {
            var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(GetBuildTargetGroup(platform));
            return new HashSet<string>(
                defines.Split(';').Where(value => !string.IsNullOrWhiteSpace(value)),
                StringComparer.Ordinal);
        }

        internal static BuildTarget GetBuildTarget(string platform)
            => platform == PlatformKeys.Web ? BuildTarget.WebGL : PlatformBuildTarget;

        internal static BuildTargetGroup GetBuildTargetGroup(string platform)
            => platform == PlatformKeys.Web ? BuildTargetGroup.WebGL : PlatformBuildTargetGroup;

        internal static string GetBuildTargetLabel(string platform)
            => platform == PlatformKeys.Web ? "WebGL" : PlatformBuildTargetLabel;


#if TUANJIE_1_5_OR_NEWER
        internal static BuildTarget PlatformBuildTarget => BuildTarget.MiniGame;
        internal static BuildTargetGroup PlatformBuildTargetGroup => BuildTargetGroup.MiniGame;
        internal const string PlatformBuildTargetLabel = "MiniGame";
#else
        internal static BuildTarget PlatformBuildTarget => BuildTarget.WebGL;
        internal static BuildTargetGroup PlatformBuildTargetGroup => BuildTargetGroup.WebGL;
        internal const string PlatformBuildTargetLabel = "WebGL";
#endif
        internal static string ValidateWeChatPerfAnalysis(string platform, bool enabled)
        {
            if (!enabled) return null;
            if (platform != PlatformKeys.WeChat)
                return "微信性能分析仅支持 WeChat 平台。";
#if !UNITY_2021_2_OR_NEWER || UNITY_2023_2_OR_NEWER
            return $"微信性能分析支持 Unity 2021.2–2023.1，当前版本为 {Application.unityVersion}。";
#else
            return null;
#endif
        }

        public static void Apply(string platform, bool debug, bool weChatPerfAnalysis = false)
        {
            if (!PlatformDefineMap.ContainsKey(platform))
                throw new ArgumentException($"Unsupported platform: {platform}");
            var perfError = ValidateWeChatPerfAnalysis(platform, weChatPerfAnalysis);
            if (perfError != null) throw new ArgumentException(perfError);
            var target = GetBuildTarget(platform);
            var targetGroup = GetBuildTargetGroup(platform);
            var defines = GetExpectedDefines(platform, debug, weChatPerfAnalysis);
            if (!AreDefinesCurrent(platform, debug, weChatPerfAnalysis))
                PlayerSettings.SetScriptingDefineSymbolsForGroup(targetGroup, string.Join(";", defines));
            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
            PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetScriptingBackend(targetGroup, ScriptingImplementation.IL2CPP);
            EditorPlatformPref.Platform = platform;
            if (EditorUserBuildSettings.activeBuildTarget != target &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(targetGroup, target))
                throw new InvalidOperationException($"Cannot switch build target to {target}");
            AssetDatabase.SaveAssets();
            Debug.Log($"[Release] Platform ready: {platform}, debug={debug}, weChatPerfAnalysis={weChatPerfAnalysis}, target={target}");
        }
    }
}
