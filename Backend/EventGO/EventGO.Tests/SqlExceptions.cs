using System.Reflection;
using Microsoft.Data.SqlClient;

namespace EventGO.Tests;

/// <summary>
/// SqlException không có constructor công khai. Tạo bằng reflection để giả lập
/// lỗi SQL Server cụ thể (ví dụ deadlock 1205) trong test chạy trên SQLite.
/// </summary>
internal static class SqlExceptions
{
    public static SqlException Create(int number, string message)
    {
        var errorConstructor = typeof(SqlError)
            .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .OrderByDescending(constructor => constructor.GetParameters().Length)
            .First(constructor => constructor.GetParameters().FirstOrDefault()?.ParameterType == typeof(int));
        var arguments = errorConstructor.GetParameters()
            .Select<ParameterInfo, object?>((parameter, index) => index switch
            {
                0 => number,
                _ when parameter.ParameterType == typeof(string) => message,
                _ when parameter.ParameterType == typeof(byte) => (byte)0,
                _ when parameter.ParameterType == typeof(int) => 0,
                _ when parameter.ParameterType == typeof(uint) => 0u,
                _ => null
            })
            .ToArray();
        var error = (SqlError)errorConstructor.Invoke(arguments);

        var errors = (SqlErrorCollection)Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true)!;
        typeof(SqlErrorCollection)
            .GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(errors, [error]);

        var create = typeof(SqlException)
            .GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Where(method => method.Name == "CreateException")
            .OrderBy(method => method.GetParameters().Length)
            .First(method => method.GetParameters()[0].ParameterType == typeof(SqlErrorCollection));
        var createArguments = create.GetParameters()
            .Select<ParameterInfo, object?>((parameter, index) => index == 0
                ? errors
                : parameter.ParameterType == typeof(string) ? "16.0" : null)
            .ToArray();

        return (SqlException)create.Invoke(null, createArguments)!;
    }

    public static SqlException Deadlock() =>
        Create(1205, "Transaction was deadlocked on lock resources with another process.");
}
