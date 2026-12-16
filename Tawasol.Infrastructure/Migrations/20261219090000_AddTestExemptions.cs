using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTestExemptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // استثناءات التجربة المعتمدة من الحكيم (أجهزة وحسابات
            // صاحب المنصة): بتعدّي حدود محاولات التبرع عشان التجربة
            // ما تتوقفش، وحدود باقي الناس زي ما هي. بصمة الجهاز
            // مهشّمة (SHA-256) ومفيش قيمة خام بتتخزن.
            migrationBuilder.CreateTable(
                name: "TestExemptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DeviceFingerprintHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestExemptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TestExemptions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // جهاز واحد وحساب واحد مرة واحدة: فهرس فريد مفلتر لأن
            // صفوف النوع التاني فيها null.
            migrationBuilder.CreateIndex(
                name: "IX_TestExemptions_DeviceFingerprintHash",
                table: "TestExemptions",
                column: "DeviceFingerprintHash",
                unique: true,
                filter: "[DeviceFingerprintHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TestExemptions_UserId",
                table: "TestExemptions",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            // مفتاح قواعد حد المحاولات المؤقت عند الحكيم، بيبدأ
            // شغال (true) وبيتوقف مؤقتاً وقت التجربة بس.
            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Description", "Group", "Type", "UpdatedAt", "UpdatedBy", "Value" },
                values: new object[]
                {
                    "rateLimiting.enabled",
                    "مؤقت: تشغيل/إيقاف قواعد حد المحاولات كلها وقت التجربة. الإيقاف مؤقت ولازم يرجع للتشغيل بعد التجربة.",
                    "operations",
                    "bool",
                    new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc),
                    null,
                    "true"
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AppSettings",
                keyColumn: "Key",
                keyValue: "rateLimiting.enabled");

            migrationBuilder.DropTable(name: "TestExemptions");
        }
    }
}
