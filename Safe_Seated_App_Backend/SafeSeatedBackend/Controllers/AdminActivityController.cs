using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Controllers;

/// <summary>Provides read-only access to the append-only platform activity log.</summary>
[ApiController]
[Route("api/admin/activity-events")]
[Authorize(Roles = "Admin")]
public sealed class AdminActivityController : ControllerBase
{
    private readonly IPlatformEventsService _platformEvents;

    public AdminActivityController(IPlatformEventsService platformEvents)
    {
        _platformEvents = platformEvents;
    }

    /// <summary>Returns paginated platform activity with optional search and date filters.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ActivityEventPageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ActivityEventPageResponse>> GetActivityEvents(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery, StringLength(100)] string? search = null,
        [FromQuery, StringLength(80)] string? eventType = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    [nameof(from)] = ["The from date must be earlier than or equal to the to date."]
                })
            {
                Status = StatusCodes.Status400BadRequest
            });
        }

        var response = await _platformEvents.GetActivityEventsAsync(
            page,
            pageSize,
            search,
            eventType,
            from,
            to,
            cancellationToken);
        return Ok(response);
    }
}
