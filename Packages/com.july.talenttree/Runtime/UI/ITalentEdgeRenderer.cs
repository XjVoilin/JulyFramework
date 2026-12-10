using System.Collections.Generic;

namespace July.TalentTree.UI
{
    public interface ITalentEdgeRenderer
    {
        void SetEdges(IReadOnlyList<TalentEdgeRenderData> edges);
        void Clear();
    }
}
