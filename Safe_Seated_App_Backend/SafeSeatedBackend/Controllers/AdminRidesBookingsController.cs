using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin")]
public sealed class AdminRidesBookingsController : ControllerBase
{
    private const int MaximumPageSize = 100;
    private readonly SafeSeatedDbContext _db;

    public AdminRidesBookingsController(SafeSeatedDbContext db)
    {
        _db = db;
    }

    /// <summary>Returns paginated rides, including all persisted statuses, for Admin review.</summary>
    [HttpGet("rides")]
    [ProducesResponseType(typeof(AdminRecordsPage<AdminRideRecordResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminRecordsPage<AdminRideRecordResponse>>> GetRides(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaximumPageSize);

        var query = _db.Rides.AsNoTracking().Include(ride => ride.Driver).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (Guid.TryParse(term, out var rideId))
            {
                query = query.Where(ride =>
                    ride.Id == rideId
                    || ride.PickupArea.Contains(term)
                    || ride.Destination.Contains(term)
                    || ride.Driver.FullName.Contains(term));
            }
            else
            {
                query = query.Where(ride =>
                    ride.PickupArea.Contains(term)
                    || ride.Destination.Contains(term)
                    || ride.Driver.FullName.Contains(term));
            }
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (int.TryParse(status, out _)
                || !Enum.TryParse<RideStatus>(status, ignoreCase: true, out var parsedStatus)
                || !Enum.IsDefined(parsedStatus))
            {
                return FieldError(nameof(status), "Ride status is invalid.");
            }

            query = query.Where(ride => ride.Status == parsedStatus);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rides = await query
            .OrderByDescending(ride => ride.CreatedAt)
            .ThenByDescending(ride => ride.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new AdminRecordsPage<AdminRideRecordResponse>(
            rides.Select(ride => new AdminRideRecordResponse(
                ride.Id,
                ride.DriverId,
                ride.Driver.FullName,
                ride.PickupArea,
                ride.Destination,
                ToDateTimeOffset(ride.DepartureTime),
                ride.SeatsOffered,
                ride.PricePerSeat,
                ride.Status.ToString(),
                ToDateTimeOffset(ride.CreatedAt))).ToList(),
            page,
            pageSize,
            totalCount,
            GetTotalPages(totalCount, pageSize));
    }

    /// <summary>Returns paginated booking records with passenger, driver, and ride details for Admin review.</summary>
    [HttpGet("bookings")]
    [ProducesResponseType(typeof(AdminRecordsPage<AdminBookingRecordResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminRecordsPage<AdminBookingRecordResponse>>> GetBookings(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaximumPageSize);

        var query = _db.Bookings
            .AsNoTracking()
            .Include(booking => booking.Passenger)
            .Include(booking => booking.Ride)
                .ThenInclude(ride => ride.Driver)
            .AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (Guid.TryParse(term, out var recordId))
            {
                query = query.Where(booking =>
                    booking.Id == recordId
                    || booking.RideId == recordId
                    || booking.Passenger.FullName.Contains(term)
                    || booking.Ride.Driver.FullName.Contains(term)
                    || booking.Ride.PickupArea.Contains(term)
                    || booking.Ride.Destination.Contains(term));
            }
            else
            {
                query = query.Where(booking =>
                    booking.Passenger.FullName.Contains(term)
                    || booking.Ride.Driver.FullName.Contains(term)
                    || booking.Ride.PickupArea.Contains(term)
                    || booking.Ride.Destination.Contains(term));
            }
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (int.TryParse(status, out _)
                || !Enum.TryParse<BookingStatus>(status, ignoreCase: true, out var parsedStatus)
                || !Enum.IsDefined(parsedStatus))
            {
                return FieldError(nameof(status), "Booking status is invalid.");
            }

            query = query.Where(booking => booking.Status == parsedStatus);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var bookings = await query
            .OrderByDescending(booking => booking.CreatedAt)
            .ThenByDescending(booking => booking.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new AdminRecordsPage<AdminBookingRecordResponse>(
            bookings.Select(booking => new AdminBookingRecordResponse(
                booking.Id,
                booking.RideId,
                booking.PassengerId,
                booking.Passenger.FullName,
                booking.Ride.DriverId,
                booking.Ride.Driver.FullName,
                booking.Ride.PickupArea,
                booking.Ride.Destination,
                booking.SeatsRequested,
                booking.FareTotal,
                ToDateTimeOffset(booking.Ride.DepartureTime),
                booking.Status.ToString(),
                ToDateTimeOffset(booking.CreatedAt))).ToList(),
            page,
            pageSize,
            totalCount,
            GetTotalPages(totalCount, pageSize));
    }

    private BadRequestObjectResult FieldError(string field, string message) =>
        BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status400BadRequest
        });

    private static int GetTotalPages(int totalCount, int pageSize) =>
        (totalCount + pageSize - 1) / pageSize;

    private static DateTimeOffset ToDateTimeOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}

/// <summary>A page of Admin records and pagination metadata.</summary>
public sealed record AdminRecordsPage<T>(
    IReadOnlyList<T> Data,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

/// <summary>A persisted ride and its Driver summary for Admin review.</summary>
public sealed record AdminRideRecordResponse(
    Guid Id,
    Guid DriverId,
    string DriverName,
    string Pickup,
    string Destination,
    DateTimeOffset DepartureTime,
    int TotalSeats,
    decimal FarePerSeat,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>A persisted booking with passenger, driver, and ride summary details.</summary>
public sealed record AdminBookingRecordResponse(
    Guid Id,
    Guid RideId,
    Guid PassengerId,
    string PassengerName,
    Guid DriverId,
    string DriverName,
    string Pickup,
    string Destination,
    int SeatsRequested,
    decimal FareTotal,
    DateTimeOffset DepartureTime,
    string Status,
    DateTimeOffset CreatedAt);
