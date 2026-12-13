namespace CO4029_BE.API.Contracts.Requests;

/// <summary>Several categories deleted in one request; nothing is deleted if one of them cannot be.</summary>
public class DeleteCategoriesRequest
{
    public List<string>? Ids { get; set; }
}
