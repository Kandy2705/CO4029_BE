namespace CO4029_BE.Domain.Constants;

/// <summary>Values of content_change_request.status.</summary>
public static class ChangeRequestStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";

    public static readonly ValueSet Values = new(Pending, Approved, Rejected, Cancelled);
}

/// <summary>Values of content_change_request.action.</summary>
public static class ChangeRequestActions
{
    public const string Create = "Create";
    public const string Update = "Update";
}

/// <summary>Values of content_change_request.entity_type.</summary>
public static class ChangeRequestEntityTypes
{
    public const string Building = "Building";
}
