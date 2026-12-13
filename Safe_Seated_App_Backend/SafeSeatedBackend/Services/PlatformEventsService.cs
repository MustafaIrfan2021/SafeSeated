using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Services;

public sealed class PlatformEventsService : IPlatformEventsService
{
    private const int MaximumPageSize = 100;
    private readonly SafeSeatedDbContext _db;

    public PlatformEventsService(SafeSeatedDbContext db)
    {
        _db = db;
    }

    public void AddNotification(UserNotification notification) =>
        _db.UserNotifications.Add(notification);

    public void AddActivityEvent(ActivityEvent activityEvent) =>
        _db.ActivityEvents.Add(activityEvent);

    public async Task<UserNotificationPageResponse> GetNotificationsAsync(
        Guid recipientUserId,
        int page,
        int pageSize,
        bool unreadOnly,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaximumPageSize);

        var query = _db.UserNotifications
            .AsNoTracking()
            .Where(item => item.RecipientUserId == recipientUserId);
        var unreadCount = await query.CountAsync(
            item => item.ReadAt == null,
            cancellationToken);
        if (unreadOnly)
            query = query.Where(item => item.ReadAt == null);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip(GetSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new UserNotificationPageResponse(
            items.Select(ToResponse).ToList(),
            page,
            pageSize,
            totalCount,
            GetTotalPages(totalCount, pageSize),
            unreadCount);
    }

    public async Task<UserNotificationResponse?> MarkNotificationReadAsync(
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        var notification = await _db.UserNotifications.FirstOrDefaultAsync(
            item => item.Id == notificationId && item.RecipientUserId == recipientUserId,
            cancellationToken);
        if (notification == null)
            return null;

        if (notification.ReadAt == null)
        {
            notification.ReadAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return ToResponse(notification);
    }

    public Task<int> MarkAllNotificationsReadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken)
    {
        var readAt = DateTime.UtcNow;
        return _db.UserNotifications
            .Where(item => item.RecipientUserId == recipientUserId && item.ReadAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.ReadAt, readAt),
                cancellationToken);
    }

    public async Task<ActivityEventPageResponse> GetActivityEventsAsync(
        int page,
        int pageSize,
        string? search,
        string? eventType,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaximumPageSize);

        var query = _db.ActivityEvents.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(item =>
                item.EventType.Contains(term)
                || item.ActorName.Contains(term)
                || item.ActorRole.Contains(term)
                || item.Description.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            var type = eventType.Trim();
            query = query.Where(item => item.EventType == type);
        }

        if (from.HasValue)
        {
            var fromUtc = from.Value.UtcDateTime;
            query = query.Where(item => item.OccurredAt >= fromUtc);
        }
        if (to.HasValue)
        {
            var toUtc = to.Value.UtcDateTime;
            query = query.Where(item => item.OccurredAt <= toUtc);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Skip(GetSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new ActivityEventPageResponse(
            items.Select(ToResponse).ToList(),
            page,
            pageSize,
            totalCount,
            GetTotalPages(totalCount, pageSize));
    }

    private static UserNotificationResponse ToResponse(UserNotification item) =>
        new(
            item.Id,
            item.EventType,
            item.Title,
            item.Message,
            item.RelatedBookingId,
            item.RelatedRideId,
            ToDateTimeOffset(item.CreatedAt),
            item.ReadAt.HasValue ? ToDateTimeOffset(item.ReadAt.Value) : null);

    private static ActivityEventResponse ToResponse(ActivityEvent item) =>
        new(
            item.Id,
            item.EventType,
            item.ActorUserId,
            item.ActorName,
            item.ActorRole,
            item.Description,
            item.RelatedUserId,
            item.RelatedBookingId,
            item.RelatedRideId,
            ToDateTimeOffset(item.OccurredAt));

    private static int GetTotalPages(int totalCount, int pageSize) =>
        (int)(((long)totalCount + pageSize - 1) / pageSize);

    private static int GetSkip(int page, int pageSize) =>
        (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);

    private static DateTimeOffset ToDateTimeOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
