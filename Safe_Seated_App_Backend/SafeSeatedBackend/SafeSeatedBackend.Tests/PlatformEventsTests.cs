using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SafeSeatedBackend.Controllers;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;
using SafeSeatedBackend.Services;

namespace SafeSeatedBackend.Tests;

public sealed class PlatformEventsTests
{
    [Fact]
    public async Task BookingCreationCreatesDriverNotificationAndActivityOnce()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        var controller = database.CreateBookingsController(passenger);
        var request = new CreateBookingRequest { RideId = ride.Id, Seats = 1 };

        var first = await controller.CreateBooking(request, CancellationToken.None);
        var retry = await controller.CreateBooking(request, CancellationToken.None);

        Assert.IsType<CreatedAtActionResult>(first);
        Assert.IsType<ConflictObjectResult>(retry);
        Assert.Single(await database.Context.Bookings.ToListAsync());
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(driver.Id, notification.RecipientUserId);
        Assert.Equal("BookingCreated", notification.EventType);
        Assert.Single(await database.Context.ActivityEvents.ToListAsync());

        var notificationResponse = await database.CreateNotificationsController(driver).GetMine(
            unreadOnly: true,
            cancellationToken: CancellationToken.None);
        var page = Assert.IsType<UserNotificationPageResponse>(
            Assert.IsType<OkObjectResult>(notificationResponse.Result).Value);
        Assert.Single(page.Items);
        Assert.Equal(1, page.UnreadCount);
    }

    [Fact]
    public async Task BookingAcceptanceCreatesActivityAndPassengerNotification()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        var booking = database.CreateBooking(ride, passenger);
        database.Context.Bookings.Add(booking);
        await database.Context.SaveChangesAsync();

        var result = await database.CreateBookingsController(driver).UpdateBookingStatus(
            booking.Id,
            new UpdateBookingStatusRequest { Status = nameof(BookingStatus.Accepted) },
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(BookingStatus.Accepted, booking.Status);
        var activity = await database.Context.ActivityEvents.SingleAsync();
        Assert.Equal("BookingAccepted", activity.EventType);
        Assert.Equal(driver.Id, activity.ActorUserId);
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(passenger.Id, notification.RecipientUserId);
        Assert.Equal("BookingAccepted", notification.EventType);
    }

    [Theory]
    [InlineData(nameof(BookingStatus.Rejected), UserRole.Driver, "BookingRejected")]
    [InlineData(nameof(BookingStatus.Cancelled), UserRole.Passenger, "BookingCancelled")]
    public async Task BookingRejectionAndCancellationCreateEvents(
        string status,
        UserRole actorRole,
        string expectedEventType)
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        var booking = database.CreateBooking(ride, passenger);
        database.Context.Bookings.Add(booking);
        await database.Context.SaveChangesAsync();
        var actor = actorRole == UserRole.Driver ? driver : passenger;

        var result = await database.CreateBookingsController(actor).UpdateBookingStatus(
            booking.Id,
            new UpdateBookingStatusRequest { Status = status },
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var activity = await database.Context.ActivityEvents.SingleAsync();
        Assert.Equal(expectedEventType, activity.EventType);
        Assert.Equal(actor.Id, activity.ActorUserId);
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(
            actorRole == UserRole.Driver ? passenger.Id : driver.Id,
            notification.RecipientUserId);
        Assert.Equal(expectedEventType, notification.EventType);
    }

    [Theory]
    [InlineData(nameof(BookingStatus.Active), nameof(BookingStatus.Accepted), "TripStarted", "Trip started")]
    [InlineData(nameof(BookingStatus.Completed), nameof(BookingStatus.Active), "TripCompleted", "Trip completed")]
    public async Task TripStatusTransitionsNotifyPassengerOnceAndAppearInNotifications(
        string nextStatus,
        string initialStatus,
        string expectedEventType,
        string expectedTitle)
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        ride.DepartureTime = DateTime.UtcNow.AddMinutes(-1);
        var booking = database.CreateBooking(ride, passenger);
        booking.Status = Enum.Parse<BookingStatus>(initialStatus);
        database.Context.Bookings.Add(booking);
        await database.Context.SaveChangesAsync();

        var result = await database.CreateBookingsController(driver).UpdateBookingStatus(
            booking.Id,
            new UpdateBookingStatusRequest { Status = nextStatus },
            CancellationToken.None);
        var duplicate = await database.CreateBookingsController(driver).UpdateBookingStatus(
            booking.Id,
            new UpdateBookingStatusRequest { Status = nextStatus },
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.IsType<ConflictObjectResult>(duplicate);
        Assert.Equal(Enum.Parse<BookingStatus>(nextStatus), booking.Status);
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(passenger.Id, notification.RecipientUserId);
        Assert.Equal(expectedEventType, notification.EventType);
        Assert.Equal(expectedTitle, notification.Title);
        Assert.Equal(booking.Id, notification.RelatedBookingId);
        Assert.Equal(ride.Id, notification.RelatedRideId);

        var response = await database.CreateNotificationsController(passenger).GetMine(
            cancellationToken: CancellationToken.None);
        var page = Assert.IsType<UserNotificationPageResponse>(
            Assert.IsType<OkObjectResult>(response.Result).Value);
        var item = Assert.Single(page.Items);
        Assert.Equal(expectedEventType, item.EventType);
        Assert.Equal(expectedTitle, item.Title);
        Assert.Equal(1, page.UnreadCount);
    }

    [Fact]
    public async Task ReadEndpointsAreRecipientScopedAndReadAllOnlyUpdatesOwnNotifications()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        var otherPassenger = database.CreateUser(UserRole.Passenger, "other-passenger");
        database.Context.Users.Add(otherPassenger);
        var ownUnread = database.CreateNotification(driver.Id, "first");
        var ownRead = database.CreateNotification(driver.Id, "second");
        ownRead.ReadAt = DateTime.UtcNow;
        var otherUnread = database.CreateNotification(otherPassenger.Id, "third");
        database.Context.UserNotifications.AddRange(ownUnread, ownRead, otherUnread);
        await database.Context.SaveChangesAsync();

        var ownerController = database.CreateNotificationsController(driver);
        var otherUserPage = await database.CreateNotificationsController(otherPassenger).GetMine(
            cancellationToken: CancellationToken.None);
        var readResult = await ownerController.MarkRead(ownUnread.Id, CancellationToken.None);
        var otherUserResult = await database.CreateNotificationsController(passenger)
            .MarkRead(ownUnread.Id, CancellationToken.None);
        var readAllResult = await ownerController.MarkAllRead(CancellationToken.None);

        Assert.IsType<OkObjectResult>(readResult.Result);
        Assert.IsType<NotFoundResult>(otherUserResult.Result);
        var isolatedPage = Assert.IsType<UserNotificationPageResponse>(
            Assert.IsType<OkObjectResult>(otherUserPage.Result).Value);
        Assert.Equal(otherUnread.Id, Assert.Single(isolatedPage.Items).Id);
        var updatedCount = Assert.IsType<MarkAllNotificationsReadResponse>(
            Assert.IsType<OkObjectResult>(readAllResult.Result).Value);
        Assert.Equal(0, updatedCount.UpdatedCount);
        Assert.Null(await database.Context.UserNotifications
            .Where(item => item.Id == otherUnread.Id)
            .Select(item => item.ReadAt)
            .SingleAsync());

        ownRead.ReadAt = null;
        await database.Context.SaveChangesAsync();
        var secondReadAll = await ownerController.MarkAllRead(CancellationToken.None);
        var secondUpdatedCount = Assert.IsType<MarkAllNotificationsReadResponse>(
            Assert.IsType<OkObjectResult>(secondReadAll.Result).Value);
        Assert.Equal(1, secondUpdatedCount.UpdatedCount);
        Assert.Null(await database.Context.UserNotifications
            .Where(item => item.Id == otherUnread.Id)
            .Select(item => item.ReadAt)
            .SingleAsync());
    }

    [Fact]
    public async Task ActivityEndpointIsAdminOnlyAndSupportsFilteringAndPagination()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, _) = await database.SeedRideAsync();
        var start = DateTime.UtcNow.AddDays(-2);
        database.Context.ActivityEvents.AddRange(
            database.CreateActivity("booking:first", "BookingCreated", passenger, "Passenger created booking.", start),
            database.CreateActivity("booking:second", "BookingCreated", driver, "Driver accepted booking.", start.AddHours(1)),
            database.CreateActivity("ride:third", "RideCancelled", driver, "Driver cancelled ride.", start.AddHours(2)));
        await database.Context.SaveChangesAsync();

        var controller = database.CreateAdminActivityController();
        var result = await controller.GetActivityEvents(
            page: 1,
            pageSize: 1,
            search: "booking",
            eventType: "BookingCreated",
            from: new DateTimeOffset(start, TimeSpan.Zero),
            to: new DateTimeOffset(start.AddHours(1), TimeSpan.Zero),
            cancellationToken: CancellationToken.None);

        var page = Assert.IsType<ActivityEventPageResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal("BookingCreated", Assert.Single(page.Items).EventType);
        var authorization = Assert.Single(
            typeof(AdminActivityController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>());
        Assert.Equal("Admin", authorization.Roles);
    }

    [Fact]
    public async Task RideCancellationCreatesPassengerNotificationAndActivity()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (driver, passenger, ride) = await database.SeedRideAsync();
        var booking = database.CreateBooking(ride, passenger);
        booking.Status = BookingStatus.Accepted;
        database.Context.Bookings.Add(booking);
        await database.Context.SaveChangesAsync();

        var result = await database.CreateRidesController(driver).DeleteRide(
            ride.Id,
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(RideStatus.Cancelled, ride.Status);
        var activity = await database.Context.ActivityEvents.SingleAsync();
        Assert.Equal("RideCancelled", activity.EventType);
        Assert.Equal(driver.Id, activity.ActorUserId);
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(passenger.Id, notification.RecipientUserId);
        Assert.Equal(ride.Id, notification.RelatedRideId);
    }

    [Fact]
    public async Task SosRetryCreatesOnlyOneActivityAndAdminNotification()
    {
        await using var database = await TestDatabase.CreateAsync();
        var (_, passenger, _) = await database.SeedRideAsync();
        var admin = database.CreateUser(UserRole.Admin, "admin");
        database.Context.Users.Add(admin);
        await database.Context.SaveChangesAsync();
        var request = new CreateEmergencyAlertRequest { ClientRequestId = Guid.NewGuid() };
        var controller = database.CreateEmergencyAlertsController(passenger);

        var first = await controller.Create(request, CancellationToken.None);
        var retry = await controller.Create(request, CancellationToken.None);

        Assert.IsType<CreatedResult>(first);
        Assert.IsType<OkObjectResult>(retry);
        Assert.Single(await database.Context.EmergencyAlerts.ToListAsync());
        var activity = await database.Context.ActivityEvents.SingleAsync();
        Assert.Equal("EmergencySosCreated", activity.EventType);
        Assert.Equal(passenger.Id, activity.ActorUserId);
        var notification = await database.Context.UserNotifications.SingleAsync();
        Assert.Equal(admin.Id, notification.RecipientUserId);
        Assert.Equal("EmergencySosCreated", notification.EventType);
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

        public async Task<(User Driver, User Passenger, Ride Ride)> SeedRideAsync()
        {
            var driver = CreateUser(UserRole.Driver, "driver");
            var passenger = CreateUser(UserRole.Passenger, "passenger");
            var ride = new Ride
            {
                DriverId = driver.Id,
                Driver = driver,
                PickupArea = "Campus",
                Destination = "City Center",
                DepartureTime = DateTime.UtcNow.AddDays(1),
                PricePerSeat = 250,
                SeatsOffered = 3,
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

        public Booking CreateBooking(Ride ride, User passenger) => new()
        {
            RideId = ride.Id,
            Ride = ride,
            PassengerId = passenger.Id,
            Passenger = passenger,
            SeatsRequested = 1,
            FareTotal = ride.PricePerSeat,
            PickupTime = ride.DepartureTime,
            TravelDate = ride.DepartureTime.Date,
            Status = BookingStatus.Pending
        };

        public UserNotification CreateNotification(Guid recipientId, string key) => new()
        {
            RecipientUserId = recipientId,
            EventType = "BookingCreated",
            Title = "Booking",
            Message = "Booking update.",
            DeduplicationKey = key
        };

        public ActivityEvent CreateActivity(
            string key,
            string eventType,
            User actor,
            string description,
            DateTime occurredAt) => new()
        {
            EventKey = key,
            EventType = eventType,
            ActorUserId = actor.Id,
            ActorName = actor.FullName,
            ActorRole = actor.Role.ToString(),
            Description = description,
            OccurredAt = occurredAt
        };

        public BookingsController CreateBookingsController(User user)
        {
            var controller = new BookingsController(
                Context,
                new PlatformEventsService(Context),
                new LiveTripSharingService(Context));
            SetCurrentUser(controller, user);
            return controller;
        }

        public NotificationsController CreateNotificationsController(User user)
        {
            var controller = new NotificationsController(new PlatformEventsService(Context));
            SetCurrentUser(controller, user);
            return controller;
        }

        public AdminActivityController CreateAdminActivityController()
        {
            var controller = new AdminActivityController(new PlatformEventsService(Context));
            var admin = CreateUser(UserRole.Admin, "activity-admin");
            SetCurrentUser(controller, admin);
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

        public EmergencyAlertsController CreateEmergencyAlertsController(User user)
        {
            var controller = new EmergencyAlertsController(Context, new PlatformEventsService(Context));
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
