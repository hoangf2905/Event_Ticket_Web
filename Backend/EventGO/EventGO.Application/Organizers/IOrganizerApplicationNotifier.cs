namespace EventGO.Application.Organizers;

/// <summary>
/// Báo kết quả duyệt yêu cầu Ban tổ chức cho người nộp (FR50, UC22 luồng 4C:
/// "gán vai trò BTC và thông báo"). Chỉ gọi sau khi đã commit; gửi lỗi thì
/// ghi log, không làm hỏng thao tác duyệt (NFR12).
/// </summary>
public interface IOrganizerApplicationNotifier
{
    Task NotifyResultAsync(
        OrganizerApplicationResponse application,
        CancellationToken cancellationToken = default);
}
