using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseAttachmentOriginals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الصورة الأصلية قبل الطمس: بتتحفظ مرة واحدة للمرفق، ومسارها
            // بيقراه الحكيم بس من endpoint مخصص. كل المرفقات القديمة بتفضل
            // بقيم null (مفيش أصل محفوظ ليها).
            migrationBuilder.AddColumn<string>(
                name: "OriginalFilePath",
                table: "CaseAttachment",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalFileName",
                table: "CaseAttachment",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalFileType",
                table: "CaseAttachment",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OriginalFilePath",
                table: "CaseAttachment");

            migrationBuilder.DropColumn(
                name: "OriginalFileName",
                table: "CaseAttachment");

            migrationBuilder.DropColumn(
                name: "OriginalFileType",
                table: "CaseAttachment");
        }
    }
}
