using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationOutboxDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الـoutbox: صف الإشعار بيحمل نص الـpush الآمن لشاشة
            // القفل وآخر نتيجة تسليم، وسجل المحاولات بيحفظ كل
            // محاولة بنتيجتها وسببها للقياس والتشخيص.
            migrationBuilder.AddColumn<string>(
                name: "PushTitle", table: "Notifications", type: "nvarchar(200)",
                maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "PushBody", table: "Notifications", type: "nvarchar(max)",
                nullable: true);
            migrationBuilder.AddColumn<int>(
                name: "PushAttemptCount", table: "Notifications", type: "int",
                nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTime>(
                name: "LastPushAttemptAtUtc", table: "Notifications", type: "datetime2",
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "LastPushErrorCode", table: "Notifications", type: "nvarchar(64)",
                maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "LastPushError", table: "Notifications", type: "nvarchar(500)",
                maxLength: 500, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "PushProviderMessageId", table: "Notifications", type: "nvarchar(200)",
                maxLength: 200, nullable: true);

            migrationBuilder.CreateTable(
                name: "NotificationDeliveryAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptNumber = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ProviderMessageId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AttemptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextRetryAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDeliveryAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationDeliveryAttempts_Notifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveryAttempts_NotificationId_AttemptNumber",
                table: "NotificationDeliveryAttempts",
                columns: new[] { "NotificationId", "AttemptNumber" });
            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveryAttempts_UserId_AttemptedAtUtc",
                table: "NotificationDeliveryAttempts",
                columns: new[] { "UserId", "AttemptedAtUtc" });
            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveryAttempts_Outcome_AttemptedAtUtc",
                table: "NotificationDeliveryAttempts",
                columns: new[] { "Outcome", "AttemptedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "NotificationDeliveryAttempts");
            migrationBuilder.DropColumn(name: "PushTitle", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushBody", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushAttemptCount", table: "Notifications");
            migrationBuilder.DropColumn(name: "LastPushAttemptAtUtc", table: "Notifications");
            migrationBuilder.DropColumn(name: "LastPushErrorCode", table: "Notifications");
            migrationBuilder.DropColumn(name: "LastPushError", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushProviderMessageId", table: "Notifications");
        }
    }
}
