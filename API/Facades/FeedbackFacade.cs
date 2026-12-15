using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1")]
public class FeedbackFacade : ApiFacadeBase
{
    private readonly FeedbackService feedback;

    public FeedbackFacade(FeedbackService feedback)
    {
        this.feedback = feedback;
    }

    [HttpPost("feedback")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    [ProducesResponseType(typeof(ApiResponse<IdResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Submit([FromBody] FeedbackRequest request) =>
        ExecuteAsGuestOrUser((token, guestId) => feedback.SubmitAsync(request, token, guestId), "Cảm ơn bạn đã gửi phản hồi");

    [HttpGet("admin/feedback")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<FeedbackResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetFeedback([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string? status = null, [FromQuery] string? category = null, [FromQuery] int? rating = null,
        [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => feedback.GetAsync(token, page, pageSize, status, category, rating, from, to),
            "Lấy danh sách phản hồi thành công");

    [HttpGet("admin/feedback/summary")]
    [ProducesResponseType(typeof(ApiResponse<FeedbackSummaryResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetSummary([FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => feedback.GetSummaryAsync(token, from, to), "Lấy tổng hợp phản hồi thành công");

    [HttpPatch("admin/feedback/{id}")]
    [ProducesResponseType(typeof(ApiResponse<FeedbackResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Update(string id, [FromBody] UpdateFeedbackRequest request) =>
        ExecuteWithToken(token => feedback.UpdateAsync(token, id, request), "Cập nhật phản hồi thành công");
}
