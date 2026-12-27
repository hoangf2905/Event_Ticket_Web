using System.Data;
using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Authentication;

public sealed class AccountAdministrationService
    : IAccountAdministrationService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly EventGoDbContext _dbContext;
    private readonly IAdminAuditLogger _auditLogger;

    public AccountAdministrationService(
        UserManager<ApplicationUser> userManager,
        EventGoDbContext dbContext,
        IAdminAuditLogger auditLogger)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _auditLogger = auditLogger;
    }

    public async Task<(List<AdminUserResponse> Items, int TotalCount)> ListUsersAsync(
        AdminUserListQuery query,
        CancellationToken cancellationToken = default)
    {
        var usersQuery = _dbContext.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var keyword = query.Search.Trim();
            var normalizedKeyword = keyword.ToUpperInvariant();
            usersQuery = usersQuery.Where(u =>
                u.FullName.Contains(keyword)
                || (u.Email != null && u.Email.Contains(keyword))
                || (u.NormalizedEmail != null && u.NormalizedEmail.Contains(normalizedKeyword))
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(keyword)));
        }

        if (query.IsActive.HasValue)
        {
            var isActive = query.IsActive.Value;
            usersQuery = usersQuery.Where(u => u.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var canonicalRole = GetCanonicalRole(query.Role);
            if (canonicalRole is null)
            {
                return ([], 0);
            }

            var normalizedRole = canonicalRole.ToUpperInvariant();
            usersQuery = usersQuery.Where(u =>
                _dbContext.UserRoles.Any(ur =>
                    ur.UserId == u.Id
                    && _dbContext.Roles.Any(r =>
                        r.Id == ur.RoleId && r.NormalizedName == normalizedRole)));
        }

        var totalCount = await usersQuery.CountAsync(cancellationToken);

        // Chỉ chiếu các trường hiển thị cho Admin (không tải hash/stamp/token).
        var page = await usersQuery
            .OrderByDescending(u => u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.CreatedAt,
                u.IsActive,
                u.EmailConfirmed,
                u.MustChangePassword
            })
            .ToListAsync(cancellationToken);

        var userIds = page.Select(u => u.Id).ToList();
        var roleMap = userIds.Count == 0
            ? new Dictionary<Guid, string[]>()
            : (await (
                    from ur in _dbContext.UserRoles.AsNoTracking()
                    join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                    where userIds.Contains(ur.UserId) && r.Name != null
                    select new { ur.UserId, RoleName = r.Name! }
                ).ToListAsync(cancellationToken))
                .GroupBy(x => x.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.RoleName).Order(StringComparer.Ordinal).ToArray());

        var items = page
            .Select(u => new AdminUserResponse
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                PhoneNumber = u.PhoneNumber,
                SystemRoles = roleMap.TryGetValue(u.Id, out var roles) ? roles : [],
                CreatedAt = u.CreatedAt,
                IsActive = u.IsActive,
                EmailConfirmed = u.EmailConfirmed,
                MustChangePassword = u.MustChangePassword
            })
            .ToList();

        return (items, totalCount);
    }

    public async Task<AdminUserResponse?> FindUserByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return null;
        }

        return await MapUserAsync(user);
    }

    public async Task<AccountAdministrationResult> AssignSystemRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        string role,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return new(AccountAdministrationError.SelfModificationNotAllowed);
        }

        var canonicalRole = GetCanonicalRole(role);
        if (canonicalRole is null)
        {
            return new(AccountAdministrationError.InvalidRole);
        }

        var user = await _userManager.FindByIdAsync(targetUserId.ToString());
        if (user is null)
        {
            return new(AccountAdministrationError.UserNotFound);
        }

        try
        {
            // Serializable: hai Admin hạ quyền nhau cùng lúc sẽ phải xếp hàng,
            // lệnh thứ hai thấy người gọi đã mất quyền và bị chặn.
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var guardError = await CheckAdminGuardsAsync(
                actorUserId,
                targetUserId,
                removesAdmin: canonicalRole != SystemRoles.PlatformAdmin,
                cancellationToken);

            if (guardError != AccountAdministrationError.None)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(guardError);
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            var rolesToRemove = currentRoles
                .Where(SystemRoles.All.Contains)
                .Where(current => !string.Equals(
                    current,
                    canonicalRole,
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (rolesToRemove.Length > 0)
            {
                var removeResult = await _userManager.RemoveFromRolesAsync(
                    user,
                    rolesToRemove);
                if (!removeResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return new(AccountAdministrationError.Conflict);
                }
            }

            if (!currentRoles.Contains(
                canonicalRole,
                StringComparer.OrdinalIgnoreCase))
            {
                var addResult = await _userManager.AddToRoleAsync(
                    user,
                    canonicalRole);
                if (!addResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return new(AccountAdministrationError.Conflict);
                }
            }

            // Lưu cùng SaveChanges của UpdateSecurityStampAsync bên dưới,
            // trong transaction đang mở.
            var rolesAfter = currentRoles
                .Except(rolesToRemove, StringComparer.OrdinalIgnoreCase)
                .Append(canonicalRole)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal)
                .ToArray();
            _auditLogger.Add(
                actorUserId,
                AdminAuditActions.UserAssignRole,
                AdminAuditTargets.User,
                targetUserId.ToString(),
                new { roles = currentRoles.Order(StringComparer.Ordinal).ToArray() },
                new { roles = rolesAfter });

            var stampResult = await _userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(AccountAdministrationError.Conflict);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception.IsDeadlock())
        {
            _dbContext.ChangeTracker.Clear();
            return new(AccountAdministrationError.Conflict);
        }

        return new(AccountAdministrationError.None, await MapUserAsync(user));
    }

    /// <summary>Vai được cấp bằng tài khoản do Admin tạo (BR13).</summary>
    private static readonly string[] StaffAccountRoles =
    [
        SystemRoles.CheckInStaff,
        SystemRoles.PlatformAdmin
    ];

    public async Task<CreateStaffAccountResult> CreateStaffAccountAsync(
        Guid actorUserId,
        CreateStaffAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        var role = StaffAccountRoles.FirstOrDefault(candidate => string.Equals(
            candidate,
            request.Role.Trim(),
            StringComparison.OrdinalIgnoreCase));
        if (role is null)
        {
            return new(AccountAdministrationError.InvalidRole);
        }

        var email = request.Email.Trim();
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return new(AccountAdministrationError.EmailExists);
        }

        var temporaryPassword = TemporaryPasswords.Generate();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            IsActive = true,
            MustChangePassword = true,
            // Admin cấp tài khoản cho người đã biết: không cần xác nhận email (FR07).
            EmailConfirmed = true
        };

        try
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            // Người gọi phải vẫn là Admin đang hoạt động (không tin claim trong JWT).
            var guardError = await CheckAdminGuardsAsync(
                actorUserId,
                user.Id,
                removesAdmin: false,
                cancellationToken);
            if (guardError != AccountAdministrationError.None)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(guardError);
            }

            var createResult = await _userManager.CreateAsync(user, temporaryPassword);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                // Hai Admin tạo cùng email một lúc: Identity báo trùng.
                return new(createResult.Errors.Any(error =>
                        error.Code is "DuplicateEmail" or "DuplicateUserName")
                    ? AccountAdministrationError.EmailExists
                    : AccountAdministrationError.Conflict);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(AccountAdministrationError.Conflict);
            }

            // NFR02, NFR05: không bao giờ ghi mật khẩu tạm vào nhật ký.
            _auditLogger.Add(
                actorUserId,
                AdminAuditActions.UserCreate,
                AdminAuditTargets.User,
                user.Id.ToString(),
                before: null,
                after: new
                {
                    email,
                    fullName = user.FullName,
                    role,
                    mustChangePassword = true
                });
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            _dbContext.ChangeTracker.Clear();
            return new(AccountAdministrationError.EmailExists);
        }

        var created = await FindUserByEmailAsync(email, cancellationToken);
        return new(AccountAdministrationError.None, created, temporaryPassword);
    }

    public async Task<AccountAdministrationResult> UpdateAccountStatusAsync(
        Guid actorUserId,
        Guid targetUserId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return new(AccountAdministrationError.SelfModificationNotAllowed);
        }

        var user = await _userManager.FindByIdAsync(targetUserId.ToString());
        if (user is null)
        {
            return new(AccountAdministrationError.UserNotFound);
        }

        try
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var guardError = await CheckAdminGuardsAsync(
                actorUserId,
                targetUserId,
                removesAdmin: !isActive,
                cancellationToken);

            if (guardError == AccountAdministrationError.None
                && !isActive
                && await OwnsActiveOrganizationAsync(targetUserId, cancellationToken))
            {
                guardError = AccountAdministrationError.OwnsActiveOrganizations;
            }

            if (guardError != AccountAdministrationError.None)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(guardError);
            }

            _auditLogger.Add(
                actorUserId,
                AdminAuditActions.UserUpdateStatus,
                AdminAuditTargets.User,
                targetUserId.ToString(),
                new { isActive = user.IsActive },
                new { isActive });

            user.IsActive = isActive;
            user.SecurityStamp = Guid.NewGuid().ToString();
            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(AccountAdministrationError.Conflict);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception.IsDeadlock())
        {
            _dbContext.ChangeTracker.Clear();
            return new(AccountAdministrationError.Conflict);
        }

        return new(AccountAdministrationError.None, await MapUserAsync(user));
    }

    /// <summary>
    /// Chạy trong transaction Serializable:
    /// 1. Người gọi phải vẫn là PlatformAdmin đang hoạt động (đọc lại từ DB,
    ///    không tin claim trong JWT vì có thể vừa bị hạ quyền).
    /// 2. Nếu thao tác tước quyền Admin của target (hạ quyền hoặc khóa),
    ///    phải còn ít nhất một Admin đang hoạt động khác.
    /// </summary>
    private async Task<AccountAdministrationError> CheckAdminGuardsAsync(
        Guid actorUserId,
        Guid targetUserId,
        bool removesAdmin,
        CancellationToken cancellationToken)
    {
        var activeAdminIds = await GetActiveAdminIdsAsync(cancellationToken);

        if (!activeAdminIds.Contains(actorUserId))
        {
            return AccountAdministrationError.ActorNotAuthorized;
        }

        if (removesAdmin
            && activeAdminIds.Contains(targetUserId)
            && activeAdminIds.Count(id => id != targetUserId) == 0)
        {
            return AccountAdministrationError.LastPlatformAdmin;
        }

        return AccountAdministrationError.None;
    }

    private Task<List<Guid>> GetActiveAdminIdsAsync(
        CancellationToken cancellationToken)
    {
        var normalizedAdminRole = SystemRoles.PlatformAdmin.ToUpperInvariant();

        return (
            from userRole in _dbContext.UserRoles
            join identityRole in _dbContext.Roles
                on userRole.RoleId equals identityRole.Id
            join user in _dbContext.Users
                on userRole.UserId equals user.Id
            where identityRole.NormalizedName == normalizedAdminRole
                && user.IsActive
            select user.Id
        ).ToListAsync(cancellationToken);
    }

    private Task<bool> OwnsActiveOrganizationAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        (
            from member in _dbContext.OrganizationMembers
            join organization in _dbContext.Organizations
                on member.OrganizationId equals organization.Id
            where member.UserId == userId
                && member.Role == OrganizationMemberRole.Owner
                && member.IsActive
                && organization.IsActive
            select member.Id
        ).AnyAsync(cancellationToken);

    private async Task<AdminUserResponse> MapUserAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        return new AdminUserResponse
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            SystemRoles = roles.Order(StringComparer.Ordinal).ToArray(),
            CreatedAt = user.CreatedAt,
            IsActive = user.IsActive,
            EmailConfirmed = user.EmailConfirmed,
            MustChangePassword = user.MustChangePassword
        };
    }

    // Trả về tên vai trò chuẩn (đúng hoa/thường) hoặc null nếu không hợp lệ.
    private static string? GetCanonicalRole(string role) =>
        SystemRoles.All.FirstOrDefault(canonical => string.Equals(
            canonical,
            role.Trim(),
            StringComparison.OrdinalIgnoreCase));
}
