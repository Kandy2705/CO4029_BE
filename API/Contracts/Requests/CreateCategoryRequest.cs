namespace CO4029_BE.API.Contracts.Requests;

public class CreateCategoryRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public int? DisplayOrder { get; set; }
    public bool? IsActive { get; set; }
}
