namespace CO4029_BE.Domain.Constants;

/// <summary>Values of navigation_log.event_type.</summary>
public static class NavigationEventTypes
{
    public const string Search = "Search";
    public const string NavigationStart = "NavigationStart";
    public const string NavigationArrive = "NavigationArrive";
    public const string NavigationCancel = "NavigationCancel";

    public static readonly ValueSet Values = new(Search, NavigationStart, NavigationArrive, NavigationCancel);
}

/// <summary>Values of the platform column of navigation_log, error_log and feedback.</summary>
public static class ClientPlatforms
{
    public const string Android = "Android";
    public const string IOS = "iOS";
    public const string Editor = "Editor";
    public const string Web = "Web";
    public const string Other = "Other";

    public static readonly ValueSet Values = new(Android, IOS, Editor, Web, Other);

    /// <summary>Anything that is not a known platform is stored as Other.</summary>
    public static string Normalize(string? platform) => Values.Normalize(platform) ?? Other;
}
