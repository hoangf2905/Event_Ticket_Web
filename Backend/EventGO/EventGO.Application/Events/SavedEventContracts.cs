namespace EventGO.Application.Events;

public class SavedEventResponse : EventResponse
{
    public DateTimeOffset SavedAt { get; set; }
}

public class SavedEventStatusResponse
{
    public Guid EventId { get; set; }

    public bool Saved { get; set; }

    public DateTimeOffset SavedAt { get; set; }
}

public sealed record SaveEventResult(
    SavedEventStatusResponse? Data,
    EventError Error,
    bool Created = false);

public interface ISavedEventService
{
    Task<SaveEventResult> SaveAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    Task UnsaveAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    Task<List<SavedEventResponse>> GetSavedByUserAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);
}
