namespace EventGO.Domain.Entities;

public class EventImage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid EventId { get; set; }

    public Guid StoredFileId { get; set; }

    public int DisplayOrder { get; set; }

    public string Caption { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
        = DateTimeOffset.UtcNow;
}
