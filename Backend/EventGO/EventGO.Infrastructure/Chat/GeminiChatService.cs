using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EventGO.Application.Chat;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Chat;

public sealed class GeminiChatService : IChatService
{
    private const int MaxHistoryMessages = 10;
    private const int MaxEventsInPrompt = 30;
    private const int MaxSuggestedEvents = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly EventGoDbContext _dbContext;
    private readonly HttpClient _httpClient;
    private readonly GeminiOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GeminiChatService> _logger;

    public GeminiChatService(
        EventGoDbContext dbContext,
        HttpClient httpClient,
        IOptions<GeminiOptions> options,
        TimeProvider timeProvider,
        ILogger<GeminiChatService> logger)
    {
        _dbContext = dbContext;
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ChatResult> SendMessageAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            return new(
                ChatError.NotConfigured,
                ErrorMessage: "Trợ lý AI tạm thời chưa sẵn sàng. Vui lòng thử lại sau.");
        }

        var message = request.Message.Trim();
        var openEvents = await LoadOpenEventsAsync(message, cancellationToken);
        var systemInstruction = BuildSystemInstruction(openEvents);
        var contents = BuildContents(request.History, message);

        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? "https://generativelanguage.googleapis.com/v1beta"
            : _options.BaseUrl.TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(_options.Model)
            ? "gemini-2.5-flash"
            : _options.Model.Trim();
        var endpoint = $"{baseUrl}/models/{Uri.EscapeDataString(model)}:generateContent";

