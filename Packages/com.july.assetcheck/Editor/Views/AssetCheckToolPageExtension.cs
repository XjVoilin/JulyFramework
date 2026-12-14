using System;
using UnityEngine.UIElements;

namespace July.AssetCheck
{
    public sealed class AssetCheckToolPageContext
    {
        public Func<AssetCheckWorkspace> Workspace { get; }
        public Action Changed { get; }

        public AssetCheckToolPageContext(Func<AssetCheckWorkspace> workspace, Action changed)
        {
            Workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
            Changed = changed ?? throw new ArgumentNullException(nameof(changed));
        }
    }

    public interface IAssetCheckToolPage : IDisposable
    {
        VisualElement Root { get; }
        bool Running { get; }
        void Activate();
        void Pump();
        void SynchronizeSettings();
    }

    public sealed class AssetCheckToolPageRegistration
    {
        public string Id { get; }
        public string ButtonName { get; }
        public string Label { get; }
        public int Order { get; }
        public bool HideScopeHeader { get; }
        public Func<AssetCheckToolPageContext, IAssetCheckToolPage> CreatePage { get; }

        public AssetCheckToolPageRegistration(
            string id,
            string buttonName,
            string label,
            int order,
            bool hideScopeHeader,
            Func<AssetCheckToolPageContext, IAssetCheckToolPage> createPage)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Page id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(buttonName)) throw new ArgumentException("Button name is required.", nameof(buttonName));
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label is required.", nameof(label));
            Id = id;
            ButtonName = buttonName;
            Label = label;
            Order = order;
            HideScopeHeader = hideScopeHeader;
            CreatePage = createPage ?? throw new ArgumentNullException(nameof(createPage));
        }
    }
}
