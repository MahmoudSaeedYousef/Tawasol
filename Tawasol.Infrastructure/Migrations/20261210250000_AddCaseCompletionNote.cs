using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseCompletionNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ملاحظة الإقفال اللي الحكيم بيكتبها في شاشة إقفال الحالة.
            // كل الحالات القديمة بتفضل null (مفيش ملاحظة).
            migrationBuilder.AddColumn<string>(
                name: "CompletionNote",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletionNote",
                table: "Cases");
        }
    }
}
