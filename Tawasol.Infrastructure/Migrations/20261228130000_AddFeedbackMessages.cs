using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // رسائل «شكوى أو اقتراح» (قرار محمود 2026-12-28):
            // استقبال بس لقائمة الحكيم، منفصلة عن بلاغات الحالات.
            // الرقم وكود متابعة التبرع اختياريين، والعنوان بيتخزن
            // هاشه بس لحد الإرسال ومش بيظهر في أي رد.
            migrationBuilder.CreateTable(
                name: "FeedbackMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ContactPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DonationTrackingCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StatusUpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StatusUpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IpHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeedbackMessages", x => x.Id);
                });

            // قائمة الحكيم وعدّاد الجديد بالحالة والأحدث، والفلترة
            // بالنوع، وحدود الإزعاج بهاش العنوان أو الرقم في نافذة
            migrationBuilder.CreateIndex(
                name: "IX_FeedbackMessages_Status_CreatedAt",
                table: "FeedbackMessages",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FeedbackMessages_Type_CreatedAt",
                table: "FeedbackMessages",
                columns: new[] { "Type", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FeedbackMessages_IpHash_CreatedAt",
                table: "FeedbackMessages",
                columns: new[] { "IpHash", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FeedbackMessages_ContactPhone_CreatedAt",
                table: "FeedbackMessages",
                columns: new[] { "ContactPhone", "CreatedAt" });

            // مفتاح الحكيم لقفل/فتح استقبال الشكاوى والاقتراحات،
            // بيبدأ مفتوح (true) وبيظهر في الإعدادات العامة باسم
            // feedbackEnabled عشان العملاء يخفوا المدخل لو اتقفل
            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Description", "Group", "Type", "UpdatedAt", "UpdatedBy", "Value" },
                values: new object[]
                {
                    "feedback.enabled",
                    "استقبال رسائل الشكاوى والاقتراحات: تشغيله بيفتح الإرسال للزائر والمستخدم، وإيقافه بيقفل الاستقبال وبيخفي المدخل.",
                    "operations",
                    "bool",
                    new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc),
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
                keyValue: "feedback.enabled");

            migrationBuilder.DropTable(name: "FeedbackMessages");
        }
    }
}
