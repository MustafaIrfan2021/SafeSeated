using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Controllers;

[ApiController]
[Route("api/public/trip-sharing")]
[AllowAnonymous]
public sealed class PublicTripTrackingController : ControllerBase
{
    private readonly ILiveTripSharingService _sharing;

    public PublicTripTrackingController(ILiveTripSharingService sharing)
    {
        _sharing = sharing;
    }

    /// <summary>Returns only the latest coordinates for a valid, unexpired share token.</summary>
    [HttpGet("location")]
    [EnableRateLimiting("publicTripSharing")]
    [ProducesResponseType(typeof(PublicTripLocationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PublicTripLocationResponse>> GetLocation(
        [FromHeader(Name = "X-Trip-Share-Token")] string? token,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store, no-cache, max-age=0";
        Response.Headers.Pragma = "no-cache";
        Response.Headers.Expires = "0";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        var location = await _sharing.GetPublicLocationAsync(token, cancellationToken);
        return location == null ? NotFound() : Ok(location);
    }
}
