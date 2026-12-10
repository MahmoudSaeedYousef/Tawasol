using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseAttachmentDefaultImage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الصورة الافتراضية اللي بتظهر للحالة من برا. كل المرفقات الموجودة
            // بتاخد false، والكارت بيرجع لأول صورة زي ما كان قبل كده لحد ما
            // الحكيم يختار صورة.
            migrationBuilder.AddColumn<bool>(
                name: "IsDefault",
                table: "CaseAttachment",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsDefault",
                table: "CaseAttachment");
        }
    }
}
