using UnityEditor;

namespace July.AssetCheck
{
    [InitializeOnLoad]
    public static class BundleAnalysisToolPageRegistration
    {
        public const string PageId = "bundle-analysis";

        static BundleAnalysisToolPageRegistration()
        {
            Register();
        }

        public static void Register()
        {
            AssetCheckWindow.RegisterToolPage(new AssetCheckToolPageRegistration(
                PageId,
                "tool-analysis",
                "打包分析",
                order: 25,
                hideScopeHeader: true,
                context => new BundleAnalysisPanel(context.Workspace, context.Changed)));
        }
    }
}
