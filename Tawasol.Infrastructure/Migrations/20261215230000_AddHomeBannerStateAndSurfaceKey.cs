using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHomeBannerStateAndSurfaceKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // مفتاح سطح البانر على الإشعار: نفس الحدث في البانر
            // والشريط وبادج الجرس بهوية واحدة، فالموبايل يقمع
            // التكرار لنفس الحدث بس وما يكتمش حدث مختلف.
            migrationBuilder.AddColumn<string>(
                name: "SurfaceKey", table: "Notifications", type: "nvarchar(160)",
                maxLength: 160, nullable: true);

            // حالة بانر الرئيسية على الحساب: «اتشاف» والإغلاق
            // والتأجيل بيتزامنوا بين أجهزة نفس الحساب، وحالة
            // واحدة لكل حدث بانر على الحساب بقيد فريد.
            migrationBuilder.CreateTable(
                name: "HomeBannerStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    SnoozedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeBannerStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HomeBannerStates_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeBannerStates_UserId_EventKey",
                table: "HomeBannerStates",
                columns: new[] { "UserId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_SurfaceKey",
                table: "Notifications",
                columns: new[] { "UserId", "SurfaceKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "HomeBannerStates");
            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_SurfaceKey", table: "Notifications");
            migrationBuilder.DropColumn(name: "SurfaceKey", table: "Notifications");
        }
    }
}
