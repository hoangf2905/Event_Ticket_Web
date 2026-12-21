using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Persistence;

public static class DbUpdateExceptionExtensions
{
    /// <summary>
    /// Vi phạm unique index/constraint của SQL Server (2601, 2627).
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    /// <summary>
    /// SQL Server chọn transaction này làm deadlock victim (1205) khi hai thao tác
    /// tranh nhau. Coi như xung đột cập nhật, client tải lại rồi thử lại (UC22 ngoại lệ 4).
    /// </summary>
    public static bool IsDeadlock(this Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 })
            {
                return true;
            }
        }

        return false;
    }
}
