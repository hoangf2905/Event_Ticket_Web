namespace EventGO.Application.Events;

public sealed record EventSnapshot(
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string VenueName,
    string Address,
    string City);

public sealed record EventCancelledNotification(
    Guid EventId,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string VenueName,
    string Address,
    string City,
    string Reason);

public sealed record EventUpdatedNotification(
    Guid EventId,
    EventSnapshot Previous,
    EventSnapshot Current,
    IReadOnlyList<string> ChangedFields);

public interface IEventChangeNotifier
{
    Task NotifyEventCancelledAsync(
        EventCancelledNotification notification,
        CancellationToken cancellationToken = default);

    Task NotifyEventUpdatedAsync(
        EventUpdatedNotification notification,
        CancellationToken cancellationToken = default);
}
