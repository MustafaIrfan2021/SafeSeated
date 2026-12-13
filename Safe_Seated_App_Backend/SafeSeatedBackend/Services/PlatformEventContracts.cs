namespace SafeSeatedBackend.Services;

/// <summary>A page of notifications belonging to the authenticated user.</summary>
public sealed record UserNotificationPageResponse(
    IReadOnlyList<UserNotificationResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int UnreadCount);

/// <summary>A notification returned to its recipient.</summary>
public sealed record UserNotificationResponse(
    Guid Id,
    string EventType,
    string Title,
    string Message,
    Guid? RelatedBookingId,
    Guid? RelatedRideId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

/// <summary>The number of the authenticated user's unread notifications marked as read.</summary>
public sealed record MarkAllNotificationsReadResponse(int UpdatedCount);

/// <summary>A page of activity events available to Admin users.</summary>
public sealed record ActivityEventPageResponse(
    IReadOnlyList<ActivityEventResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

/// <summary>An append-only platform event returned to Admin users.</summary>
public sealed record ActivityEventResponse(
    Guid Id,
    string EventType,
    Guid ActorUserId,
    string ActorName,
    string ActorRole,
    string Description,
    Guid? RelatedUserId,
    Guid? RelatedBookingId,
    Guid? RelatedRideId,
    DateTimeOffset OccurredAt);
