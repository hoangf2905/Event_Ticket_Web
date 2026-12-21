using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Chat;

public sealed class ChatMessageDto
{
    [Required]
    [StringLength(20)]
    public string Role { get; set; } = string.Empty;

    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string Content { get; set; } = string.Empty;
}

public sealed class ChatRequest : IValidatableObject
{
    [Required(ErrorMessage = "Vui lòng nhập nội dung câu hỏi.")]
    [StringLength(1000, MinimumLength = 1,
        ErrorMessage = "Nội dung câu hỏi phải từ 1 đến 1000 ký tự.")]
    public string Message { get; set; } = string.Empty;

    public List<ChatMessageDto>? History { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Message))
        {
            yield return new ValidationResult(
                "Vui lòng nhập nội dung câu hỏi.",
                [nameof(Message)]);
        }
    }
}

public sealed record ChatSuggestedEventDto(
    Guid Id,
    string Title,
    string Slug,
    DateTimeOffset StartsAt,
    string City,
    string VenueName,
    decimal? MinPrice);

public sealed record ChatResponse(
    string Reply,
    IReadOnlyList<ChatSuggestedEventDto> SuggestedEvents);

public enum ChatError
{
    None,
    NotConfigured,
    RateLimited,
    Timeout,
    UpstreamError
}

public sealed record ChatResult(
    ChatError Error,
    ChatResponse? Data = null,
    string? ErrorMessage = null);

public interface IChatService
{
    Task<ChatResult> SendMessageAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default);
}
