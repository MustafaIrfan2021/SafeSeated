using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Services;

public interface ILiveTripSharingService
{
    Task<LiveTripShareStartResult> StartAsync(
        Guid passengerId,
        Guid bookingId,
        CancellationToken cancellationToken);

    Task<LiveTripShareUpdateStatus> UpdateLocationAsync(
        Guid passengerId,
        Guid bookingId,
        double latitude,
        double longitude,
        CancellationToken cancellationToken);

    Task<bool> RevokeAsync(
        Guid passengerId,
        Guid bookingId,
        CancellationToken cancellationToken);

    Task<PublicTripLocationResponse?> GetPublicLocationAsync(
        string? token,
        CancellationToken cancellationToken);

    Task RevokeForBookingAsync(Guid bookingId, CancellationToken cancellationToken);

    Task RevokeForBookingsAsync(
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken cancellationToken);

    Task<int> CleanupExpiredSharesAsync(CancellationToken cancellationToken);
}
