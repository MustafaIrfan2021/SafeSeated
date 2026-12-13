using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using SafeSeatedBackend.Controllers;
using SafeSeatedBackend.Data;
using SafeSeatedBackend.Models;

namespace SafeSeatedBackend.Tests;

public sealed class DocumentsControllerTests
{
    [Fact]
    public async Task DriverCanUploadAllRequiredDocumentsAndReadThemBackAsPending()
    {
        await using var database = await TestDatabase.CreateAsync();
        var driver = new User
        {
            Role = UserRole.Driver,
            FullName = "Test Driver",
            Phone = "03001234567",
            Email = "driver@example.com",
            PasswordHash = "test-hash",
            Cnic = "1234567890123",
            Status = UserStatus.Pending
        };
        database.Context.Users.Add(driver);
        await database.Context.SaveChangesAsync();

        var contentRoot = Path.Combine(
            Path.GetTempPath(),
            "SafeSeatedDocumentUploadTests",
            Guid.NewGuid().ToString("N"));
        var controller = new DocumentsController(
            database.Context,
            new TestWebHostEnvironment(contentRoot),
            new ConfigurationBuilder().Build(),
            NullLogger<DocumentsController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, driver.Id.ToString()),
                    new Claim(ClaimTypes.Role, nameof(UserRole.Driver))
                ], authenticationType: "test"))
            }
        };

        var requiredTypes = new[]
        {
            nameof(DocumentType.CnicFront),
            nameof(DocumentType.CnicBack),
            nameof(DocumentType.DrivingLicence),
            nameof(DocumentType.VehicleRegistration),
            nameof(DocumentType.VehiclePhoto)
        };

        try
        {
            foreach (var documentType in requiredTypes)
            {
                var bytes = new byte[] { 1, 2, 3, 4 };
                await using var stream = new MemoryStream(bytes);
                var file = new FormFile(
                    stream,
                    0,
                    bytes.Length,
                    "file",
                    $"{documentType}.jpg")
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "image/jpeg"
                };

                var result = Assert.IsType<CreatedResult>(
                    await controller.Upload(documentType, file));
                Assert.Equal(StatusCodes.Status201Created, result.StatusCode);
            }

            var persisted = await database.Context.UserDocuments
                .OrderBy(document => document.DocumentType)
                .ToListAsync();
            Assert.Equal(5, persisted.Count);
            Assert.All(persisted, document =>
            {
                Assert.Equal(driver.Id, document.UserId);
                Assert.Equal(DocumentStatus.Pending, document.Status);
            });
            Assert.Equal(
                requiredTypes.OrderBy(type => type),
                persisted.Select(document => document.DocumentType.ToString())
                    .OrderBy(type => type));

            var ownDocuments = Assert.IsType<OkObjectResult>(
                await controller.GetMyDocuments());
            Assert.Equal(
                requiredTypes.OrderBy(type => type),
                ReadDocumentTypes(ownDocuments.Value).OrderBy(type => type));

            var adminDocuments = Assert.IsType<OkObjectResult>(
                await controller.GetDocuments("Pending"));
            Assert.Equal(
                requiredTypes.OrderBy(type => type),
                ReadDocumentTypes(adminDocuments.Value).OrderBy(type => type));
        }
        finally
        {
            if (Directory.Exists(contentRoot))
                Directory.Delete(contentRoot, recursive: true);
        }
    }

    private static IEnumerable<string> ReadDocumentTypes(object? value)
    {
        var rows = Assert.IsAssignableFrom<IEnumerable<object>>(value);
        return rows.Select(row =>
            row.GetType().GetProperty("documentType")!.GetValue(row)!.ToString()!);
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

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public TestWebHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
            WebRootPath = Path.Combine(contentRootPath, "wwwroot");
        }

        public string ApplicationName { get; set; } = "SafeSeatedBackend.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; }
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
