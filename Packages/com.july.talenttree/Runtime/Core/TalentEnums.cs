namespace July.TalentTree
{
    public enum TalentPrereqMode
    {
        All = 0,
        Any = 1
    }

    public enum TalentVisibility
    {
        Hidden = 0,
        Silhouette = 1,
        Visible = 2
    }

    public enum TalentNodeState
    {
        Locked = 0,
        Excluded = 1,
        ConditionFailed = 2,
        InsufficientCost = 3,
        Available = 4,
        Maxed = 5
    }
}
