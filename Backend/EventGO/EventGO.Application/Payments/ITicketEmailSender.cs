namespace EventGO.Application.Payments;

public sealed record OrderTicketEmailItem(
    string TicketCode,
    string TicketTypeName,
    string QrToken);

public sealed record OrderTicketEmailNotification(
    string OrderCode,
    string RecipientEmail,
    string CustomerName,
    string EventTitle,
    DateTimeOffset EventStartsAt,
    string VenueName,
    string City,
    decimal TotalAmount,
    string Currency,
    IReadOnlyList<OrderTicketEmailItem> Tickets);

public interface ITicketEmailSender
{
    Task SendOrderConfirmationAsync(
        OrderTicketEmailNotification notification,
        CancellationToken cancellationToken = default);
}
