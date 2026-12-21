using EventGO.Application.Authentication;
using EventGO.Application.Authorization;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Authorization;

public sealed class OrganizationAuthorizer : IOrganizationAuthorizer
{
    private readonly EventGoDbContext _dbContext;

    public OrganizationAuthorizer(EventGoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<OrganizationMembership?> GetMembershipAsync(
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return (
            from member in _dbContext.OrganizationMembers.AsNoTracking()
            join organization in _dbContext.Organizations.AsNoTracking()
                on member.OrganizationId equals organization.Id
            where member.OrganizationId == organizationId
                && member.UserId == userId
                && member.IsActive
                && organization.IsActive
            select new OrganizationMembership(
                member.Id,
                member.OrganizationId,
                member.Role)
        ).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<OrganizationMembership?> GetMembershipForEventAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var organizationId = await _dbContext.Events
            .AsNoTracking()
            .Where(x => x.Id == eventId)
            .Select(x => (Guid?)x.OrganizationId)
            .SingleOrDefaultAsync(cancellationToken);

        return organizationId is null
            ? null
            : await GetMembershipAsync(
                organizationId.Value,
                userId,
                cancellationToken);
    }

    public Task<Guid?> GetActiveStaffAssignmentIdAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var staffRole = SystemRoles.CheckInStaff.ToUpperInvariant();

        // UC21: phân công còn hiệu lực đúng sự kiện, tài khoản đang hoạt động và
        // vẫn giữ vai Nhân viên check-in, tổ chức sở hữu sự kiện chưa bị khóa.
        return (
            from assignment in _dbContext.EventStaffAssignments.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking()
                on assignment.StaffUserId equals user.Id
            join evt in _dbContext.Events.AsNoTracking()
                on assignment.EventId equals evt.Id
            join organization in _dbContext.Organizations.AsNoTracking()
                on evt.OrganizationId equals organization.Id
            where assignment.EventId == eventId
                && assignment.IsActive
                && assignment.StaffUserId == userId
                && user.IsActive
                && organization.IsActive
                && (
                    from userRole in _dbContext.UserRoles
                    join role in _dbContext.Roles on userRole.RoleId equals role.Id
                    where userRole.UserId == user.Id && role.NormalizedName == staffRole
                    select userRole.UserId
                ).Any()
            select (Guid?)assignment.Id
        ).SingleOrDefaultAsync(cancellationToken);
    }
}
