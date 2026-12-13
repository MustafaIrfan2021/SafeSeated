using System.ComponentModel.DataAnnotations;

namespace SafeSeatedBackend.Models;

public sealed class UserNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RecipientUserId { get; set; }

    [Required]
    [StringLength(80)]
    public string EventType { get; set; } = string.Empty;

    [Required]
    [StringLength(120)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string Message { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string DeduplicationKey { get; set; } = string.Empty;

    public Guid? RelatedBookingId { get; set; }

    public Guid? RelatedRideId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ReadAt { get; set; }

    public User Recipient { get; set; } = null!;
}
