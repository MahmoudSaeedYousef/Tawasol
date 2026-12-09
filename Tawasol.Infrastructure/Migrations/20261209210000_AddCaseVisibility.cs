using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // اللي يظهر للناس: الحجب افتراضيًا مقفول، فكل الحالات القديمة والجديدة
            // بتظهر زي ما هي لحد ما الحكيم يفعّل الحجب.
            migrationBuilder.AddColumn<bool>(
                name: "HideContact",
                table: "Cases",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HideName",
                table: "Cases",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HideContact",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "HideName",
                table: "Cases");
        }
    }
}
