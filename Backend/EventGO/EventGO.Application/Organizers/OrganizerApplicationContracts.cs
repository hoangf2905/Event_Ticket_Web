using System.ComponentModel.DataAnnotations;
using EventGO.Domain.Enums;

namespace EventGO.Application.Organizers;

/// <summary>Thông tin tổ chức FR10 yêu cầu: tên, email, SĐT, mô tả.</summary>
public class SubmitOrganizerApplicationRequest
{
    [Required, MaxLength(150)]
    public string OrganizationName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(256)]
    public string ContactEmail { get; set; } = string.Empty;

    // NFR04, UC04 ngoại lệ 1: cùng quy tắc với biểu mẫu web.
    [Required, MaxLength(30)]
    [RegularExpression(@"^0\d{9,10}$", ErrorMessage = "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0.")]
    public string ContactPhone { get; set; } = string.Empty;

    [Required, MaxLength(2000)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Lọc và phân trang danh sách yêu cầu cho Admin (NFR10).</summary>
public class OrganizerApplicationReviewQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Tên trạng thái, không phân biệt hoa thường. Bỏ trống: Pending.</summary>
    public string? Status { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; set; } = DefaultPageSize;
}

public class ReviewOrganizerApplicationRequest
{
    [MaxLength(2000)]
    public string? Note { get; set; }
}

public sealed record OrganizerApplicationResponse(
    Guid Id,
    Guid UserId,
    string ApplicantName,
    string ApplicantEmail,
    string OrganizationName,
    string ContactEmail,
    string ContactPhone,
    string Description,
    string Status,
    string? ReviewNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt,
    // Vai hệ thống hiện tại của người nộp: Admin thấy ngay người đã là Admin/BTC.
    IReadOnlyList<string> ApplicantSystemRoles);

public enum OrganizerApplicationError
{
    None,
    NotFound,
    AlreadyOrganizer,
    PendingExists,
    AlreadyReviewed,
    NoteRequired,
    Conflict
}

/// <summary>
/// Kết quả thao tác. Với <see cref="OrganizerApplicationError.PendingExists"/>,
/// <see cref="Data"/> là yêu cầu đang chờ để báo lại trạng thái (UC04 ngoại lệ 4).
/// </summary>
public sealed record OrganizerApplicationResult(
    OrganizerApplicationError Error,
    OrganizerApplicationResponse? Data = null);

public interface IOrganizerApplicationService
{
    Task<OrganizerApplicationResult> SubmitAsync(
        Guid userId,
        SubmitOrganizerApplicationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Các yêu cầu của người dùng, mới nhất lên đầu.</summary>
    Task<List<OrganizerApplicationResponse>> GetMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Một trang danh sách cho Admin kèm tổng số. Chờ duyệt: gửi trước xếp trước;
    /// đã xử lý: mới xử lý lên đầu.
    /// </summary>
    Task<(List<OrganizerApplicationResponse> Items, int TotalCount)> GetForReviewAsync(
        OrganizerApplicationStatus status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<OrganizerApplicationResult> ApproveAsync(
        Guid applicationId,
        Guid adminUserId,
        string? note,
        CancellationToken cancellationToken = default);

    /// <summary>Lý do từ chối là bắt buộc (FR66).</summary>
    Task<OrganizerApplicationResult> RejectAsync(
        Guid applicationId,
        Guid adminUserId,
        string? note,
        CancellationToken cancellationToken = default);
}
