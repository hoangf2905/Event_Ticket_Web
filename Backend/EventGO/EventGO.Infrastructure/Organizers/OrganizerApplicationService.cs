using EventGO.Application.Authentication;
using EventGO.Application.Organizers;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Organizers;

public class OrganizerApplicationService : IOrganizerApplicationService
{
    private readonly EventGoDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TimeProvider _timeProvider;

    public OrganizerApplicationService(
        EventGoDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _timeProvider = timeProvider;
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
        // Admin đã có quyền tạo sự kiện nên không cần gửi yêu cầu.
        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains(SystemRoles.Organizer) || roles.Contains(SystemRoles.PlatformAdmin))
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
            ToResponse(application, user));
    }

    public async Task<List<OrganizerApplicationResponse>> GetMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await Query()
            .Where(x => x.Application.UserId == userId)
            .ToListAsync(cancellationToken);

        return rows
            .OrderByDescending(x => x.Application.CreatedAt)
            .Select(x => ToResponse(x.Application, x.User))
            .ToList();
    }

    private async Task<OrganizerApplicationResponse?> FindPendingAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await Query()
            .Where(x => x.Application.UserId == userId
                && x.Application.Status == OrganizerApplicationStatus.Pending)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : ToResponse(row.Application, row.User);
    }

    private IQueryable<ApplicationRow> Query() =>
        from application in _dbContext.OrganizerApplications.AsNoTracking()
        join user in _dbContext.Users.AsNoTracking()
            on application.UserId equals user.Id
        select new ApplicationRow { Application = application, User = user };

    private static OrganizerApplicationResponse ToResponse(
        OrganizerApplication application,
        ApplicationUser user) =>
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
            application.ReviewedAt);

    private sealed class ApplicationRow
    {
        public required OrganizerApplication Application { get; init; }

        public required ApplicationUser User { get; init; }
    }
}
