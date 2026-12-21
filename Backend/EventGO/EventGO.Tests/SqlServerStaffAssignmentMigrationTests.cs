using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Migration StaffAssignmentByUser (UC20): phân công cũ theo thành viên tổ chức được chuyển
/// sang tài khoản của thành viên đó, không mất dòng nào; Down trả về đúng thành viên và từ chối
/// khi có phân công không thể quay về mô hình cũ. Câu lệnh là T-SQL nên chạy trên SQL Server.
/// </summary>
public sealed class SqlServerStaffAssignmentMigrationTests
{
    private const string PreviousMigration = "20261221072800_SeedCheckInStaffRole";

    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Up_maps_member_assignments_to_user_accounts_and_down_maps_them_back()
    {
        var builder = new SqlConnectionStringBuilder(Server())
        {
            InitialCatalog = $"EventGO_StaffMigrationTests_{Guid.NewGuid():N}",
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

            var owner = await MigrationTestSeed.InsertUserAsync(context, "owner", roleIds["ORGANIZER"]);
            var staff = await MigrationTestSeed.InsertUserAsync(context, "staff", roleIds["CUSTOMER"]);
            var outsider = await MigrationTestSeed.InsertUserAsync(context, "outsider", roleIds["CHECKINSTAFF"]);
            var organization = new Organization { Name = "CLB Âm nhạc", ContactEmail = "clb@example.com" };
            context.Organizations.Add(organization);
            var ownerMember = new OrganizationMember
            {
                OrganizationId = organization.Id, UserId = owner, Role = OrganizationMemberRole.Owner
            };
            var staffMember = new OrganizationMember
            {
                OrganizationId = organization.Id, UserId = staff, Role = OrganizationMemberRole.Staff
            };
            context.OrganizationMembers.AddRange(ownerMember, staffMember);
            var category = new EventCategory { Name = "Âm nhạc", Slug = $"am-nhac-{Guid.NewGuid():N}" };
            context.EventCategories.Add(category);
            var evt = new Event
            {
                OrganizationId = organization.Id,
                CategoryId = category.Id,
                CreatedByUserId = owner,
                Title = "Đêm nhạc",
                Slug = $"dem-nhac-{Guid.NewGuid():N}",
                VenueName = "Nhà hát Lớn",
                Address = "1 Tràng Tiền",
                City = "Hà Nội",
                StartsAt = DateTimeOffset.UtcNow.AddDays(1),
                EndsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(3),
                Status = EventStatus.Published,
                PublishedAt = DateTimeOffset.UtcNow
            };
            context.Events.Add(evt);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            // Phân công theo mô hình cũ: trỏ tới Id thành viên tổ chức.
            var assignmentId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [EventStaffAssignments] ([Id], [EventId], [OrganizationMemberId], [AssignedByUserId], [IsActive], [AssignedAt])
                VALUES ({assignmentId}, {evt.Id}, {staffMember.Id}, {owner}, CAST(1 AS bit), SYSUTCDATETIME());
                """);

            await context.Database.MigrateAsync();

            Assert.Equal(staff, await ColumnOf(context, assignmentId, "StaffUserId"));
            Assert.False(context.Database.HasPendingModelChanges());
            Assert.Equal(1, await CountAssignments(context));

            // Down: trả về đúng thành viên tổ chức.
            await migrator.MigrateAsync(PreviousMigration);
            Assert.Equal(staffMember.Id, await ColumnOf(context, assignmentId, "OrganizationMemberId"));

            await context.Database.MigrateAsync();
            Assert.Equal(staff, await ColumnOf(context, assignmentId, "StaffUserId"));

            // Nhân viên check-in không thuộc tổ chức: mô hình cũ không có chỗ, Down phải dừng
            // thay vì xóa hay gán sai dữ liệu soát vé.
            var outsiderAssignmentId = Guid.NewGuid();
            context.EventStaffAssignments.Add(new EventStaffAssignment
            {
                Id = outsiderAssignmentId,
                EventId = evt.Id,
                StaffUserId = outsider,
                AssignedByUserId = owner,
                Note = "Cổng A"
            });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var error = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(PreviousMigration));
            Assert.Equal(50001, error.Number);
            Assert.Equal(2, await CountAssignments(context));
            Assert.Equal(outsider, await ColumnOf(context, outsiderAssignmentId, "StaffUserId"));
            Assert.Equal(staff, await ColumnOf(context, assignmentId, "StaffUserId"));
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    private static Task<Guid> ColumnOf(EventGoDbContext context, Guid assignmentId, string column) =>
        context.Database
            .SqlQueryRaw<Guid>(
                $"SELECT [{column}] AS [Value] FROM [EventStaffAssignments] WHERE [Id] = @id",
                new SqlParameter("@id", assignmentId))
            .SingleAsync();

    private static Task<int> CountAssignments(EventGoDbContext context) =>
        context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [EventStaffAssignments]")
            .SingleAsync();
}
