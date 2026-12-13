using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Controllers;

/// <summary>Reads and updates notifications owned by the authenticated user.</summary>
[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController : ControllerBase
{
    private readonly IPlatformEventsService _platformEvents;

    public NotificationsController(IPlatformEventsService platformEvents)
    {
        _platformEvents = platformEvents;
    }

    /// <summary>Returns a page of the authenticated user's notifications.</summary>
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserNotificationPageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserNotificationPageResponse>> GetMine(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var response = await _platformEvents.GetNotificationsAsync(
            userId,
            page,
            pageSize,
            unreadOnly,
            cancellationToken);
        return Ok(response);
    }

    /// <summary>Marks one of the authenticated user's notifications as read.</summary>
    [HttpPatch("{id:guid}/read")]
    [ProducesResponseType(typeof(UserNotificationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserNotificationResponse>> MarkRead(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var response = await _platformEvents.MarkNotificationReadAsync(
            userId,
            id,
            cancellationToken);
        return response == null ? NotFound() : Ok(response);
    }

    /// <summary>Marks all of the authenticated user's unread notifications as read.</summary>
    [HttpPatch("read-all")]
    [ProducesResponseType(typeof(MarkAllNotificationsReadResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<MarkAllNotificationsReadResponse>> MarkAllRead(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var updatedCount = await _platformEvents.MarkAllNotificationsReadAsync(
            userId,
            cancellationToken);
        return Ok(new MarkAllNotificationsReadResponse(updatedCount));
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
