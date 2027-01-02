using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WebsiteAndPreview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AllowedSites",
                table: "Projects",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Domain",
                table: "Projects",
                type: "varchar(253)",
                unicode: false,
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DomainCheckedAt",
                table: "Projects",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviewKey",
                table: "Projects",
                type: "varchar(40)",
                unicode: false,
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreviewOpenedAt",
                table: "Projects",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Projects_Domain",
                table: "Projects",
                column: "Domain",
                unique: true,
                filter: "[DomainCheckedAt] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Projects_Domain",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "AllowedSites",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Domain",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "DomainCheckedAt",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PreviewKey",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PreviewOpenedAt",
                table: "Projects");
        }
    }
}
