using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UseSampleSupportAndTransferNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // قبل الإطلاق: الرقم الشخصي اللي اتبذر بيه رقم واتساب الدعم
            // ورقم فودافون كاش بيتبدل برقم تجريبي واضح (0100 000 0000)،
            // بس لو القيمة الحالية هي القديمة بالحرف. أي رقم الحكيم
            // غيّره بنفسه من اللوحة يفضل زي ما هو. حالة تشغيل فودافون
            // كاش ما بتتلمسش، وسجل تغييرات طرق التحويل ولقطات أرقام
            // التبرعات القديمة ما بتتلمسش.
            migrationBuilder.Sql(@"UPDATE [AppSettings]
SET [Value] = N'201000000000',
    [UpdatedAt] = SYSUTCDATETIME(),
    [UpdatedBy] = NULL
WHERE [Key] = N'support.whatsappNumber'
  AND [Value] = N'201033187700';");

            migrationBuilder.Sql(@"UPDATE [AppSettings]
SET [Value] = N'01000000000',
    [UpdatedAt] = SYSUTCDATETIME(),
    [UpdatedBy] = NULL
WHERE [Key] = N'support.whatsappDisplay'
  AND [Value] = N'01033187700';");

            migrationBuilder.Sql(@"UPDATE [TransferMethods]
SET [Number] = N'01000000000',
    [UpdatedAt] = SYSUTCDATETIME(),
    [UpdatedBy] = NULL
WHERE [Kind] = N'VodafoneCash'
  AND [Number] = N'01033187700';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // الرجوع ما بيرجعش الرقم الشخصي: الرقم التجريبي يفضل،
            // والرقم الحقيقي بيتحط من لوحة الإدارة وقت الإطلاق.
        }
    }
}
