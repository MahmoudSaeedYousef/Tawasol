using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseAttachmentSortOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ترتيب صور الحالة: 0 = الأول. كل المرفقات الموجودة بتاخد 0،
            // فترتيبها الحالي (ترتيب الإدخال) بيفضل زي ما هو لحد ما الحكيم يرتبها.
            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "CaseAttachment",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "CaseAttachment");
        }
    }
}
