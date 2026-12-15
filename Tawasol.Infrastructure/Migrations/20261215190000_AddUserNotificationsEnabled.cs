using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUserNotificationsEnabled : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الحسابات الموجودة بتاخد true: السويتش كان شكلي قبل كده،
            // فمحدش قفل الإشعارات فعليًا لحد ما يختار بنفسه بعد التوصيل.
            migrationBuilder.AddColumn<bool>(
                name: "NotificationsEnabled",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotificationsEnabled",
                table: "AspNetUsers");
        }
    }
}
