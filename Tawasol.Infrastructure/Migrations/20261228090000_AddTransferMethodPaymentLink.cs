using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferMethodPaymentLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // رابط الدفع الاختياري على طريقة التحويل: الحكيم يدخّله
            // بنفسه من الإعدادات (لإنستاباي رابط ipn.eg الرسمي)،
            // والعمود nullable والصفوف الموجودة بتفضل null — مفيش
            // رابط بيتبذر ولا بيتبني من اليوزرنيم، والزرار في شيت
            // التبرع ما بيظهرش غير لما الرابط يتدخّل فعلاً.
            migrationBuilder.AddColumn<string>(
                name: "PaymentLink",
                table: "TransferMethods",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            // لقطة رابط الدفع على التبرع وقت الدفع، زي باقي لقطة
            // القناة. التبرعات القديمة بتفضل null: الرابط ما كانش
            // موجود وقتها، ومش بنعبّيه من بيانات الطريقة الحالية.
            migrationBuilder.AddColumn<string>(
                name: "TransferMethodPaymentLink",
                table: "Donations",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            // رابط الدفع في سجل تغييرات طرق التحويل، قبل وبعد، زي
            // باقي بيانات الطريقة. السطور القديمة بتفضل null.
            migrationBuilder.AddColumn<string>(
                name: "OldPaymentLink",
                table: "TransferMethodChangeLogs",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewPaymentLink",
                table: "TransferMethodChangeLogs",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentLink",
                table: "TransferMethods");

            migrationBuilder.DropColumn(
                name: "TransferMethodPaymentLink",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "OldPaymentLink",
                table: "TransferMethodChangeLogs");

            migrationBuilder.DropColumn(
                name: "NewPaymentLink",
                table: "TransferMethodChangeLogs");
        }
    }
}
