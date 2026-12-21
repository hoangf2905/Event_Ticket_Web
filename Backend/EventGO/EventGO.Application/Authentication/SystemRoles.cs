namespace EventGO.Application.Authentication;

public static class SystemRoles
{
    public const string Customer = "Customer";

    // Ban tổ chức sự kiện: được tạo tổ chức. Do PlatformAdmin cấp.
    public const string Organizer = "Organizer";

    // Nhân viên soát vé: tài khoản do Admin cấp (BR13), BTC phân công cho từng sự kiện.
    public const string CheckInStaff = "CheckInStaff";

    public const string PlatformAdmin = "PlatformAdmin";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Customer,
            Organizer,
            CheckInStaff,
            PlatformAdmin
        };
}

public static class AuthorizationPolicies
{
    public const string PlatformAdmin = "PlatformAdmin";

    public const string Organizer = "Organizer";

    public const string CheckInStaff = "CheckInStaff";

    // UC20, FR42: Ban tổ chức phân công nhân viên; Admin cũng thực hiện được.
    public const string EventStaffManager = "EventStaffManager";
}
