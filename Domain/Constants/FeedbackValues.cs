namespace CO4029_BE.Domain.Constants;

/// <summary>Values of feedback.category.</summary>
public static class FeedbackCategories
{
    public const string Navigation = "Navigation";
    public const string Assistant = "Assistant";
    public const string Content = "Content";
    public const string App = "App";
    public const string Other = "Other";

    public static readonly ValueSet Values = new(Navigation, Assistant, Content, App, Other);
}

/// <summary>Values of feedback.status.</summary>
public static class FeedbackStatuses
{
    public const string New = "New";
    public const string Reviewed = "Reviewed";
    public const string Resolved = "Resolved";

    public static readonly ValueSet Values = new(New, Reviewed, Resolved);
}
