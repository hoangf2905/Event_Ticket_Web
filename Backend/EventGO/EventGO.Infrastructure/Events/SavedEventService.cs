using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Events;

public sealed class SavedEventService : ISavedEventService
{
    private readonly EventGoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public SavedEventService(
        EventGoDbContext dbContext,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<SaveEventResult> SaveAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var eventExists = await (
            from evt in _dbContext.Events.AsNoTracking()
            join organization in _dbContext.Organizations.AsNoTracking()
                on evt.OrganizationId equals organization.Id
            where evt.Id == eventId
                && evt.Status == EventStatus.Published
                && organization.IsActive
            select evt.Id
        ).AnyAsync(cancellationToken);

        if (!eventExists)
        {
            return new(null, EventError.NotFound);
        }

        var existing = await _dbContext.SavedEvents
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserId == currentUserId && x.EventId == eventId,
                cancellationToken);

        if (existing is not null)
        {
            return new(
                new SavedEventStatusResponse
                {
                    EventId = existing.EventId,
                    Saved = true,
                    SavedAt = existing.SavedAt
                },
                EventError.None,
                Created: false);
        }

        var savedEvent = new SavedEvent
        {
            UserId = currentUserId,
            EventId = eventId,
            SavedAt = _timeProvider.GetUtcNow()
        };

        _dbContext.SavedEvents.Add(savedEvent);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            _dbContext.Entry(savedEvent).State = EntityState.Detached;

            var concurrent = await _dbContext.SavedEvents
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.UserId == currentUserId && x.EventId == eventId,
                    cancellationToken);

            if (concurrent is null)
            {
                throw;
            }

            return new(
                new SavedEventStatusResponse
                {
                    EventId = concurrent.EventId,
                    Saved = true,
                    SavedAt = concurrent.SavedAt
                },
                EventError.None,
                Created: false);
        }

        return new(
            new SavedEventStatusResponse
            {
                EventId = savedEvent.EventId,
                Saved = true,
                SavedAt = savedEvent.SavedAt
            },
            EventError.None,
            Created: true);
    }

    public async Task UnsaveAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var existing = await _dbContext.SavedEvents
            .SingleOrDefaultAsync(
                x => x.UserId == currentUserId && x.EventId == eventId,
                cancellationToken);

        if (existing is null)
        {
            return;
        }

        _dbContext.SavedEvents.Remove(existing);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<SavedEventResponse>> GetSavedByUserAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var savedRows = await (
            from saved in _dbContext.SavedEvents.AsNoTracking()
            join evt in _dbContext.Events.AsNoTracking()
                on saved.EventId equals evt.Id
            join organization in _dbContext.Organizations.AsNoTracking()
                on evt.OrganizationId equals organization.Id
            where saved.UserId == currentUserId
                && evt.Status == EventStatus.Published
                && organization.IsActive
            orderby saved.SavedAt descending
            select new { saved.EventId, saved.SavedAt }
        ).ToListAsync(cancellationToken);

        if (savedRows.Count == 0)
        {
            return new();
        }

        var eventIds = savedRows.Select(x => x.EventId).ToList();
        var loaded = await EventReadModel.LoadAsync(
            _dbContext,
            _dbContext.Events.Where(x => eventIds.Contains(x.Id)),
            cancellationToken);

        var byId = loaded.ToDictionary(x => x.Id, EventReadModel.ToPublic);

        return savedRows
            .Where(row => byId.ContainsKey(row.EventId))
            .Select(row =>
            {
                var pub = byId[row.EventId];
                return new SavedEventResponse
                {
                    Id = pub.Id,
                    Title = pub.Title,
                    Slug = pub.Slug,
                    Description = pub.Description,
                    CategoryId = pub.CategoryId,
                    CategoryName = pub.CategoryName,
                    OrganizationId = pub.OrganizationId,
                    OrganizationName = pub.OrganizationName,
                    VenueName = pub.VenueName,
                    Address = pub.Address,
                    City = pub.City,
                    CoverImageFileId = pub.CoverImageFileId,
                    CoverImageUrl = pub.CoverImageUrl,
                    StartsAt = pub.StartsAt,
                    EndsAt = pub.EndsAt,
                    Status = pub.Status,
                    CreatedAt = pub.CreatedAt,
                    PublishedAt = pub.PublishedAt,
                    DetailImages = pub.DetailImages,
                    TicketTypes = pub.TicketTypes,
                    SavedAt = row.SavedAt
                };
            })
            .ToList();
    }
}
