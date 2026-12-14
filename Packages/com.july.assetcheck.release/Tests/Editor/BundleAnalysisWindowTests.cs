using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace July.AssetCheck.Tests
{
    public sealed class BundleAnalysisWindowTests
    {
        private string _root;
        private byte[] _settingsBefore;
        private string _analysisCachePath, _analysisCacheBackup;
        private AssetCheckWindow _window;

        [SetUp]
        public void Setup()
        {
            BundleAnalysisToolPageRegistration.Register();
            _analysisCachePath = Path.GetFullPath(new BundleAnalysisCache(Directory.GetCurrentDirectory()).DirectoryPath);
            _analysisCacheBackup = Path.GetFullPath("Temp/BundleHistoryBackup_" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(_analysisCachePath)) Directory.Move(_analysisCachePath, _analysisCacheBackup);
            _settingsBefore = File.Exists(AssetCheckSettingsFile.FileName) ? File.ReadAllBytes(AssetCheckSettingsFile.FileName) : null;
            _root = "Assets/__BundleWindow_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(_root));
        }

        [TearDown]
        public void Cleanup()
        {
            if (_window != null) Object.DestroyImmediate(_window);
            AssetDatabase.DeleteAsset(_root);
            Assert.AreEqual(Path.GetFullPath("July/AssetCheck/BundleReports"), _analysisCachePath);
            if (Directory.Exists(_analysisCachePath)) Directory.Delete(_analysisCachePath, true);
            if (Directory.Exists(_analysisCacheBackup)) Directory.Move(_analysisCacheBackup, _analysisCachePath);
            if (_settingsBefore == null) File.Delete(AssetCheckSettingsFile.FileName);
            else File.WriteAllBytes(AssetCheckSettingsFile.FileName, _settingsBefore);
        }

        [UnityTest]
        public IEnumerator ReportPageFitsWindowAndRetainsImportedSnapshotAcrossTools()
        {
            Texture("report-view");
            var assetPath = _root + "/report-view.png";
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            var report = new BundleReportData
            {
                Summary = new BundleReportSummary
                {
                    YooVersion = "2.3.12", UnityVersion = "2022.3", BuildDate = "2026/10/30 12:00:00", BuildPackageName = "Test", BuildPackageVersion = "1",
                    BuildTarget = (int)BuildTarget.WebGL, AllBundleTotalCount = 1, AllBundleTotalSize = 100, MainAssetTotalCount = 1
                },
                BundleInfos = new[] { new BundleReportBundleData
                {
                    BundleName = "only", FileName = "only.bundle", FileSize = 100,
                    DependBundles = Array.Empty<string>(), BundleContents = new[] { new BundleReportAssetData { AssetPath = assetPath, AssetGUID = guid } }
                } },
                AssetInfos = new[] { new BundleReportAssetData { AssetPath = assetPath, AssetGUID = guid, MainBundleName = "only", DependBundles = Array.Empty<string>() } }
            };
            var path = Path.GetFullPath("Temp/" + Guid.NewGuid().ToString("N") + ".report");
            File.WriteAllText(path, JsonUtility.ToJson(report));
            try
            {
                Open();
                Assert.That(_window.rootVisualElement.Q("bundle-resource-types").Query<Button>(className: "type-tab").ToList().Count, Is.EqualTo(8));
                _window.position = new Rect(0, 0, 1050, 600);
                _window.SelectTool(BundleAnalysisToolPageRegistration.PageId);
                var panel = _window.rootVisualElement.Q<BundleAnalysisPanel>();
                Assert.That(panel, Is.Not.Null);
                panel.ImportReport(path);
                yield return null; yield return null;
                for (var frame = 0; panel.Running && frame < 1000; frame++) yield return null;
                Assert.That(panel.Running, Is.False);
                Assert.That(panel.Session.Complete, Is.True, panel.Session.Failure);
                var list = panel.Q<MultiColumnListView>("analysis-results");
                Assert.That(list.worldBound.height, Is.GreaterThanOrEqualTo(80));
                Assert.That(panel.Q<Label>("analysis-status").worldBound.yMax, Is.LessThanOrEqualTo(_window.rootVisualElement.worldBound.yMax + 1));
                Assert.That(list.itemsSource.Count, Is.EqualTo(1));
                var session = panel.Session;
                _window.SelectTool(AssetCheckWindow.ToolPage.PlatformCopy);
                _window.SelectTool(BundleAnalysisToolPageRegistration.PageId);
                Assert.That(panel.Session, Is.SameAs(session));
                _window.SetFoldersIgnored(new[] { _root }, true);
                Assert.That(list.itemsSource.Count, Is.EqualTo(1));
                Assert.That(panel.Session.Resources.Length, Is.EqualTo(1));
                Assert.That(panel.Session.Packages.Report.TotalBytes, Is.EqualTo(100));
                panel.ShowResources(true); panel.InspectResource(session.Resources.Single());
                yield return null; yield return null;
                Assert.That(panel.Q<ScrollView>("analysis-inspector").worldBound.width, Is.GreaterThanOrEqualTo(280));
                Assert.That(panel.Q<AssetCheckResultsView>("resource-results").worldBound.height, Is.GreaterThanOrEqualTo(80));
                Assert.That(panel.Q<Button>("analysis-check-directory"), Is.Null);
                Assert.That(_window.FolderOperationRunning, Is.False);
                Assert.That(_window.rootVisualElement.Q<ObjectField>("shared-scope").parent.style.display.value, Is.EqualTo(DisplayStyle.None));
                File.Delete(path);
                var sharedSettings = _window.rootVisualElement.Q<ToolbarMenu>("shared-settings");
                sharedSettings.menu.MenuItems().OfType<DropdownMenuAction>().Single(action => action.name == "重新加载配置").Execute();
                Assert.That(panel.Session, Is.SameAs(session));
                Assert.That(panel.Q<Button>("analyze-report").enabledInHierarchy, Is.True);
            }
            finally { File.Delete(path); }
        }

        private void Open()
        {
            _window = ScriptableObject.CreateInstance<AssetCheckWindow>();
            _window.Show();
            _window.CreateGUI();
            _window.SetScope(_root);
        }

        private string Texture(string name)
        {
            var path = _root + "/" + name + ".png";
            var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            try { File.WriteAllBytes(path, texture.EncodeToPNG()); }
            finally { Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }
    }
}
