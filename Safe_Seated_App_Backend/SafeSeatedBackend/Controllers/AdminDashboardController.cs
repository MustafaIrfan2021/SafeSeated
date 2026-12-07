using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/dashboard")]
public sealed class AdminDashboardController : ControllerBase
{
    private readonly SafeSeatedDbContext _db;

    public AdminDashboardController(SafeSeatedDbContext db)
    {
        _db = db;
    }

    /// <summary>Returns live dashboard counts supported by persisted platform data.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(AdminDashboardResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardResponse>> Get(CancellationToken cancellationToken)
    {
        var totalPassengers = await _db.Users.CountAsync(
            user => user.Role == UserRole.Passenger, cancellationToken);
        var totalDrivers = await _db.Users.CountAsync(
            user => user.Role == UserRole.Driver, cancellationToken);
        var pendingDriverVerifications = await _db.Users.CountAsync(
            user => user.Role == UserRole.Driver && user.Status == UserStatus.Pending,
            cancellationToken);
        var pendingPassengerVerifications = await _db.Users.CountAsync(
            user => user.Role == UserRole.Passenger && user.Status == UserStatus.Pending,
            cancellationToken);
        var approvedDrivers = await _db.Users.CountAsync(
            user => user.Role == UserRole.Driver && user.Status == UserStatus.Verified,
            cancellationToken);
        var activeBookings = await _db.Bookings.CountAsync(
            booking => booking.Status == BookingStatus.Accepted
                || booking.Status == BookingStatus.Active,
            cancellationToken);
        var completedRides = await _db.Rides.CountAsync(
            ride => ride.Status == RideStatus.Completed, cancellationToken);
        var openComplaints = await _db.Complaints.CountAsync(
            complaint => complaint.Status == ComplaintStatus.Open
                || complaint.Status == ComplaintStatus.InReview,
            cancellationToken);

        return Ok(new AdminDashboardResponse(
            totalPassengers,
            totalDrivers,
            pendingDriverVerifications,
            pendingPassengerVerifications,
            approvedDrivers,
            activeBookings,
            completedRides,
            openComplaints,
            SuspendedAccounts: null,
            Finance: null,
            RecentActivity: null));
    }
}

/// <summary>Dashboard metrics and explicit availability for data not persisted by the API.</summary>
public sealed record AdminDashboardResponse(
    int TotalPassengers,
    int TotalDrivers,
    int PendingDriverVerifications,
    int PendingPassengerVerifications,
    int ApprovedDrivers,
    int ActiveBookings,
    int CompletedRides,
    int OpenComplaints,
    int? SuspendedAccounts,
    AdminDashboardFinanceResponse? Finance,
    IReadOnlyList<AdminDashboardActivityResponse>? RecentActivity);

/// <summary>Fee and payment-confirmation totals when payment records are supported.</summary>
public sealed record AdminDashboardFinanceResponse(
    decimal GeneratedFees,
    decimal CollectedFees,
    decimal OutstandingFees,
    int PendingPaymentConfirmations);

/// <summary>A persisted admin action and its timestamp.</summary>
public sealed record AdminDashboardActivityResponse(
    DateTimeOffset When,
    string Admin,
    string Action,
    string Target,
    string Note);
