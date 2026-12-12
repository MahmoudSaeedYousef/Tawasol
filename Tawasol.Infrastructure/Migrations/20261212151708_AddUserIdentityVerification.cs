using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUserIdentityVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdentityImageContentType",
                table: "AspNetUsers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdentityImageUrl",
                table: "AspNetUsers",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdentityRejectedReason",
                table: "AspNetUsers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "IdentityReviewedAt",
                table: "AspNetUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "IdentityReviewedBy",
                table: "AspNetUsers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdentityStatus",
                table: "AspNetUsers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotSubmitted");

            migrationBuilder.AddColumn<DateTime>(
                name: "IdentitySubmittedAt",
                table: "AspNetUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_IdentityStatus",
                table: "AspNetUsers",
                column: "IdentityStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_IdentityStatus",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityImageContentType",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityImageUrl",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityRejectedReason",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityReviewedAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityReviewedBy",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentityStatus",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IdentitySubmittedAt",
                table: "AspNetUsers");
        }
    }
}
