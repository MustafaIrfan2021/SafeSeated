using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Controllers;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Tests;

public sealed class AdminDashboardTests
{
    [Fact]
    public async Task DashboardCountsPersistedRecordsAndMarksUnsupportedMetricsUnavailable()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (admin, driver, passenger, otherPassenger) = await database.SeedAsync();
        var activeRide = new Ride
        {
            DriverId = driver.Id,
            Driver = driver,
            PickupArea = "Campus",
            Destination = "City Center",
            DepartureTime = DateTime.UtcNow.AddDays(1),
            PricePerSeat = 300,
            SeatsOffered = 3,
            Status = RideStatus.Active
        };
        var completedRide = new Ride
        {
            DriverId = driver.Id,
            Driver = driver,
            PickupArea = "Campus",
            Destination = "Airport",
            DepartureTime = DateTime.UtcNow.AddDays(-1),
            PricePerSeat = 400,
            SeatsOffered = 2,
            Status = RideStatus.Completed
        };
        database.Context.Rides.AddRange(activeRide, completedRide);
        database.Context.Bookings.AddRange(
            CreateBooking(activeRide, passenger, BookingStatus.Accepted),
            CreateBooking(activeRide, otherPassenger, BookingStatus.Active),
            CreateBooking(completedRide, passenger, BookingStatus.Completed));
        database.Context.Complaints.AddRange(
            CreateComplaint(passenger, activeRide, ComplaintStatus.Open),
            CreateComplaint(otherPassenger, null, ComplaintStatus.InReview),
            CreateComplaint(passenger, completedRide, ComplaintStatus.Resolved));
        await database.Context.SaveChangesAsync();

        var actionResult = await new AdminDashboardController(database.Context).Get(CancellationToken.None);
        var result = Assert.IsType<OkObjectResult>(actionResult.Result);
        var summary = Assert.IsType<AdminDashboardResponse>(result.Value);

        Assert.Equal(2, summary.TotalPassengers);
        Assert.Equal(1, summary.TotalDrivers);
        Assert.Equal(1, summary.PendingDriverVerifications);
        Assert.Equal(1, summary.PendingPassengerVerifications);
        Assert.Equal(0, summary.ApprovedDrivers);
        Assert.Equal(2, summary.ActiveBookings);
        Assert.Equal(1, summary.CompletedRides);
        Assert.Equal(2, summary.OpenComplaints);
        Assert.Null(summary.SuspendedAccounts);
        Assert.Null(summary.Finance);
        Assert.Null(summary.RecentActivity);
        Assert.Equal("Admin", typeof(AdminDashboardController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single()
            .Roles);
        Assert.NotEqual(Guid.Empty, admin.Id);
    }

    [Fact]
    public async Task AdminComplaintListIncludesUnresolvedOnlyAndAssociatedDetails()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (admin, driver, passenger, _) = await database.SeedAsync();
        var ride = new Ride
        {
            DriverId = driver.Id,
            Driver = driver,
            PickupArea = "Campus",
            Destination = "City Center",
            DepartureTime = DateTime.UtcNow.AddDays(1),
            PricePerSeat = 300,
            SeatsOffered = 3
        };
        var complaint = CreateComplaint(passenger, ride, ComplaintStatus.InReview);
        database.Context.Rides.Add(ride);
        database.Context.Complaints.AddRange(
            complaint,
            CreateComplaint(passenger, null, ComplaintStatus.Resolved));
        await database.Context.SaveChangesAsync();
        var controller = new ComplaintsController(database.Context);
        database.SetCurrentUser(controller, admin.Id, UserRole.Admin);

        var result = Assert.IsType<OkObjectResult>(
            await controller.GetForAdmin(CancellationToken.None));
        var item = Assert.Single(
            Assert.IsAssignableFrom<IEnumerable<AdminComplaintResponse>>(result.Value));

        Assert.Equal(complaint.Description, item.Description);
        Assert.Equal("InReview", item.Status);
        Assert.Equal(passenger.FullName, item.Reporter.Name);
        Assert.Equal(ride.PickupArea, item.Ride?.Pickup);
        Assert.Equal(ride.Destination, item.Ride?.Destination);
        Assert.Equal("Admin", typeof(ComplaintsController)
            .GetMethod(nameof(ComplaintsController.GetForAdmin))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single()
            .Roles);
    }

    private static Booking CreateBooking(Ride ride, User passenger, BookingStatus status) => new()
    {
        RideId = ride.Id,
        Ride = ride,
        PassengerId = passenger.Id,
        Passenger = passenger,
        SeatsRequested = 1,
        FareTotal = ride.PricePerSeat,
        PickupTime = ride.DepartureTime,
        TravelDate = ride.DepartureTime.Date,
        Status = status
    };

    private static Complaint CreateComplaint(User passenger, Ride? ride, ComplaintStatus status) => new()
    {
        PassengerId = passenger.Id,
        Passenger = passenger,
        RideId = ride?.Id,
        Ride = ride,
        Description = $"Complaint {Guid.NewGuid():N}",
        Status = status
    };

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private TestDatabase(SqliteConnection connection, SafeSeatedDbContext context)
        {
            _connection = connection;
            Context = context;
        }

        public SafeSeatedDbContext Context { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<SafeSeatedDbContext>()
                .UseSqlite(connection)
                .Options;
            var context = new SafeSeatedDbContext(options);
            await context.Database.EnsureCreatedAsync();
            return new TestDatabase(connection, context);
        }

        public async Task<(User Admin, User Driver, User Passenger, User OtherPassenger)> SeedAsync()
        {
            var admin = CreateUser(UserRole.Admin, "admin", UserStatus.Verified);
            var driver = CreateUser(UserRole.Driver, "driver", UserStatus.Pending);
            var passenger = CreateUser(UserRole.Passenger, "passenger", UserStatus.Pending);
            var otherPassenger = CreateUser(UserRole.Passenger, "other-passenger", UserStatus.Verified);
            Context.Users.AddRange(admin, driver, passenger, otherPassenger);
            await Context.SaveChangesAsync();
            return (admin, driver, passenger, otherPassenger);
        }

        public void SetCurrentUser(ControllerBase controller, Guid userId, UserRole role) =>
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                        new Claim(ClaimTypes.Role, role.ToString())
                    ], authenticationType: "test"))
                }
            };

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }

        private static User CreateUser(UserRole role, string name, UserStatus status) => new()
        {
            Role = role,
            FullName = name,
            Phone = role == UserRole.Admin ? "03000000001"
                : name == "driver" ? "03000000002"
                : name == "passenger" ? "03000000003"
                : "03000000004",
            Email = $"{name}@example.com",
            PasswordHash = "test-hash",
            Cnic = role == UserRole.Admin ? "1111111111111"
                : name == "driver" ? "2222222222222"
                : name == "passenger" ? "3333333333333"
                : "4444444444444",
            Status = status
        };
    }
}
