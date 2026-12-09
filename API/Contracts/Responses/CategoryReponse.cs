namespace CO4029_BE.API.Contracts.Responses;

public class CategoryReponse
{
    public String? Id { get; set; }    
    public String? Name { get; set; }
    public string? Description { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }
}
