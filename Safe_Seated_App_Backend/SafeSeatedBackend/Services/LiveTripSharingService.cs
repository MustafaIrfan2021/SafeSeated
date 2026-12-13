using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Services;

public sealed class LiveTripSharingService : ILiveTripSharingService
{
    public static readonly TimeSpan ShareLifetime = TimeSpan.FromHours(12);

    private readonly SafeSeatedDbContext _db;

    public LiveTripSharingService(SafeSeatedDbContext db)
    {
        _db = db;
    }

    public async Task<LiveTripShareStartResult> StartAsync(
        Guid passengerId,
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var booking = await _db.Bookings.FirstOrDefaultAsync(
            item => item.Id == bookingId && item.PassengerId == passengerId,
            cancellationToken);
        if (booking == null)
            return new(LiveTripShareStartStatus.BookingNotFound, null);
        if (booking.Status != BookingStatus.Active)
            return new(LiveTripShareStartStatus.BookingNotActive, null);

        var now = DateTime.UtcNow;
        var share = await _db.LiveTripShares.FirstOrDefaultAsync(
            item => item.BookingId == bookingId,
            cancellationToken);
        if (share != null && share.RevokedAt == null && share.ExpiresAt > now)
            return new(LiveTripShareStartStatus.AlreadyActive, null);

        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = EncodeToken(tokenBytes);
        var tokenHash = Convert.ToHexString(SHA256.HashData(tokenBytes));
        var expiresAt = now.Add(ShareLifetime);

        if (share == null)
        {
            share = new LiveTripShare
            {
                BookingId = bookingId,
                TokenHash = tokenHash,
                CreatedAt = now,
                ExpiresAt = expiresAt
            };
            _db.LiveTripShares.Add(share);
        }
        else
        {
            share.TokenHash = tokenHash;
            share.CreatedAt = now;
            share.ExpiresAt = expiresAt;
            share.RevokedAt = null;
            ClearLocation(share);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(
            LiveTripShareStartStatus.Created,
            new LiveTripShareStartResponse(token, ToDateTimeOffset(expiresAt)));
    }

    public async Task<LiveTripShareUpdateStatus> UpdateLocationAsync(
        Guid passengerId,
        Guid bookingId,
        double latitude,
        double longitude,
        CancellationToken cancellationToken)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90
            || !double.IsFinite(longitude) || longitude is < -180 or > 180)
            return LiveTripShareUpdateStatus.InvalidLocation;

        await using var transaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var booking = await _db.Bookings.FirstOrDefaultAsync(
            item => item.Id == bookingId && item.PassengerId == passengerId,
            cancellationToken);
        if (booking == null)
            return LiveTripShareUpdateStatus.BookingNotFound;
        if (booking.Status != BookingStatus.Active)
        {
            await RevokeForBookingAsync(bookingId, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return LiveTripShareUpdateStatus.BookingNotActive;
        }

        var now = DateTime.UtcNow;
        var share = await _db.LiveTripShares.FirstOrDefaultAsync(
            item => item.BookingId == bookingId,
            cancellationToken);
        if (share == null || share.RevokedAt != null || share.ExpiresAt <= now)
        {
            if (share != null && share.RevokedAt == null)
            {
                Revoke(share, now);
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            return LiveTripShareUpdateStatus.ShareNotActive;
        }

        share.LatestLatitude = latitude;
        share.LatestLongitude = longitude;
        share.LocationUpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return LiveTripShareUpdateStatus.Updated;
    }

    public async Task<bool> RevokeAsync(
        Guid passengerId,
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var ownsBooking = await _db.Bookings.AnyAsync(
            item => item.Id == bookingId && item.PassengerId == passengerId,
            cancellationToken);
        if (!ownsBooking)
            return false;

        await RevokeForBookingAsync(bookingId, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<PublicTripLocationResponse?> GetPublicLocationAsync(
        string? token,
        CancellationToken cancellationToken)
    {
        if (!TryDecodeToken(token, out var tokenBytes))
            return null;

        var tokenHash = Convert.ToHexString(SHA256.HashData(tokenBytes));
        var now = DateTime.UtcNow;
        var location = await _db.LiveTripShares
            .AsNoTracking()
            .Where(item =>
                item.TokenHash == tokenHash
                && item.RevokedAt == null
                && item.ExpiresAt > now
                && item.Booking.Status == BookingStatus.Active
                && item.LatestLatitude.HasValue
                && item.LatestLongitude.HasValue
                && item.LocationUpdatedAt.HasValue)
            .Select(item => new
            {
                item.LatestLatitude,
                item.LatestLongitude,
                item.LocationUpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (location?.LatestLatitude is not double latitude
            || location.LatestLongitude is not double longitude
            || location.LocationUpdatedAt is not DateTime updatedAt)
            return null;

        return new PublicTripLocationResponse(
            latitude,
            longitude,
            ToDateTimeOffset(updatedAt));
    }

    public async Task RevokeForBookingAsync(
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var share = await _db.LiveTripShares.FirstOrDefaultAsync(
            item => item.BookingId == bookingId,
            cancellationToken);
        if (share != null)
            Revoke(share, DateTime.UtcNow);
    }

    public async Task RevokeForBookingsAsync(
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken cancellationToken)
    {
        if (bookingIds.Count == 0)
            return;

        var shares = await _db.LiveTripShares
            .Where(item => bookingIds.Contains(item.BookingId))
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var share in shares)
            Revoke(share, now);
    }

    public Task<int> CleanupExpiredSharesAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return _db.LiveTripShares
            .Where(item => item.RevokedAt == null && item.ExpiresAt <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.RevokedAt, now)
                    .SetProperty(item => item.LatestLatitude, (double?)null)
                    .SetProperty(item => item.LatestLongitude, (double?)null)
                    .SetProperty(item => item.LocationUpdatedAt, (DateTime?)null),
                cancellationToken);
    }

    private static void Revoke(LiveTripShare share, DateTime revokedAt)
    {
        share.RevokedAt ??= revokedAt;
        ClearLocation(share);
    }

    private static void ClearLocation(LiveTripShare share)
    {
        share.LatestLatitude = null;
        share.LatestLongitude = null;
        share.LocationUpdatedAt = null;
    }

    private static string EncodeToken(byte[] tokenBytes) =>
        Convert.ToBase64String(tokenBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool TryDecodeToken(string? token, out byte[] tokenBytes)
    {
        tokenBytes = [];
        if (token == null || token.Length != 43)
            return false;

        var encoded = token.Replace('-', '+').Replace('_', '/');
        encoded += new string('=', (4 - encoded.Length % 4) % 4);
        try
        {
            tokenBytes = Convert.FromBase64String(encoded);
            return tokenBytes.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static DateTimeOffset ToDateTimeOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
