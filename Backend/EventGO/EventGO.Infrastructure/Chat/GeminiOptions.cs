namespace EventGO.Infrastructure.Chat;

public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";

    /// <summary>Đọc từ User Secrets hoặc biến môi trường Gemini__ApiKey. Không commit key vào git.</summary>
    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "gemini-2.5-flash";

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";

    public int TimeoutSeconds { get; set; } = 15;

    public int MaxOutputTokens { get; set; } = 1024;
}
