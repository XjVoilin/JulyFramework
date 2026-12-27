using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace July.Platform.Web.Editor
{
    /// <summary>
    /// Injects the exact portal JS SDK &lt;script&gt; tag into the built WebGL index.html
    /// replacing the placeholder &lt;!-- JULY_PORTAL_SDK_SCRIPT --&gt; based on the selected portal.
    /// </summary>
    public sealed class WebPortalBuildPostprocessor : IPostprocessBuildWithReport
    {
        public const string SdkPlaceholder = "<!-- JULY_PORTAL_SDK_SCRIPT -->";

        /// <summary>Optional build-script override before calling BuildPipeline.BuildPlayer.</summary>
        public static WebPortalKind? BuildPortalOverride { get; set; }

        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.WebGL)
                return;

            var indexPath = Path.Combine(report.summary.outputPath, "index.html");
            if (!File.Exists(indexPath))
                return;

            var portal = ResolvePortalKind();
            var scriptTag = GetPortalSdkScriptTag(portal);
            var html = File.ReadAllText(indexPath);
            if (!html.Contains(SdkPlaceholder))
                return;

            html = html.Replace(SdkPlaceholder, scriptTag);
            File.WriteAllText(indexPath, html);
            Debug.Log($"[WebPortalBuild] Injected SDK script for portal={portal} into {indexPath}");
        }

        public static string GetPortalSdkScriptTag(WebPortalKind portal)
        {
            return portal switch
            {
                WebPortalKind.CrazyGames => "<script src=\"https://sdk.crazygames.com/crazygames-sdk-v3.js\"></script>",
                WebPortalKind.Poki => "<script src=\"https://game-cdn.poki.com/scripts/v2/poki-sdk.js\"></script>",
                WebPortalKind.Yandex => "<script src=\"/sdk.js\"></script>",
                _ => "<!-- No external portal SDK required (Mock / Itch) -->",
            };
        }

        private static WebPortalKind ResolvePortalKind()
        {
            if (BuildPortalOverride.HasValue)
                return BuildPortalOverride.Value;

            // Fallback: inspect GameConfig asset if present in Assets/Settings/GameConfig.asset
            var config = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/GameConfig.asset");
            if (config != null)
            {
                var so = new SerializedObject(config);
                var prop = so.FindProperty("WebPortal.Portal");
                if (prop != null && prop.propertyType == SerializedPropertyType.Enum)
                    return (WebPortalKind)prop.enumValueIndex;
            }
            return WebPortalKind.Mock;
        }
    }
}
