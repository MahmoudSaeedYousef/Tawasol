using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSmartNotificationDecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // قرار محرك الإشعارات على صف الإشعار نفسه. الصفوف القديمة
            // PushState=0 (NotPlanned) فما بتتبعتش ولا بتتجدول،
            // والسقف بيتحسب على Sent بس فالصامت برا الحساب.
            migrationBuilder.AddColumn<string>(
                name: "Type", table: "Notifications", type: "nvarchar(64)",
                maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<int>(
                name: "Priority", table: "Notifications", type: "int",
                nullable: false, defaultValue: 3);
            migrationBuilder.AddColumn<int>(
                name: "RecipientRelation", table: "Notifications", type: "int",
                nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(
                name: "PushState", table: "Notifications", type: "int",
                nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTime>(
                name: "PushScheduledForUtc", table: "Notifications", type: "datetime2",
                nullable: true);
            migrationBuilder.AddColumn<DateTime>(
                name: "PushSentAtUtc", table: "Notifications", type: "datetime2",
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "GroupKey", table: "Notifications", type: "nvarchar(160)",
                maxLength: 160, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "EventKey", table: "Notifications", type: "nvarchar(160)",
                maxLength: 160, nullable: true);
            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAtUtc", table: "Notifications", type: "datetime2",
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "DecisionReason", table: "Notifications", type: "nvarchar(64)",
                maxLength: 64, nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PushState_PushScheduledForUtc",
                table: "Notifications",
                columns: new[] { "PushState", "PushScheduledForUtc" });
            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_EventKey",
                table: "Notifications",
                columns: new[] { "UserId", "EventKey" });
            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_GroupKey",
                table: "Notifications",
                columns: new[] { "UserId", "GroupKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notifications_PushState_PushScheduledForUtc", table: "Notifications");
            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_EventKey", table: "Notifications");
            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_GroupKey", table: "Notifications");
            migrationBuilder.DropColumn(name: "Type", table: "Notifications");
            migrationBuilder.DropColumn(name: "Priority", table: "Notifications");
            migrationBuilder.DropColumn(name: "RecipientRelation", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushState", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushScheduledForUtc", table: "Notifications");
            migrationBuilder.DropColumn(name: "PushSentAtUtc", table: "Notifications");
            migrationBuilder.DropColumn(name: "GroupKey", table: "Notifications");
            migrationBuilder.DropColumn(name: "EventKey", table: "Notifications");
            migrationBuilder.DropColumn(name: "ExpiresAtUtc", table: "Notifications");
            migrationBuilder.DropColumn(name: "DecisionReason", table: "Notifications");
        }
    }
}
