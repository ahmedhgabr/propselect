using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VisitsWaitingAndLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MapUrl",
                table: "Projects",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Nearby",
                table: "Projects",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateOnly>(
                name: "VisitDay",
                table: "Inquiries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisitTime",
                table: "Inquiries",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MapUrl",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Nearby",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "VisitDay",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "VisitTime",
                table: "Inquiries");
        }
    }
}
