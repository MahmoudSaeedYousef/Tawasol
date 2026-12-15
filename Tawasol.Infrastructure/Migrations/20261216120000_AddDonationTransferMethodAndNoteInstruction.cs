using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationTransferMethodAndNoteInstruction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // كلمة/تعليمة الملاحظة الاختيارية في طريقة التحويل
            migrationBuilder.AddColumn<string>(
                name: "NoteInstruction",
                table: "TransferMethods",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            // معرّف إنستاباي ممكن يكون يوزرنيم/IPA أطول من رقم موبايل
            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "TransferMethods",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(32)",
                oldMaxLength: 32);

            // قناة الدفع المختارة قبل التحويل: اختيارية (التبرعات القديمة
            // والعملاء القدام من غير اختيار)، والنوع snapshot وقت التبرع
            migrationBuilder.AddColumn<Guid>(
                name: "TransferMethodId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferMethodKind",
                table: "Donations",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Donations_TransferMethodId",
                table: "Donations",
                column: "TransferMethodId");

            migrationBuilder.AddForeignKey(
                name: "FK_Donations_TransferMethods_TransferMethodId",
                table: "Donations",
                column: "TransferMethodId",
                principalTable: "TransferMethods",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Donations_TransferMethods_TransferMethodId",
                table: "Donations");

            migrationBuilder.DropIndex(
                name: "IX_Donations_TransferMethodId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TransferMethodId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TransferMethodKind",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "NoteInstruction",
                table: "TransferMethods");

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "TransferMethods",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64);
        }
    }
}
