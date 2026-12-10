using July.TalentTree;

namespace July.TalentTree.UI
{
    public readonly struct TalentNodeViewContext
    {
        public TalentNodeSnapshot Snapshot { get; }
        public bool IsSelected { get; }
        public bool IsHighlighted { get; }
        public bool IsDimmed { get; }
        public bool JustRevealed { get; }
        public bool JustClarified { get; }
        public bool JustUnlocked { get; }
        public bool JustUpgraded { get; }
        public bool IsImmediate { get; }

        public TalentNodeViewContext(
            TalentNodeSnapshot snapshot,
            bool isSelected,
            bool isHighlighted,
            bool isDimmed,
            bool justRevealed,
            bool justClarified,
            bool justUnlocked,
            bool justUpgraded,
            bool isImmediate)
        {
            Snapshot = snapshot;
            IsSelected = isSelected;
            IsHighlighted = isHighlighted;
            IsDimmed = isDimmed;
            JustRevealed = justRevealed;
            JustClarified = justClarified;
            JustUnlocked = justUnlocked;
            JustUpgraded = justUpgraded;
            IsImmediate = isImmediate;
        }
    }
}