        var payload = new GeminiRequest(
            new GeminiContent(null, [new GeminiPart(systemInstruction)]),
            contents,
            new GeminiGenerationConfig(
                _options.MaxOutputTokens > 0 ? _options.MaxOutputTokens : 1024,
                0.3));

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json")
        };
        httpRequest.Headers.TryAddWithoutValidation("x-goog-api-key", _options.ApiKey);

        var timeoutSeconds = _options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 15;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Gemini API request timed out after {TimeoutSeconds}s.", timeoutSeconds);
            return new(
                ChatError.Timeout,
                ErrorMessage: "Trợ lý AI phản hồi quá lâu. Vui lòng thử lại sau.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Gemini API network request failed.");
            return new(
                ChatError.UpstreamError,
                ErrorMessage: "Không thể kết nối tới trợ lý AI lúc này. Vui lòng thử lại sau.");
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _logger.LogWarning("Gemini API returned 429 Too Many Requests.");
                return new(
                    ChatError.RateLimited,
                    ErrorMessage: "Trợ lý AI hiện đang quá tải. Vui lòng thử lại sau ít phút.");
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Gemini API returned non-success status code {StatusCode}.",
                    (int)response.StatusCode);
                return new(
                    ChatError.UpstreamError,
                    ErrorMessage: "Trợ lý AI đang gặp sự cố. Vui lòng thử lại sau.");
            }

            GeminiResponse? parsed;
            try
            {
                parsed = await response.Content.ReadFromJsonAsync<GeminiResponse>(
                    JsonOptions,
                    timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Reading Gemini API response timed out.");
                return new(
                    ChatError.Timeout,
                    ErrorMessage: "Trợ lý AI phản hồi quá lâu. Vui lòng thử lại sau.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                _logger.LogWarning(ex, "Failed to parse Gemini API response.");
                return new(
                    ChatError.UpstreamError,
                    ErrorMessage: "Trợ lý AI trả về dữ liệu không hợp lệ. Vui lòng thử lại sau.");
            }

            var reply = parsed?.Candidates?
                .FirstOrDefault()?.Content?.Parts?
                .Select(p => p.Text)
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
                ?.Trim();

            if (string.IsNullOrWhiteSpace(reply))
            {
                return new(
                    ChatError.UpstreamError,
                    ErrorMessage: "Trợ lý AI chưa thể tạo câu trả lời. Vui lòng thử diễn đạt lại câu hỏi.");
            }

            var suggested = PickSuggestedEvents(openEvents, message, reply);
            return new(ChatError.None, new ChatResponse(reply, suggested));
        }
    }

    private async Task<List<EventPromptItem>> LoadOpenEventsAsync(
        string userMessage,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();

        var rows = await (
            from evt in _dbContext.Events.AsNoTracking()
            join category in _dbContext.EventCategories.AsNoTracking()
                on evt.CategoryId equals category.Id
            join organization in _dbContext.Organizations.AsNoTracking()
                on evt.OrganizationId equals organization.Id
            where evt.Status == EventStatus.Published
                && organization.IsActive
                && evt.EndsAt > now
            orderby evt.StartsAt
            select new
            {
                evt.Id,
                evt.Title,
                evt.Slug,
                CategoryName = category.Name,
                evt.StartsAt,
                evt.EndsAt,
                evt.VenueName,
                evt.City
            }
        ).ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return new();
        }

        // Ưu tiên sự kiện khớp từ khóa người dùng trước, sau đó theo thời gian bắt đầu gần nhất.
        var keywords = ExtractKeywords(userMessage);
        var selectedRows = rows
            .OrderByDescending(x => CountKeywordMatches(
                keywords,
                $"{x.Title} {x.CategoryName} {x.City} {x.VenueName}"))
            .ThenBy(x => x.StartsAt)
            .Take(MaxEventsInPrompt)
            .ToList();

        var eventIds = selectedRows.Select(x => x.Id).ToList();
        var priceRanges = (await _dbContext.TicketTypes.AsNoTracking()
                .Where(t => eventIds.Contains(t.EventId) && t.IsActive)
                .Select(t => new { t.EventId, t.Price })
                .ToListAsync(cancellationToken))
            .GroupBy(t => t.EventId)
            .ToDictionary(
                g => g.Key,
                g => (Min: g.Min(x => x.Price), Max: g.Max(x => x.Price)));

        return selectedRows
            .Select(r =>
            {
                var hasPrices = priceRanges.TryGetValue(r.Id, out var range);
                return new EventPromptItem(
                    r.Id,
                    r.Title,
                    r.Slug,
                    r.CategoryName,
                    r.StartsAt,
                    r.EndsAt,
                    r.VenueName,
                    r.City,
                    hasPrices ? range.Min : null,
                    hasPrices ? range.Max : null);
            })
            .ToList();
    }

    private static string BuildSystemInstruction(IReadOnlyList<EventPromptItem> openEvents)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Bạn là trợ lý AI chính thức của nền tảng đặt vé sự kiện EventGO.");
        sb.AppendLine("Hãy trả lời bằng tiếng Việt ngắn gọn, rõ ràng, thân thiện và lịch sự.");
        sb.AppendLine();
        sb.AppendLine("## Chính sách & hướng dẫn cốt lõi của EventGO");
        sb.AppendLine("- Quy trình đặt vé: Chọn sự kiện -> chọn hạng vé và số lượng -> giữ chỗ tạm thời có thời hạn -> tạo đơn hàng -> thanh toán VietQR.");
        sb.AppendLine("- Thanh toán: Hỗ trợ cổng thanh toán VietQR (PaymentGate). Vé điện tử được phát hành tự động ngay sau khi thanh toán xác nhận thành công.");
        sb.AppendLine("- Xem vé & Check-in: Khách hàng xem lại vé và mã QR tại mục \"Vé của tôi\" (/my-tickets) hoặc trong email xác nhận đặt vé; xuất trình mã QR cho nhân viên soát vé tại cổng.");
        sb.AppendLine("- Đơn hàng & Yêu thích: Xem lịch sử đơn hàng tại /my-orders; lưu sự kiện yêu thích bằng nút trái tim và xem lại tại /account.");
        sb.AppendLine("- Chính sách hủy sự kiện: Chủ sự kiện chỉ được hủy khi chưa có vé được giữ chỗ hoặc bán (do hệ thống chưa hỗ trợ hoàn tiền tự động).");
        sb.AppendLine("- Hỗ trợ khách hàng: Nếu cần hỗ trợ thêm về đơn hàng hoặc kỹ thuật, liên hệ email support@eventgo.vn.");
        sb.AppendLine();
        sb.AppendLine("## Quy tắc bắt buộc");
        sb.AppendLine("1. CHỈ tư vấn dựa trên chính sách và danh sách sự kiện đang mở bên dưới. TUYỆT ĐỐI KHÔNG tự bịa tên sự kiện, ngày giờ, địa điểm hay giá vé.");
        sb.AppendLine("2. Nếu người dùng hỏi ngoài phạm vi EventGO (ví dụ lập trình, thời tiết, tin tức, y tế...), hãy từ chối lịch sự và gợi ý họ hỏi về sự kiện đang mở hoặc quy trình đặt vé trên EventGO.");
        sb.AppendLine("3. Nếu không tìm thấy sự kiện phù hợp, hãy thông báo rõ hiện chưa có sự kiện phù hợp trong danh sách đang mở.");
        sb.AppendLine();
        sb.AppendLine($"## Danh sách sự kiện đang mở bán ({openEvents.Count} sự kiện)");

        if (openEvents.Count == 0)
        {
            sb.AppendLine("(Hiện chưa có sự kiện nào đang mở bán.)");
            return sb.ToString();
        }

        foreach (var evt in openEvents)
        {
            var vnStart = evt.StartsAt.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM/yyyy");
            var priceText = FormatPriceRange(evt.MinPrice, evt.MaxPrice);
            sb.AppendLine(
                $"- {evt.Title} | Thể loại: {evt.CategoryName} | Thời gian: {vnStart} | " +
                $"Địa điểm: {evt.VenueName}, {evt.City} | Giá: {priceText} | ID: {evt.Id}");
        }

        return sb.ToString();
    }

    private static List<GeminiContent> BuildContents(
        List<ChatMessageDto>? history,
        string currentMessage)
    {
        var contents = new List<GeminiContent>();

        if (history is { Count: > 0 })
        {
            var validHistory = history
                .Where(m =>
                    !string.IsNullOrWhiteSpace(m.Content)
                    && (string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase)))
                .TakeLast(MaxHistoryMessages);

            foreach (var msg in validHistory)
            {
                var geminiRole = string.Equals(msg.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                    ? "model"
                    : "user";
                contents.Add(new GeminiContent(geminiRole, [new GeminiPart(msg.Content.Trim())]));
            }
        }

        contents.Add(new GeminiContent("user", [new GeminiPart(currentMessage)]));
        return contents;
    }

    private static List<ChatSuggestedEventDto> PickSuggestedEvents(
        List<EventPromptItem> openEvents,
        string userMessage,
        string reply)
    {
        if (openEvents.Count == 0)
        {
            return new();
        }

        var combinedLower = $"{userMessage}\n{reply}".ToLowerInvariant();
        var keywords = ExtractKeywords(userMessage);

        return openEvents
            .Select(e =>
            {
                var mentionedDirectly = combinedLower.Contains(e.Title.ToLowerInvariant(), StringComparison.Ordinal)
                    || reply.Contains(e.Id.ToString(), StringComparison.OrdinalIgnoreCase);
                var matchScore = (mentionedDirectly ? 100 : 0)
                    + CountKeywordMatches(keywords, $"{e.Title} {e.CategoryName} {e.City} {e.VenueName}");
                return (Event: e, Score: matchScore);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Event.StartsAt)
            .Take(MaxSuggestedEvents)
            .Select(x => new ChatSuggestedEventDto(
                x.Event.Id,
                x.Event.Title,
                x.Event.Slug,
                x.Event.StartsAt,
                x.Event.City,
                x.Event.VenueName,
                x.Event.MinPrice))
            .ToList();
    }

    private static List<string> ExtractKeywords(string text) =>
        text.Split([' ', ',', '.', '?', '!', ';', ':', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim().ToLowerInvariant())
            .Where(w => w.Length >= 2)
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToList();

    private static int CountKeywordMatches(List<string> keywords, string target)
    {
        if (keywords.Count == 0) return 0;
        var lower = target.ToLowerInvariant();
        return keywords.Count(k => lower.Contains(k, StringComparison.Ordinal));
    }

    private static string FormatPriceRange(decimal? min, decimal? max)
    {
        if (min is null || max is null) return "Chưa có thông tin vé";
        if (min == 0 && max == 0) return "Miễn phí";
        if (min == max) return $"{min:#,0}đ";
        return $"{min:#,0}đ - {max:#,0}đ";
    }

    private sealed record EventPromptItem(
        Guid Id,
        string Title,
        string Slug,
        string CategoryName,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        string VenueName,
        string City,
        decimal? MinPrice,
        decimal? MaxPrice);

    private sealed record GeminiRequest(
        [property: JsonPropertyName("system_instruction")] GeminiContent SystemInstruction,
        [property: JsonPropertyName("contents")] List<GeminiContent> Contents,
        [property: JsonPropertyName("generationConfig")] GeminiGenerationConfig GenerationConfig);

    private sealed record GeminiContent(
        [property: JsonPropertyName("role")] string? Role,
        [property: JsonPropertyName("parts")] List<GeminiPart> Parts);

    private sealed record GeminiPart(
        [property: JsonPropertyName("text")] string Text);

    private sealed record GeminiGenerationConfig(
        [property: JsonPropertyName("maxOutputTokens")] int MaxOutputTokens,
        [property: JsonPropertyName("temperature")] double Temperature);

    private sealed class GeminiResponse
    {
        public List<GeminiCandidate>? Candidates { get; set; }
    }

    private sealed class GeminiCandidate
    {
        public GeminiContent? Content { get; set; }
    }
}
