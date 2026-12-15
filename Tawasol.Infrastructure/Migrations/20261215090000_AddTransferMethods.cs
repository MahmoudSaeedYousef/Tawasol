using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferMethods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // طرق التحويل اللي بتظهر للمتبرع في «كيف يعمل واصل». الرقم والاسم
            // والترتيب ومفتاح التشغيل كلهم في الداتابيز، فالتغيير مش محتاج ديبلوي.
            migrationBuilder.CreateTable(
                name: "TransferMethods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Number = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RecipientName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransferMethods", x => x.Id);
                });

            // استعلام الصفحة العامة: المفعّل بس بترتيب العرض
            migrationBuilder.CreateIndex(
                name: "IX_TransferMethods_IsEnabled_DisplayOrder",
                table: "TransferMethods",
                columns: new[] { "IsEnabled", "DisplayOrder" });

            // البذر: نفس القيمة اللي كانت مكتوبة في التطبيق، عشان الصفحة ما تفرغش
            // لحظة النشر. اسم المستلم فاضي لأن مفيش اسم حساب تبرعات في الكونفيج
            // لحد دلوقتي — بيتكتب من لوحة الإدارة.
            migrationBuilder.InsertData(
                table: "TransferMethods",
                columns: new[] { "Id", "Kind", "Number", "RecipientName", "IsEnabled", "DisplayOrder", "UpdatedAt", "UpdatedBy" },
                values: new object[]
                {
                    new Guid("7f3a1c2e-9b4d-4f1a-8e2c-5d6b7a8c9e01"),
                    "VodafoneCash",
                    "01033187700",
                    null,
                    true,
                    1,
                    new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc),
                    null
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TransferMethods");
        }
    }
}
