using System.ComponentModel.DataAnnotations;

namespace SafeSeatedBackend.Models;

public sealed class ActivityEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [StringLength(200)]
    public string EventKey { get; set; } = string.Empty;

    [Required]
    [StringLength(80)]
    public string EventType { get; set; } = string.Empty;

    [Required]
    public Guid ActorUserId { get; set; }

    [Required]
    [StringLength(100)]
    public string ActorName { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string ActorRole { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    public Guid? RelatedUserId { get; set; }

    public Guid? RelatedBookingId { get; set; }

    public Guid? RelatedRideId { get; set; }

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}
