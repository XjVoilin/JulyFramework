using July.TalentTree;

namespace July.TalentTree.UI
{
    public interface ITalentGraphViewSource
    {
        TalentGraph Graph { get; }
        TalentNodeSnapshot GetNodeSnapshot(int nodeId);
        string GetVisualKey(int nodeId);
        float GetNodeRadius(int nodeId);
    }
}
