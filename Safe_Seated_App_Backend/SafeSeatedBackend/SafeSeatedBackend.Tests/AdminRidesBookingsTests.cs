using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Controllers;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Tests;

public sealed class AdminRidesBookingsTests
{
    [Fact]
    public async Task AdminRideListIncludesPersistedStatusesAndPaginates()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, _) = await database.SeedUsersAsync();
        var older = CreateRide(driver, "Campus", "Airport", RideStatus.Active);
        older.CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newer = CreateRide(driver, "Campus", "City Center", RideStatus.Completed);
        newer.CreatedAt = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        database.Context.Rides.AddRange(older, newer);
        await database.Context.SaveChangesAsync();

        var controller = new AdminRidesBookingsController(database.Context);
        var result = await controller.GetRides(1, 1, null, null, CancellationToken.None);
        var page = Assert.IsType<AdminRecordsPage<AdminRideRecordResponse>>(result.Value);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        var currentRide = Assert.Single(page.Data);
        Assert.Equal(newer.Id, currentRide.Id);
        Assert.Equal("Driver", currentRide.DriverName);
        Assert.Equal(nameof(RideStatus.Completed), currentRide.Status);

        var filtered = await controller.GetRides(
            1, 20, older.Id.ToString(), nameof(RideStatus.Active), CancellationToken.None);
        var filteredPage = Assert.IsType<AdminRecordsPage<AdminRideRecordResponse>>(filtered.Value);
        var ride = Assert.Single(filteredPage.Data);
        Assert.Equal(older.Id, ride.Id);
    }

    [Fact]
    public async Task AdminBookingListSearchesAndFiltersPersistedRelatedRecords()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger) = await database.SeedUsersAsync();
        var ride = CreateRide(driver, "Campus", "Airport", RideStatus.Active);
        var pending = CreateBooking(ride, passenger, BookingStatus.Pending);
        var completed = CreateBooking(ride, passenger, BookingStatus.Completed);
        database.Context.Rides.Add(ride);
        database.Context.Bookings.AddRange(pending, completed);
        await database.Context.SaveChangesAsync();

        var result = await new AdminRidesBookingsController(database.Context).GetBookings(
            1, 20, "Airport", nameof(BookingStatus.Pending), CancellationToken.None);
        var page = Assert.IsType<AdminRecordsPage<AdminBookingRecordResponse>>(result.Value);
        var booking = Assert.Single(page.Data);

        Assert.Equal(pending.Id, booking.Id);
        Assert.Equal(ride.Id, booking.RideId);
        Assert.Equal(passenger.FullName, booking.PassengerName);
        Assert.Equal(driver.FullName, booking.DriverName);
        Assert.Equal(nameof(BookingStatus.Pending), booking.Status);
    }

    [Fact]
    public async Task AdminListRejectsInvalidStatusAndRequiresAdminRole()
    {
        await using var database = await TestDatabase.CreateAsync();
        var controller = new AdminRidesBookingsController(database.Context);

        var result = await controller.GetBookings(
            1, 20, null, "Unknown", CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        var authorize = typeof(AdminRidesBookingsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .Single();
        Assert.Equal("Admin", authorize.Roles);
    }

    private static Ride CreateRide(User driver, string pickup, string destination, RideStatus status) => new()
    {
        DriverId = driver.Id,
        Driver = driver,
        PickupArea = pickup,
        Destination = destination,
        DepartureTime = DateTime.UtcNow.AddDays(1),
        PricePerSeat = 350,
        SeatsOffered = 3,
        Status = status
    };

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

        public async Task<(User Driver, User Passenger)> SeedUsersAsync()
        {
            var driver = CreateUser(UserRole.Driver, "Driver", "driver@example.com", "03000000001", "1111111111111");
            var passenger = CreateUser(UserRole.Passenger, "Passenger One", "passenger@example.com", "03000000002", "2222222222222");
            Context.Users.AddRange(driver, passenger);
            await Context.SaveChangesAsync();
            return (driver, passenger);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }

        private static User CreateUser(UserRole role, string name, string email, string phone, string cnic) => new()
        {
            Role = role,
            FullName = name,
            Email = email,
            Phone = phone,
            Cnic = cnic,
            PasswordHash = "test-hash",
            Status = UserStatus.Verified
        };
    }
}
