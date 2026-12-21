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

    [Required, MaxLength(30)]
    public string ContactPhone { get; set; } = string.Empty;

    [Required, MaxLength(2000)]
    public string Description { get; set; } = string.Empty;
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
    DateTimeOffset? ReviewedAt);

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

    /// <summary>Danh sách cho Admin. Chờ duyệt: gửi trước xếp trước.</summary>
    Task<List<OrganizerApplicationResponse>> GetForReviewAsync(
        OrganizerApplicationStatus status,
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
