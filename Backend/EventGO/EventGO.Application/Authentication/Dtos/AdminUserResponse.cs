using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Authentication.Dtos;

/// <summary>
/// Thông tin tài khoản cho PlatformAdmin: thêm trạng thái hoạt động
/// và xác nhận email so với UserResponse, để Admin theo dõi và quản lý.
/// </summary>
public class AdminUserResponse : UserResponse
{
    public bool IsActive { get; set; }

    public bool EmailConfirmed { get; set; }
}

/// <summary>Bộ lọc và phân trang danh sách tài khoản cho PlatformAdmin.</summary>
public sealed class AdminUserListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Tìm gần đúng theo họ tên, email hoặc số điện thoại.</summary>
    [StringLength(256)]
    public string? Search { get; set; }

    /// <summary>Customer, Organizer, CheckInStaff hoặc PlatformAdmin.</summary>
    [StringLength(50)]
    public string? Role { get; set; }

    public bool? IsActive { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; set; } = DefaultPageSize;
}
