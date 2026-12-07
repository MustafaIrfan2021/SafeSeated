using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Controllers;

[ApiController]
[Route("api/complaints")]
[Authorize]
public sealed class ComplaintsController : ControllerBase
{
    private readonly SafeSeatedDbContext _db;

    public ComplaintsController(SafeSeatedDbContext db)
    {
        _db = db;
    }

    [HttpPost]
    public async Task<IActionResult> CreateComplaint(
        CreateComplaintRequest request,
        CancellationToken cancellationToken)
    {
        var reporterId = GetUserId();
        if (reporterId == Guid.Empty)
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Description))
            return FieldError(nameof(request.Description), "Description is required.");

        var reporterExists = await _db.Users.AnyAsync(user => user.Id == reporterId, cancellationToken);
        if (!reporterExists)
            return Unauthorized();
        if (request.RideId.HasValue &&
            !await _db.Rides.AnyAsync(ride => ride.Id == request.RideId.Value, cancellationToken))
        {
            return FieldError(nameof(request.RideId), "Ride was not found.");
        }

        var complaint = new Complaint
        {
            PassengerId = reporterId,
            RideId = request.RideId,
            Description = request.Description.Trim(),
            Status = ComplaintStatus.Open,
            CreatedAt = DateTime.UtcNow
        };
        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(cancellationToken);

        return Created("/api/complaints/me", ToComplaintResponse(complaint));
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetMyComplaints(CancellationToken cancellationToken)
    {
        var reporterId = GetUserId();
        var complaints = await _db.Complaints
            .Where(complaint => complaint.PassengerId == reporterId)
            .OrderByDescending(complaint => complaint.CreatedAt)
            .ToListAsync(cancellationToken);
        return Ok(complaints.Select(ToComplaintResponse));
    }

    /// <summary>Returns unresolved complaints with reporter and ride details for Admin review.</summary>
    [HttpGet("/api/admin/complaints")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminComplaintResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForAdmin(CancellationToken cancellationToken)
    {
        var complaints = await _db.Complaints
            .AsNoTracking()
            .Where(complaint => complaint.Status == ComplaintStatus.Open
                || complaint.Status == ComplaintStatus.InReview)
            .Include(complaint => complaint.Passenger)
            .Include(complaint => complaint.Ride)
            .OrderByDescending(complaint => complaint.CreatedAt)
            .ToListAsync(cancellationToken);

        return Ok(complaints.Select(complaint => new AdminComplaintResponse(
            complaint.Id,
            complaint.Description,
            complaint.Status.ToString(),
            new DateTimeOffset(DateTime.SpecifyKind(complaint.CreatedAt, DateTimeKind.Utc)),
            new AdminComplaintReporterResponse(
                complaint.Passenger.Id,
                complaint.Passenger.FullName,
                complaint.Passenger.Email),
            complaint.Ride == null
                ? null
                : new AdminComplaintRideResponse(
                    complaint.Ride.Id,
                    complaint.Ride.PickupArea,
                    complaint.Ride.Destination,
                    complaint.Ride.Status.ToString()))).ToList());
    }

    private Guid GetUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : Guid.Empty;

    private IActionResult FieldError(string field, string message) =>
        BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status400BadRequest
        });

    private static object ToComplaintResponse(Complaint complaint) => new
    {
        complaint.Id,
        reporterId = complaint.PassengerId,
        complaint.RideId,
        complaint.Description,
        status = complaint.Status.ToString(),
        complaint.CreatedAt
    };
}

/// <summary>Fields used to submit a complaint.</summary>
public sealed class CreateComplaintRequest
{
    public Guid? RideId { get; set; }

    [Required, StringLength(1000)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>An unresolved complaint and its related reporter and optional ride.</summary>
public sealed record AdminComplaintResponse(
    Guid Id,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    AdminComplaintReporterResponse Reporter,
    AdminComplaintRideResponse? Ride);

/// <summary>Identity details for the passenger who filed a complaint.</summary>
public sealed record AdminComplaintReporterResponse(Guid Id, string Name, string Email);

/// <summary>Route and status details for a complaint's ride, when supplied.</summary>
public sealed record AdminComplaintRideResponse(Guid Id, string Pickup, string Destination, string Status);
