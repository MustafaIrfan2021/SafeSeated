using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Controllers;

[ApiController]
[Route("api/bookings")]
[Authorize(Roles = "Passenger")]
public sealed class LiveTripSharingController : ControllerBase
{
    private readonly ILiveTripSharingService _sharing;

    public LiveTripSharingController(ILiveTripSharingService sharing)
    {
        _sharing = sharing;
    }

    /// <summary>Creates or rotates the single live share link for an active booking.</summary>
    [HttpPost("{bookingId:guid}/live-sharing")]
    [ProducesResponseType(typeof(LiveTripShareStartResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LiveTripShareStartResponse>> Start(
        Guid bookingId,
        CreateLiveTripShareRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.ConsentConfirmed)
            return BadRequest(new ProblemDetails { Status = 400, Title = "Explicit location sharing consent is required." });

        var result = await _sharing.StartAsync(GetUserId(), bookingId, cancellationToken);
        return result.Status switch
        {
            LiveTripShareStartStatus.Created => Ok(result.Response),
            LiveTripShareStartStatus.BookingNotFound => NotFound(),
            LiveTripShareStartStatus.BookingNotActive =>
                Conflict(new ProblemDetails { Status = 409, Title = "Live sharing is available only for an active booking." }),
            _ => Conflict(new ProblemDetails { Status = 409, Title = "This booking already has an active sharing link. Revoke it before creating another." })
        };
    }

    /// <summary>Replaces the shared location with the passenger's latest coordinates.</summary>
    [HttpPut("{bookingId:guid}/live-sharing/location")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateLocation(
        Guid bookingId,
        UpdateLiveTripLocationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _sharing.UpdateLocationAsync(
            GetUserId(),
            bookingId,
            request.Latitude,
            request.Longitude,
            cancellationToken);
        return result switch
        {
            LiveTripShareUpdateStatus.Updated => NoContent(),
            LiveTripShareUpdateStatus.BookingNotFound => NotFound(),
            LiveTripShareUpdateStatus.InvalidLocation =>
                BadRequest(new ProblemDetails { Status = 400, Title = "The location coordinates are invalid." }),
            _ => Conflict(new ProblemDetails { Status = 409, Title = "This booking or sharing link is no longer active." })
        };
    }

    /// <summary>Revokes a booking's live link and immediately clears its latest location.</summary>
    [HttpDelete("{bookingId:guid}/live-sharing")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var revoked = await _sharing.RevokeAsync(
            GetUserId(),
            bookingId,
            cancellationToken);
        return revoked ? NoContent() : NotFound();
    }

    private Guid GetUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : Guid.Empty;
}
