using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeSeatedBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveTripSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LiveTripShares",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LatestLatitude = table.Column<double>(type: "float", nullable: true),
                    LatestLongitude = table.Column<double>(type: "float", nullable: true),
                    LocationUpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveTripShares", x => x.Id);
                    table.CheckConstraint("CK_LiveTripShares_LatestLatitude", "[LatestLatitude] IS NULL OR ([LatestLatitude] >= -90 AND [LatestLatitude] <= 90)");
                    table.CheckConstraint("CK_LiveTripShares_LatestLongitude", "[LatestLongitude] IS NULL OR ([LatestLongitude] >= -180 AND [LatestLongitude] <= 180)");
                    table.CheckConstraint("CK_LiveTripShares_LocationCoordinates", "([LatestLatitude] IS NULL AND [LatestLongitude] IS NULL AND [LocationUpdatedAt] IS NULL) OR ([LatestLatitude] IS NOT NULL AND [LatestLongitude] IS NOT NULL AND [LocationUpdatedAt] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LiveTripShares_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_LiveTripShares_BookingId",
                table: "LiveTripShares",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LiveTripShares_TokenHash",
                table: "LiveTripShares",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LiveTripShares");
        }
    }
}
