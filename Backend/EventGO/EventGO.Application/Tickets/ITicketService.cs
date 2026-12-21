using EventGO.Application.Tickets.Dtos;

namespace EventGO.Application.Tickets;

public interface ITicketService
{
    // Vé được phát hành trong PaymentCompletionService, cùng transaction
    // chuyển reservation sang Converted, nên không có API phát hành riêng.

    /// <summary>
    /// Lấy danh sách vé thuộc về user hiện tại.
    /// Query theo ownership: Ticket → OrderItem → Order → User.
    /// </summary>
    Task<List<TicketResponse>> GetMyTicketsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra cứu vé theo QR hoặc mã vé nhập tay, không ghi nhận gì (UC21 bước 3).
    /// Chỉ Nhân viên check-in có phân công còn hiệu lực cho sự kiện, trong khung giờ check-in.
    /// </summary>
    Task<TicketCheckInResult> ValidateTicketAsync(
        Guid staffUserId,
        Guid eventId,
        ValidateTicketRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Check-in vé (UC21 bước 4). Cùng điều kiện như ValidateTicketAsync; mỗi vé chỉ
    /// check-in được một lần. Lượt quét bị từ chối vì vé giả, sai sự kiện, dùng lại
    /// hoặc vé không dùng được được ghi vào CheckInAnomalies (FR46).
    /// </summary>
    Task<TicketCheckInResult> CheckInAsync(
        Guid staffUserId,
        Guid eventId,
        CheckInTicketRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// FR47: số vé đã check-in so với đã bán. Cho nhân viên được phân công,
    /// Owner/Manager của tổ chức và Admin; null khi người gọi không có quyền.
    /// </summary>
    Task<CheckInStatsResponse?> GetCheckInStatsAsync(
        Guid userId,
        bool isPlatformAdmin,
        Guid eventId,
        CancellationToken cancellationToken = default);
}
