using EventGO.API.Contracts;
using EventGO.Application.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EventGO.API.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("chat")]
[ProducesErrorResponseType(typeof(void))]
[Route("api/chat")]
public sealed class ChatController : ControllerBase
{
    private readonly IChatService _chatService;

    public ChatController(IChatService chatService)
    {
        _chatService = chatService;
    }

    /// <summary>
    /// Hỏi đáp về sự kiện đang mở bán và chính sách của EventGO (không lưu hội thoại phía server).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ChatResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Send(
        [FromBody] ChatRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _chatService.SendMessageAsync(request, cancellationToken);
        if (result.Error == ChatError.None && result.Data is not null)
        {
            return Ok(result.Data);
        }

        var message = result.ErrorMessage ?? "Trợ lý AI tạm thời chưa sẵn sàng. Vui lòng thử lại sau.";
        return result.Error switch
        {
            ChatError.UpstreamError => StatusCode(
                StatusCodes.Status502BadGateway,
                new MessageResponse(message)),
            ChatError.NotConfigured or ChatError.RateLimited or ChatError.Timeout => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new MessageResponse(message)),
            _ => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new MessageResponse(message))
        };
    }
}
