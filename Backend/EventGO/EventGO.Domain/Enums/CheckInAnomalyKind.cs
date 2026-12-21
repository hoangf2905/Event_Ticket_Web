namespace EventGO.Domain.Enums;

/// <summary>Loại lượt quét bất thường tại cổng (FR46, BR09); UC25 đọc từ đây.</summary>
public enum CheckInAnomalyKind
{
    // Vé giả hoặc token/mã vé sai.
    UnknownTicket = 1,
    // Vé có thật nhưng thuộc sự kiện khác.
    WrongEvent = 2,
    // Vé đã check-in rồi bị quét lại.
    TicketReused = 3,
    // Vé đã hủy, đơn hoàn tiền/hủy hoặc sự kiện đã hủy; lý do ở Detail.
    TicketNotUsable = 4,
    // Quét ngoài khung giờ check-in (sơ đồ 4A: từ chối và ghi log).
    OutsideWindow = 5
}
