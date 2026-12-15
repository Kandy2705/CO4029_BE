namespace CO4029_BE.Domain.Constants;

/// <summary>Values of campus_event.status: Draft → PendingReview → Published / Rejected.</summary>
public static class CampusEventStatuses
{
    public const string Draft = "Draft";
    public const string PendingReview = "PendingReview";
    public const string Published = "Published";
    public const string Rejected = "Rejected";

    public static readonly ValueSet Values = new(Draft, PendingReview, Published, Rejected);
}
