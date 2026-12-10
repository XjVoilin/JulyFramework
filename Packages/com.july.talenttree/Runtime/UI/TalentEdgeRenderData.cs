using UnityEngine;

namespace July.TalentTree.UI
{
    public enum TalentEdgeCurveType
    {
        Straight = 0,
        QuadraticBezier = 1,
        Orthogonal = 2,
        Arc = 3
    }

    public enum TalentEdgeState
    {
        Hidden = 0,
        Silhouette = 1,
        Locked = 2,
        Unlockable = 3,
        Active = 4,
        Excluded = 5
    }

    public enum TalentEdgeHighlight
    {
        Normal = 0,
        Highlighted = 1,
        Dimmed = 2
    }

    public readonly struct TalentEdgeRenderData
    {
        public int FromNodeId { get; }
        public int ToNodeId { get; }
        public Vector2 StartPos { get; }
        public Vector2 EndPos { get; }
        public TalentEdgeState State { get; }
        public TalentEdgeHighlight Highlight { get; }

        public TalentEdgeRenderData(
            int fromNodeId,
            int toNodeId,
            Vector2 startPos,
            Vector2 endPos,
            TalentEdgeState state,
            TalentEdgeHighlight highlight)
        {
            FromNodeId = fromNodeId;
            ToNodeId = toNodeId;
            StartPos = startPos;
            EndPos = endPos;
            State = state;
            Highlight = highlight;
        }
    }
}
