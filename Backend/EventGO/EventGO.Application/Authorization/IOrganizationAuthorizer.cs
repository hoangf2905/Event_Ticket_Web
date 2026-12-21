using EventGO.Domain.Enums;

namespace EventGO.Application.Authorization;

public sealed record OrganizationMembership(
    Guid MemberId,
    Guid OrganizationId,
    OrganizationMemberRole Role);

public interface IOrganizationAuthorizer
{
    /// <summary>
    /// Membership còn hiệu lực của user trong tổ chức đang hoạt động,
    /// hoặc null nếu user không thuộc tổ chức.
    /// </summary>
    Task<OrganizationMembership?> GetMembershipAsync(
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Membership của user trong tổ chức sở hữu sự kiện.
    /// </summary>
    Task<OrganizationMembership?> GetMembershipForEventAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Id phân công soát vé còn hiệu lực của user cho sự kiện, hoặc null.
    /// Hợp lệ khi tài khoản đang hoạt động, có vai CheckInStaff và tổ chức
    /// sở hữu sự kiện còn hoạt động (UC20, UC21).
    /// </summary>
    Task<Guid?> GetActiveStaffAssignmentIdAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
