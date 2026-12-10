using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPledgeReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // وقت ما اتبعت تذكير الـ 24 ساعة، ووقت ما اتبعت التذكير الأخير قبل الإلغاء.
            // null = لسه مفيش تذكير، والعمودين بيمنعوا تكرار الإشعار مع كل تشغيل للجوب.
            migrationBuilder.AddColumn<DateTime>(
                name: "FinalReminderSentAt",
                table: "InKindDonations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReminderSentAt",
                table: "InKindDonations",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalReminderSentAt",
                table: "InKindDonations");

            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "InKindDonations");
        }
    }
}
