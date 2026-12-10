using System;
using System.Collections.Generic;

namespace July.TalentTree.Editor
{
    public readonly struct TalentEditorNodeInfo
    {
        public int Id { get; }
        public string Label { get; }
        public int[] PreNodeIds { get; }

        public TalentEditorNodeInfo(int id, string label, int[] preNodeIds = null)
        {
            Id = id;
            Label = label ?? string.Empty;
            PreNodeIds = preNodeIds ?? Array.Empty<int>();
        }
    }

    public interface ITalentTopologyEditorSource
    {
        IReadOnlyList<TalentEditorNodeInfo> GetNodes();
    }
}
