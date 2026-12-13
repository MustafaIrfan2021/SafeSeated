using System.ComponentModel.DataAnnotations;

namespace SafeSeatedBackend.Services;

/// <summary>Confirms consent before creating a live trip sharing link.</summary>
public sealed record CreateLiveTripShareRequest
{
    public bool ConsentConfirmed { get; init; }
}

/// <summary>Supplies the passenger's latest live location.</summary>
public sealed record UpdateLiveTripLocationRequest
{
    [Range(-90, 90)]
    public required double Latitude { get; init; }

    [Range(-180, 180)]
    public required double Longitude { get; init; }
}

/// <summary>Returns a newly generated bearer token and its expiry.</summary>
public sealed record LiveTripShareStartResponse(
    string ShareToken,
    DateTimeOffset ExpiresAt);

/// <summary>Contains only the latest location available to a public link holder.</summary>
public sealed record PublicTripLocationResponse(
    double Latitude,
    double Longitude,
    DateTimeOffset UpdatedAt);

public enum LiveTripShareStartStatus
{
    Created,
    BookingNotFound,
    BookingNotActive,
    AlreadyActive
}

public sealed record LiveTripShareStartResult(
    LiveTripShareStartStatus Status,
    LiveTripShareStartResponse? Response);

public enum LiveTripShareUpdateStatus
{
    Updated,
    BookingNotFound,
    BookingNotActive,
    ShareNotActive,
    InvalidLocation
}
