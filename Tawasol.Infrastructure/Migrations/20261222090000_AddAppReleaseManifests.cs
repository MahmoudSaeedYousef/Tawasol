using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAppReleaseManifests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppClientVersionStats",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Platform = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    VersionCode = table.Column<int>(type: "int", nullable: false),
                    DayUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CheckCount = table.Column<long>(type: "bigint", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppClientVersionStats", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppReleaseManifests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Platform = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SchemaVersion = table.Column<int>(type: "int", nullable: false),
                    ManifestSeq = table.Column<long>(type: "bigint", nullable: false),
                    VersionCode = table.Column<int>(type: "int", nullable: false),
                    VersionName = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    MinSupportedVersionCode = table.Column<int>(type: "int", nullable: false),
                    Urgency = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ForceFromUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ForceReasonCategory = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    DownloadUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SigningCertSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReleaseNotesAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ReleaseNotesEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RolloutPercent = table.Column<int>(type: "int", nullable: false),
                    MessageAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CriticalReasonAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SupportUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MinAndroidApi = table.Column<int>(type: "int", nullable: true),
                    Abi = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Signature = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    KeyId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Paused = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveRolloutPercent = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppReleaseManifests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppReleaseManifestChangeLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ManifestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Platform = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    BeforeJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: true),
                    AfterJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppReleaseManifestChangeLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppReleaseManifestChangeLogs_AppReleaseManifests_ManifestId",
                        column: x => x.ManifestId,
                        principalTable: "AppReleaseManifests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppClientVersionStats_Channel_Platform_VersionCode_DayUtc",
                table: "AppClientVersionStats",
                columns: new[] { "Channel", "Platform", "VersionCode", "DayUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppReleaseManifestChangeLogs_Channel_Platform_ChangedAtUtc",
                table: "AppReleaseManifestChangeLogs",
                columns: new[] { "Channel", "Platform", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AppReleaseManifestChangeLogs_ManifestId",
                table: "AppReleaseManifestChangeLogs",
                column: "ManifestId");

            migrationBuilder.CreateIndex(
                name: "IX_AppReleaseManifests_Channel_Platform",
                table: "AppReleaseManifests",
                columns: new[] { "Channel", "Platform" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppClientVersionStats");

            migrationBuilder.DropTable(
                name: "AppReleaseManifestChangeLogs");

            migrationBuilder.DropTable(
                name: "AppReleaseManifests");
        }
    }
}
