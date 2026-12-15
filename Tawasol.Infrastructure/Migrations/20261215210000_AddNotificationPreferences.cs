using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الحسابات الموجودة بتاخد الافتراضيات: كل التصنيفات
            // مفعلة، هدوء 12 بالليل ل8 الصبح، وفوري. محدش بيتصمت
            // ولا بيتحول لملخص إلا باختياره بنفسه.
            migrationBuilder.AddColumn<bool>(
                name: "NotificationPersonalEnabled",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotificationRemindersEnabled",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotificationReviewQueueEnabled",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotificationGeneralEnabled",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "NotificationQuietStartHour",
                table: "AspNetUsers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "NotificationQuietEndHour",
                table: "AspNetUsers",
                type: "int",
                nullable: false,
                defaultValue: 8);

            migrationBuilder.AddColumn<int>(
                name: "NotificationDeliveryMode",
                table: "AspNetUsers",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotificationPersonalEnabled",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationRemindersEnabled",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationReviewQueueEnabled",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationGeneralEnabled",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationQuietStartHour",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationQuietEndHour",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotificationDeliveryMode",
                table: "AspNetUsers");
        }
    }
}
