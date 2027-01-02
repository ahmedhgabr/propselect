using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnitSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeyHash",
                table: "UnitFeeds",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "UnitFeeds",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Url",
                table: "UnitFeeds",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_UnitFeeds_TenantId_Id",
                table: "UnitFeeds",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateTable(
                name: "UnitDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UnitDeliveries_UnitFeeds_TenantId_Id",
                        columns: x => new { x.TenantId, x.Id },
                        principalTable: "UnitFeeds",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UnitFeeds_KeyHash",
                table: "UnitFeeds",
                column: "KeyHash",
                unique: true,
                filter: "[KeyHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UnitDeliveries_TenantId_Id",
                table: "UnitDeliveries",
                columns: new[] { "TenantId", "Id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UnitDeliveries");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_UnitFeeds_TenantId_Id",
                table: "UnitFeeds");

            migrationBuilder.DropIndex(
                name: "IX_UnitFeeds_KeyHash",
                table: "UnitFeeds");

            migrationBuilder.DropColumn(
                name: "KeyHash",
                table: "UnitFeeds");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "UnitFeeds");

            migrationBuilder.DropColumn(
                name: "Url",
                table: "UnitFeeds");
        }
    }
}
