using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Controllers;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Tests;

public sealed class LiveTripSharingTests
{
    [Fact]
    public async Task ShareStartsWithHashedTokenAndPublicEndpointReturnsOnlyLatestLocation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, booking) = await database.SeedActiveBookingAsync();
        var controller = database.CreatePassengerController(passenger);

        var started = await controller.Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var response = Assert.IsType<LiveTripShareStartResponse>(
            Assert.IsType<OkObjectResult>(started.Result).Value);
        var share = await database.Context.LiveTripShares.SingleAsync();

        Assert.Equal(64, share.TokenHash.Length);
        Assert.NotEqual(response.ShareToken, share.TokenHash);
        Assert.Equal(booking.Id, share.BookingId);
        Assert.InRange(
            (response.ExpiresAt - DateTimeOffset.UtcNow).TotalHours,
            11.9,
            12.1);

        Assert.IsType<NotFoundResult>(
            (await database.CreatePublicController().GetLocation(
                response.ShareToken,
                CancellationToken.None)).Result);

        var firstUpdate = await controller.UpdateLocation(
            booking.Id,
            new UpdateLiveTripLocationRequest { Latitude = 24.86, Longitude = 67.01 },
            CancellationToken.None);
        var secondUpdate = await controller.UpdateLocation(
            booking.Id,
            new UpdateLiveTripLocationRequest { Latitude = 24.87, Longitude = 67.02 },
            CancellationToken.None);
        Assert.IsType<NoContentResult>(firstUpdate);
        Assert.IsType<NoContentResult>(secondUpdate);
        Assert.Single(await database.Context.LiveTripShares.ToListAsync());

        var publicResult = await database.CreatePublicController().GetLocation(
            response.ShareToken,
            CancellationToken.None);
        var location = Assert.IsType<PublicTripLocationResponse>(
            Assert.IsType<OkObjectResult>(publicResult.Result).Value);
        Assert.Equal(24.87, location.Latitude);
        Assert.Equal(67.02, location.Longitude);
        Assert.True(location.UpdatedAt <= DateTimeOffset.UtcNow);
        Assert.Equal(
            new[] { "Latitude", "Longitude", "UpdatedAt" },
            typeof(PublicTripLocationResponse).GetProperties().Select(property => property.Name));
        Assert.Equal(booking.RideId, booking.Ride.Id);
        Assert.Equal(UserRole.Driver, driver.Role);
    }

    [Fact]
    public async Task ShareRequiresConsentActiveBookingAndPassengerOwnership()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (_, passenger, booking) = await database.SeedActiveBookingAsync();
        var otherPassenger = database.CreateUser(UserRole.Passenger, "other");
        var (_, _, inactiveRide) = await database.SeedRideAsync();
        var inactiveBooking = database.CreateBooking(
            passenger,
            inactiveRide,
            BookingStatus.Accepted);
        database.Context.Bookings.Add(inactiveBooking);
        await database.Context.SaveChangesAsync();

        var noConsent = await database.CreatePassengerController(passenger).Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = false },
            CancellationToken.None);
        var wrongOwner = await database.CreatePassengerController(otherPassenger).Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var inactive = await database.CreatePassengerController(passenger).Start(
            inactiveBooking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(noConsent.Result);
        Assert.IsType<NotFoundResult>(wrongOwner.Result);
        Assert.IsType<ConflictObjectResult>(inactive.Result);
        Assert.Empty(await database.Context.LiveTripShares.ToListAsync());
    }

    [Fact]
    public async Task DuplicateStartIsRejectedAndRevokeClearsLocationAndInvalidatesToken()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (_, passenger, booking) = await database.SeedActiveBookingAsync();
        var controller = database.CreatePassengerController(passenger);
        var first = await controller.Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var firstResponse = Assert.IsType<LiveTripShareStartResponse>(
            Assert.IsType<OkObjectResult>(first.Result).Value);
        await controller.UpdateLocation(
            booking.Id,
            new UpdateLiveTripLocationRequest { Latitude = 24.86, Longitude = 67.01 },
            CancellationToken.None);

        var duplicate = await controller.Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var revoked = await controller.Revoke(booking.Id, CancellationToken.None);
        var row = await database.Context.LiveTripShares.SingleAsync();
        var publicResult = await database.CreatePublicController().GetLocation(
            firstResponse.ShareToken,
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(duplicate.Result);
        Assert.IsType<NoContentResult>(revoked);
        Assert.NotNull(row.RevokedAt);
        Assert.Null(row.LatestLatitude);
        Assert.Null(row.LatestLongitude);
        Assert.Null(row.LocationUpdatedAt);
        Assert.IsType<NotFoundResult>(publicResult.Result);
    }

    [Fact]
    public async Task RestartRotatesTokenAndReusesSingleBookingSession()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (_, passenger, booking) = await database.SeedActiveBookingAsync();
        var controller = database.CreatePassengerController(passenger);

        var first = await controller.Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var firstToken = Assert.IsType<LiveTripShareStartResponse>(
            Assert.IsType<OkObjectResult>(first.Result).Value).ShareToken;
        await controller.Revoke(booking.Id, CancellationToken.None);
        var second = await controller.Start(
            booking.Id,
            new CreateLiveTripShareRequest { ConsentConfirmed = true },
            CancellationToken.None);
        var secondToken = Assert.IsType<LiveTripShareStartResponse>(
            Assert.IsType<OkObjectResult>(second.Result).Value).ShareToken;

        Assert.NotEqual(firstToken, secondToken);
        Assert.Single(await database.Context.LiveTripShares.ToListAsync());
        Assert.IsType<NotFoundResult>(
            (await database.CreatePublicController().GetLocation(
                firstToken,
                CancellationToken.None)).Result);
    }

    [Fact]
    public async Task InvalidCoordinatesAreRejectedAndExpiredCoordinatesAreCleared()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (_, passenger, booking) = await database.SeedActiveBookingAsync();
        var sharing = new LiveTripSharingService(database.Context);
        var started = await sharing.StartAsync(passenger.Id, booking.Id, CancellationToken.None);
        var token = Assert.IsType<LiveTripShareStartResponse>(started.Response).ShareToken;

        var invalid = await sharing.UpdateLocationAsync(
            passenger.Id,
            booking.Id,
            double.NaN,
            67,
            CancellationToken.None);
        Assert.Equal(LiveTripShareUpdateStatus.InvalidLocation, invalid);

        var valid = await sharing.UpdateLocationAsync(
            passenger.Id,
            booking.Id,
            24.86,
            67.01,
            CancellationToken.None);
        Assert.Equal(LiveTripShareUpdateStatus.Updated, valid);
        var share = await database.Context.LiveTripShares.SingleAsync();
        share.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await database.Context.SaveChangesAsync();

        Assert.Null(await sharing.GetPublicLocationAsync(token, CancellationToken.None));
        Assert.Equal(1, await sharing.CleanupExpiredSharesAsync(CancellationToken.None));
        await database.Context.Entry(share).ReloadAsync();
        Assert.NotNull(share.RevokedAt);
        Assert.Null(share.LatestLatitude);
        Assert.Null(share.LatestLongitude);
        Assert.Null(share.LocationUpdatedAt);
    }

    [Fact]
    public async Task CompletingBookingRevokesShareAndClearsLocation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, booking) = await database.SeedActiveBookingAsync();
        var sharing = new LiveTripSharingService(database.Context);
        await sharing.StartAsync(passenger.Id, booking.Id, CancellationToken.None);
        await sharing.UpdateLocationAsync(
            passenger.Id,
            booking.Id,
            24.86,
            67.01,
            CancellationToken.None);
        booking.Ride.DepartureTime = DateTime.UtcNow.AddMinutes(-1);

        var result = await database.CreateBookingController(driver).UpdateBookingStatus(
            booking.Id,
            new UpdateBookingStatusRequest { Status = nameof(BookingStatus.Completed) },
            CancellationToken.None);
        var share = await database.Context.LiveTripShares.SingleAsync();

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(BookingStatus.Completed, booking.Status);
        Assert.NotNull(share.RevokedAt);
        Assert.Null(share.LatestLatitude);
        Assert.Null(share.LatestLongitude);
    }

    [Fact]
    public async Task DriverRideCancellationRevokesActiveBookingShares()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, booking) = await database.SeedActiveBookingAsync();
        var sharing = new LiveTripSharingService(database.Context);
        await sharing.StartAsync(passenger.Id, booking.Id, CancellationToken.None);
        await sharing.UpdateLocationAsync(
            passenger.Id,
            booking.Id,
            24.86,
            67.01,
            CancellationToken.None);

        var result = await database.CreateRidesController(driver).DeleteRide(
            booking.RideId,
            CancellationToken.None);
        var share = await database.Context.LiveTripShares.SingleAsync();

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.NotNull(share.RevokedAt);
        Assert.Null(share.LatestLatitude);
        Assert.Null(share.LatestLongitude);
    }

    [Fact]
    public async Task PublicEndpointSetsNoStoreHeadersAndHidesUnknownTokens()
    {
        await using var database = await TestDatabase.CreateAsync();
        var controller = database.CreatePublicController();

        var result = await controller.GetLocation("not-a-valid-token", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
        Assert.Equal("no-store, no-cache, max-age=0", controller.Response.Headers.CacheControl);
        Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"]);
    }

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

        public async Task<(User Driver, User Passenger, Booking Booking)> SeedActiveBookingAsync()
        {
            var driver = CreateUser(UserRole.Driver, "driver");
            var passenger = CreateUser(UserRole.Passenger, "passenger");
            var ride = new Ride
            {
                DriverId = driver.Id,
                Driver = driver,
                PickupArea = "Campus",
                Destination = "City Center",
                DepartureTime = DateTime.UtcNow.AddDays(-1),
                PricePerSeat = 250,
                SeatsOffered = 3,
                Status = RideStatus.Active
            };
            var booking = CreateBooking(passenger, ride, BookingStatus.Active);
            Context.Users.AddRange(driver, passenger);
            Context.Rides.Add(ride);
            Context.Bookings.Add(booking);
            await Context.SaveChangesAsync();
            return (driver, passenger, booking);
        }

        public async Task<(User Driver, User Passenger, Ride Ride)> SeedRideAsync()
        {
            var driver = CreateUser(UserRole.Driver, "other-driver");
            var passenger = CreateUser(UserRole.Passenger, "other-passenger");
            var ride = new Ride
            {
                DriverId = driver.Id,
                Driver = driver,
                PickupArea = "Campus",
                Destination = "Airport",
                DepartureTime = DateTime.UtcNow.AddDays(-1),
                PricePerSeat = 300,
                SeatsOffered = 2,
                Status = RideStatus.Active
            };
            Context.Users.AddRange(driver, passenger);
            Context.Rides.Add(ride);
            await Context.SaveChangesAsync();
            return (driver, passenger, ride);
        }

        public User CreateUser(UserRole role, string name)
        {
            var suffix = Guid.NewGuid().ToString("N");
            return new User
            {
                Role = role,
                FullName = name,
                Phone = $"03{Random.Shared.NextInt64(100_000_000, 999_999_999)}",
                Email = $"{name}-{suffix}@example.com",
                PasswordHash = "test-hash",
                Cnic = $"{Random.Shared.NextInt64(100_000_000, 999_999_999)}0000",
                Status = UserStatus.Verified
            };
        }

        public Booking CreateBooking(User passenger, Ride ride, BookingStatus status) => new()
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

        public LiveTripSharingController CreatePassengerController(User passenger)
        {
            var controller = new LiveTripSharingController(new LiveTripSharingService(Context));
            SetCurrentUser(controller, passenger);
            return controller;
        }

        public PublicTripTrackingController CreatePublicController() =>
            new(new LiveTripSharingService(Context))
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext()
                }
            };

        public BookingsController CreateBookingController(User user)
        {
            var controller = new BookingsController(
                Context,
                new PlatformEventsService(Context),
                new LiveTripSharingService(Context));
            SetCurrentUser(controller, user);
            return controller;
        }

        public RidesController CreateRidesController(User user)
        {
            var controller = new RidesController(
                Context,
                new PlatformEventsService(Context),
                new LiveTripSharingService(Context));
            SetCurrentUser(controller, user);
            return controller;
        }

        private static void SetCurrentUser(ControllerBase controller, User user) =>
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                            new Claim(ClaimTypes.Role, user.Role.ToString())
                        ],
                        authenticationType: "test"))
                }
            };

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
