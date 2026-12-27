namespace July.Platform.Web
{
    /// <summary>Supported overseas WebGL game portals.</summary>
    public enum WebPortalKind
    {
        Mock = 0,
        Itch = 1,
        CrazyGames = 2,
        Poki = 3,
        Yandex = 4,
    }

    /// <summary>Controllable simulation mode for Editor / Mock testing.</summary>
    public enum WebPortalMockBehavior
    {
        AlwaysComplete = 0,
        RewardedCancelled = 1,
        AdLoadFailed = 2,
    }
}
