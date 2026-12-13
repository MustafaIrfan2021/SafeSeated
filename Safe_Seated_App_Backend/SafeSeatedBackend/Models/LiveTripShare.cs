using System.ComponentModel.DataAnnotations;

namespace SafeSeatedBackend.Models;

public sealed class LiveTripShare
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid BookingId { get; set; }

    [Required]
    [StringLength(64)]
    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public double? LatestLatitude { get; set; }

    public double? LatestLongitude { get; set; }

    public DateTime? LocationUpdatedAt { get; set; }

    public Booking Booking { get; set; } = null!;
}
