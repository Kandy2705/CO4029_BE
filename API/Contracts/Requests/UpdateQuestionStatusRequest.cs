namespace CO4029_BE.API.Contracts.Requests;

public class UpdateQuestionStatusRequest
{
    /// <summary>Pending, InProgress or Resolved.</summary>
    public string? Status { get; set; }

    /// <summary>Internal note; null keeps the current note, an empty string clears it.</summary>
    public string? Note { get; set; }
}
