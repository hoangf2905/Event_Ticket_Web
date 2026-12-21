namespace EventGO.Application.Organizations.Dtos;

public class OrganizationResponse
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string ContactEmail { get; set; } = string.Empty;

    public string ContactPhone { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string MyRole { get; set; } = string.Empty;

    /// <summary>
    /// Tổ chức cá nhân của người đang xem: được tạo từ yêu cầu Ban tổ chức Admin đã
    /// duyệt (FR10), và là nơi nhận sự kiện tạo không chỉ định tổ chức (UC14).
    /// </summary>
    public bool IsPersonal { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}