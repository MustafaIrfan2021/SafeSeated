using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Services;

public interface IPlatformEventsService
{
    void AddNotification(UserNotification notification);

    void AddActivityEvent(ActivityEvent activityEvent);

    Task<UserNotificationPageResponse> GetNotificationsAsync(
        Guid recipientUserId,
        int page,
        int pageSize,
        bool unreadOnly,
        CancellationToken cancellationToken);

    Task<UserNotificationResponse?> MarkNotificationReadAsync(
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken);

    Task<int> MarkAllNotificationsReadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken);

    Task<ActivityEventPageResponse> GetActivityEventsAsync(
        int page,
        int pageSize,
        string? search,
        string? eventType,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken);
}
