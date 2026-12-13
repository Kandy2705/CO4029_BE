namespace CO4029_BE.Domain.Entities;

/// <summary>Processing status of a support question (column question.status).</summary>
public static class QuestionStatuses
{
    public const string Pending = "Pending";
    public const string InProgress = "InProgress";
    public const string Resolved = "Resolved";

    public static readonly IReadOnlyList<string> All = new[] { Pending, InProgress, Resolved };

    public static bool IsValid(string? status) => status != null && All.Contains(status);
}
