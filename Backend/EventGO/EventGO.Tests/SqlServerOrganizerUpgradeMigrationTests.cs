using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Migration UpgradeExistingOrganizers (BR13): Khách hàng đang là Owner/Manager
/// còn hoạt động của một tổ chức được nâng lên Ban tổ chức, mỗi người một dòng
/// nhật ký quản trị do "Hệ thống" thực hiện. Câu lệnh là T-SQL nên chạy trên SQL Server.
/// </summary>
public sealed class SqlServerOrganizerUpgradeMigrationTests
{
    private const string PreviousMigration = "20261221053614_AddOrganizerApplications";
    private const string UpgradeReason =
        "Nâng vai tự động: đã quản lý tổ chức trước khi có quy trình duyệt Ban tổ chức (BR13).";

    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Upgrade_promotes_customer_owners_and_managers_with_system_audit_and_down_removes_audit()
    {
        var builder = new SqlConnectionStringBuilder(Server())
        {
            InitialCatalog = $"EventGO_UpgradeTests_{Guid.NewGuid():N}",
            TrustServerCertificate = true
        };
        var options = new DbContextOptionsBuilder<EventGoDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using var context = new EventGoDbContext(options);
        try
        {
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);

            var roleIds = await context.Roles.ToDictionaryAsync(x => x.NormalizedName!, x => x.Id);
            var organization = new Organization { Name = "CLB Âm nhạc", ContactEmail = "clb@example.com" };
            context.Organizations.Add(organization);

            ApplicationUser AddUser(string name, string role, OrganizationMemberRole? memberRole, bool memberActive = true)
            {
                var email = $"{name}-{Guid.NewGuid():N}@example.com";
                var user = new ApplicationUser
                {
                    UserName = email,
                    NormalizedUserName = email.ToUpperInvariant(),
                    Email = email,
                    NormalizedEmail = email.ToUpperInvariant(),
                    FullName = name,
                    SecurityStamp = Guid.NewGuid().ToString(),
                    IsActive = true
                };
                context.Users.Add(user);
                context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = roleIds[role.ToUpperInvariant()] });
                if (memberRole is { } value)
                {
                    context.OrganizationMembers.Add(new OrganizationMember
                    {
                        OrganizationId = organization.Id,
                        UserId = user.Id,
                        Role = value,
                        IsActive = memberActive
                    });
                }

                return user;
            }

            var owner = AddUser("owner", "Customer", OrganizationMemberRole.Owner);
            var manager = AddUser("manager", "Customer", OrganizationMemberRole.Manager);
            var staff = AddUser("staff", "Customer", OrganizationMemberRole.Staff);
            var lockedManager = AddUser("locked-manager", "Customer", OrganizationMemberRole.Manager, memberActive: false);
            var plain = AddUser("plain", "Customer", null);
            var admin = AddUser("admin", "PlatformAdmin", OrganizationMemberRole.Manager);
            var organizer = AddUser("organizer", "Organizer", OrganizationMemberRole.Manager);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            await context.Database.MigrateAsync();

            async Task<string[]> RolesOf(ApplicationUser user) =>
                await (from userRole in context.UserRoles
                       join role in context.Roles on userRole.RoleId equals role.Id
                       where userRole.UserId == user.Id
                       select role.Name!).ToArrayAsync();

            Assert.Equal(["Organizer"], await RolesOf(owner));
            Assert.Equal(["Organizer"], await RolesOf(manager));
            Assert.Equal(["Customer"], await RolesOf(staff));
            Assert.Equal(["Customer"], await RolesOf(lockedManager));
            Assert.Equal(["Customer"], await RolesOf(plain));
            Assert.Equal(["PlatformAdmin"], await RolesOf(admin));
            Assert.Equal(["Organizer"], await RolesOf(organizer));

            var logs = await context.AdminAuditLogs.AsNoTracking().OrderBy(x => x.TargetId).ToListAsync();
            Assert.Equal(2, logs.Count);
            Assert.Equal(
                new[] { owner.Id.ToString(), manager.Id.ToString() }.Order(),
                logs.Select(x => x.TargetId));
            Assert.All(logs, log =>
            {
                Assert.Null(log.ActorUserId);
                Assert.Equal("user.assign-role", log.Action);
                Assert.Equal("User", log.TargetType);
                Assert.Equal("{\"roles\":[\"Customer\"]}", log.BeforeJson);
                Assert.Equal("{\"roles\":[\"Organizer\"]}", log.AfterJson);
                Assert.Equal(UpgradeReason, log.Reason);
                // BR15, NFR18: lưu thời gian theo UTC, không theo múi giờ máy chủ SQL.
                Assert.Equal(TimeSpan.Zero, log.CreatedAt.Offset);
            });

            // Down: không hạ vai, chỉ bỏ các dòng nhật ký hệ thống và trả cột về NOT NULL.
            await migrator.MigrateAsync(PreviousMigration);
            Assert.Equal(0, await context.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [AdminAuditLogs]")
                .SingleAsync());
            Assert.Equal(["Organizer"], await RolesOf(owner));
            var nullable = await context.Database
                .SqlQueryRaw<bool>(
                    "SELECT [is_nullable] AS [Value] FROM sys.columns " +
                    "WHERE [object_id] = OBJECT_ID(N'AdminAuditLogs') AND [name] = N'ActorUserId'")
                .SingleAsync();
            Assert.False(nullable);

            await context.Database.MigrateAsync();
            Assert.False(context.Database.HasPendingModelChanges());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }
}
