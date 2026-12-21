using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Application.Organizers;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventGO.Infrastructure.Organizers;

public class OrganizerApplicationService : IOrganizerApplicationService
{
    private readonly EventGoDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TimeProvider _timeProvider;
    private readonly IAdminAuditLogger _auditLogger;
    private readonly IOrganizerApplicationNotifier _notifier;
    private readonly ILogger<OrganizerApplicationService> _logger;

    public OrganizerApplicationService(
        EventGoDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        TimeProvider timeProvider,
        IAdminAuditLogger auditLogger,
        IOrganizerApplicationNotifier notifier,
        ILogger<OrganizerApplicationService> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _timeProvider = timeProvider;
        _auditLogger = auditLogger;
        _notifier = notifier;
        _logger = logger;
    }

    public async Task<OrganizerApplicationResult> SubmitAsync(
        Guid userId,
        SubmitOrganizerApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return new OrganizerApplicationResult(OrganizerApplicationError.NotFound);
        }

        // FR10: chỉ Khách hàng mới đăng ký làm Ban tổ chức. Ban tổ chức và
        // Admin đã có quyền tạo sự kiện; Nhân viên check-in là tài khoản do Admin
        // cấp và mỗi tài khoản chỉ giữ một vai (BR12, BR13).
        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains(SystemRoles.Organizer)
            || roles.Contains(SystemRoles.PlatformAdmin)
            || roles.Contains(SystemRoles.CheckInStaff))
        {
            return new OrganizerApplicationResult(OrganizerApplicationError.AlreadyOrganizer);
        }

        // UC04 ngoại lệ 4: không gửi trùng, báo lại trạng thái yêu cầu đang chờ.
        if (await FindPendingAsync(userId, cancellationToken) is { } pending)
        {
            return new OrganizerApplicationResult(
                OrganizerApplicationError.PendingExists,
                pending);
        }

        var application = new OrganizerApplication
        {
            UserId = userId,
            OrganizationName = request.OrganizationName.Trim(),
            ContactEmail = request.ContactEmail.Trim(),
            ContactPhone = request.ContactPhone.Trim(),
            Description = request.Description.Trim(),
            Status = OrganizerApplicationStatus.Pending,
            CreatedAt = _timeProvider.GetUtcNow()
        };
        _dbContext.OrganizerApplications.Add(application);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Hai request gửi cùng lúc: unique index IX_OrganizerApplications_UserId_Pending
            // chỉ cho một bản ghi Chờ duyệt lọt qua, request còn lại báo trùng.
            _dbContext.ChangeTracker.Clear();
            if (await FindPendingAsync(userId, cancellationToken) is { } existing)
            {
                return new OrganizerApplicationResult(
                    OrganizerApplicationError.PendingExists,
                    existing);
            }

            throw;
        }

        return new OrganizerApplicationResult(
            OrganizerApplicationError.None,
            ToResponse(application, user, roles.Order(StringComparer.Ordinal).ToArray()));
    }

    public async Task<List<OrganizerApplicationResponse>> GetMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await Query()
            .Where(x => x.Application.UserId == userId)
            .OrderByDescending(x => x.Application.CreatedAt)
            .ThenByDescending(x => x.Application.Id)
            .ToListAsync(cancellationToken);

        return await ToResponsesAsync(rows, cancellationToken);
    }

    public async Task<(List<OrganizerApplicationResponse> Items, int TotalCount)> GetForReviewAsync(
        OrganizerApplicationStatus status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = Query().Where(x => x.Application.Status == status);
        var totalCount = await query.CountAsync(cancellationToken);

        // Hàng chờ duyệt: gửi trước xử lý trước. Đã xử lý: mới xử lý lên đầu.
        // Id làm khóa phụ để phân trang ổn định khi trùng thời điểm (NFR10).
        var ordered = status == OrganizerApplicationStatus.Pending
            ? query.OrderBy(x => x.Application.CreatedAt).ThenBy(x => x.Application.Id)
            : query.OrderByDescending(x => x.Application.ReviewedAt).ThenByDescending(x => x.Application.Id);

        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (await ToResponsesAsync(rows, cancellationToken), totalCount);
    }

    public async Task<OrganizerApplicationResult> ApproveAsync(
        Guid applicationId,
        Guid adminUserId,
        string? note,
        CancellationToken cancellationToken = default)
    {
        var reviewNote = note?.Trim() is { Length: > 0 } trimmed ? trimmed : "Đã duyệt.";

        try
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var application = await _dbContext.OrganizerApplications
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == applicationId, cancellationToken);
            if (application is null)
            {
                return new(OrganizerApplicationError.NotFound);
            }

            if (application.Status != OrganizerApplicationStatus.Pending)
            {
                return new(OrganizerApplicationError.AlreadyReviewed);
            }

            var user = await _userManager.FindByIdAsync(application.UserId.ToString());
            if (user is null)
            {
                return new(OrganizerApplicationError.NotFound);
            }

            // BR12: mỗi tài khoản một vai hệ thống. Không đổi tài khoản Admin hay
            // Nhân viên check-in (do Admin cấp, BR13) sang Ban tổ chức.
            var rolesBefore = await _userManager.GetRolesAsync(user);
            if (rolesBefore.Contains(SystemRoles.PlatformAdmin, StringComparer.OrdinalIgnoreCase)
                || rolesBefore.Contains(SystemRoles.CheckInStaff, StringComparer.OrdinalIgnoreCase))
            {
                return new(OrganizerApplicationError.AlreadyOrganizer);
            }

            var now = _timeProvider.GetUtcNow();
            if (!await ClaimPendingAsync(
                    applicationId,
                    OrganizerApplicationStatus.Approved,
                    adminUserId,
                    reviewNote,
                    now,
                    cancellationToken))
            {
                return new(OrganizerApplicationError.AlreadyReviewed);
            }

            var rolesToRemove = rolesBefore
                .Where(SystemRoles.All.Contains)
                .Where(role => !string.Equals(role, SystemRoles.Organizer, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (rolesToRemove.Length > 0
                && !(await _userManager.RemoveFromRolesAsync(user, rolesToRemove)).Succeeded)
            {
                return new(OrganizerApplicationError.Conflict);
            }

            if (!rolesBefore.Contains(SystemRoles.Organizer, StringComparer.OrdinalIgnoreCase)
                && !(await _userManager.AddToRoleAsync(user, SystemRoles.Organizer)).Succeeded)
            {
                return new(OrganizerApplicationError.Conflict);
            }

            // FR10, FR13, FR15: thông tin tổ chức Admin vừa duyệt là "nhà tổ chức"
            // của các sự kiện BTC tạo (UC14 không nhập lại tên BTC).
            var (organizationBefore, organizationAfter) =
                await ApplyApprovedOrganizationAsync(application, now, cancellationToken);

            // Không đổi security stamp: phiên hiện tại vẫn dùng được và vai mới
            // có hiệu lực từ lần đăng nhập hoặc làm mới token kế tiếp (UC22 bước 6).
            var rolesAfter = rolesBefore
                .Except(rolesToRemove, StringComparer.OrdinalIgnoreCase)
                .Append(SystemRoles.Organizer)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal)
                .ToArray();
            _auditLogger.Add(
                adminUserId,
                AdminAuditActions.OrganizerApplicationApprove,
                AdminAuditTargets.OrganizerApplication,
                applicationId.ToString(),
                new
                {
                    status = OrganizerApplicationStatus.Pending.ToString(),
                    roles = rolesBefore.Order(StringComparer.Ordinal).ToArray(),
                    organization = organizationBefore
                },
                new
                {
                    status = OrganizerApplicationStatus.Approved.ToString(),
                    roles = rolesAfter,
                    organization = organizationAfter
                },
                reviewNote);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
            when (exception is DbUpdateConcurrencyException || exception.IsDeadlock())
        {
            // UC22 ngoại lệ 4: dữ liệu vừa bị thao tác khác thay đổi, transaction đã
            // rollback; Admin tải lại rồi thử lại.
            _dbContext.ChangeTracker.Clear();
            return new(OrganizerApplicationError.Conflict);
        }

        return await CompleteReviewAsync(applicationId, cancellationToken);
    }

    public async Task<OrganizerApplicationResult> RejectAsync(
        Guid applicationId,
        Guid adminUserId,
        string? note,
        CancellationToken cancellationToken = default)
    {
        // FR66: từ chối phải kèm lý do.
        var reason = note?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return new(OrganizerApplicationError.NoteRequired);
        }

        try
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var application = await _dbContext.OrganizerApplications
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == applicationId, cancellationToken);
            if (application is null)
            {
                return new(OrganizerApplicationError.NotFound);
            }

            if (application.Status != OrganizerApplicationStatus.Pending)
            {
                return new(OrganizerApplicationError.AlreadyReviewed);
            }

            if (!await ClaimPendingAsync(
                    applicationId,
                    OrganizerApplicationStatus.Rejected,
                    adminUserId,
                    reason,
                    _timeProvider.GetUtcNow(),
                    cancellationToken))
            {
                return new(OrganizerApplicationError.AlreadyReviewed);
            }

            _auditLogger.Add(
                adminUserId,
                AdminAuditActions.OrganizerApplicationReject,
                AdminAuditTargets.OrganizerApplication,
                applicationId.ToString(),
                new { status = OrganizerApplicationStatus.Pending.ToString() },
                new { status = OrganizerApplicationStatus.Rejected.ToString() },
                reason);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
            when (exception is DbUpdateConcurrencyException || exception.IsDeadlock())
        {
            // UC22 ngoại lệ 4: dữ liệu vừa bị thao tác khác thay đổi, transaction đã
            // rollback; Admin tải lại rồi thử lại.
            _dbContext.ChangeTracker.Clear();
            return new(OrganizerApplicationError.Conflict);
        }

        return await CompleteReviewAsync(applicationId, cancellationToken);
    }

    /// <summary>
    /// Tạo tổ chức cá nhân của BTC từ thông tin đã duyệt, hoặc cập nhật tổ chức cá
    /// nhân sẵn có (BTC từng bị hạ vai rồi đăng ký lại). Không mở khóa tổ chức bị khóa.
    /// Trả về ảnh chụp trước/sau cho nhật ký quản trị.
    /// </summary>
    private async Task<(object? Before, object After)> ApplyApprovedOrganizationAsync(
        OrganizerApplication application,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var organization = await _dbContext.Organizations
            .SingleOrDefaultAsync(x => x.PersonalOwnerUserId == application.UserId, cancellationToken);

        object? before = null;
        if (organization is null)
        {
            organization = new Organization
            {
                PersonalOwnerUserId = application.UserId,
                Address = string.Empty,
                CreatedAt = now
            };
            _dbContext.Organizations.Add(organization);
            _dbContext.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = organization.Id,
                UserId = application.UserId,
                Role = OrganizationMemberRole.Owner
            });
        }
        else
        {
            before = OrganizationSnapshot(organization);
        }

        organization.Name = application.OrganizationName;
        organization.ContactEmail = application.ContactEmail;
        organization.ContactPhone = application.ContactPhone;
        organization.Description = application.Description;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return (before, OrganizationSnapshot(organization));
    }

    private static object OrganizationSnapshot(Organization organization) => new
    {
        id = organization.Id,
        name = organization.Name,
        contactEmail = organization.ContactEmail,
        contactPhone = organization.ContactPhone,
        description = organization.Description
    };

    /// <summary>
    /// Chuyển yêu cầu khỏi Chờ duyệt bằng một lệnh UPDATE có điều kiện. Hai
    /// Admin xử lý cùng lúc thì lệnh thứ hai chờ khóa dòng, sau đó không còn
    /// dòng Chờ duyệt nào để cập nhật và nhận AlreadyReviewed (UC22 ngoại lệ 3).
    /// </summary>
    private async Task<bool> ClaimPendingAsync(
        Guid applicationId,
        OrganizerApplicationStatus status,
        Guid adminUserId,
        string reviewNote,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var updated = await _dbContext.OrganizerApplications
            .Where(x => x.Id == applicationId && x.Status == OrganizerApplicationStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.ReviewedByUserId, adminUserId)
                    .SetProperty(x => x.ReviewedAt, now)
                    .SetProperty(x => x.ReviewNote, reviewNote),
                cancellationToken);

        return updated == 1;
    }

    /// <summary>Đọc lại sau khi commit rồi báo cho người nộp (FR50).</summary>
    private async Task<OrganizerApplicationResult> CompleteReviewAsync(
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        var row = await Query()
            .SingleAsync(x => x.Application.Id == applicationId, CancellationToken.None);
        var response = (await ToResponsesAsync([row], CancellationToken.None)).Single();

        try
        {
            // Quyết định đã commit: client hủy request cũng không bỏ thông báo (NFR12).
            await _notifier.NotifyResultAsync(response, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // NFR12: thao tác duyệt đã lưu, lỗi gửi thông báo không làm hỏng kết quả.
            _logger.LogError(
                exception,
                "Không gửi được thông báo kết quả duyệt yêu cầu Ban tổ chức {ApplicationId}.",
                applicationId);
        }

        return new(OrganizerApplicationError.None, response);
    }

    private async Task<OrganizerApplicationResponse?> FindPendingAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await Query()
            .Where(x => x.Application.UserId == userId
                && x.Application.Status == OrganizerApplicationStatus.Pending)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : (await ToResponsesAsync([row], cancellationToken)).Single();
    }

    private IQueryable<ApplicationRow> Query() =>
        from application in _dbContext.OrganizerApplications.AsNoTracking()
        join user in _dbContext.Users.AsNoTracking()
            on application.UserId equals user.Id
        select new ApplicationRow { Application = application, User = user };

    private async Task<List<OrganizerApplicationResponse>> ToResponsesAsync(
        IReadOnlyCollection<ApplicationRow> rows,
        CancellationToken cancellationToken)
    {
        var userIds = rows.Select(x => x.User.Id).Distinct().ToList();
        var roleRows = await (
                from userRole in _dbContext.UserRoles.AsNoTracking()
                join role in _dbContext.Roles.AsNoTracking()
                    on userRole.RoleId equals role.Id
                where userIds.Contains(userRole.UserId)
                select new { userRole.UserId, role.Name })
            .ToListAsync(cancellationToken);
        var rolesByUser = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(x => x.Name!).Order(StringComparer.Ordinal).ToArray());

        return rows
            .Select(x => ToResponse(
                x.Application,
                x.User,
                rolesByUser.GetValueOrDefault(x.User.Id) ?? []))
            .ToList();
    }

    private static OrganizerApplicationResponse ToResponse(
        OrganizerApplication application,
        ApplicationUser user,
        IReadOnlyList<string> applicantSystemRoles) =>
        new(
            application.Id,
            application.UserId,
            user.FullName,
            user.Email ?? string.Empty,
            application.OrganizationName,
            application.ContactEmail,
            application.ContactPhone,
            application.Description,
            application.Status.ToString(),
            application.ReviewNote,
            application.CreatedAt,
            application.ReviewedAt,
            applicantSystemRoles);

    private sealed class ApplicationRow
    {
        public required OrganizerApplication Application { get; init; }

        public required ApplicationUser User { get; init; }
    }
}
