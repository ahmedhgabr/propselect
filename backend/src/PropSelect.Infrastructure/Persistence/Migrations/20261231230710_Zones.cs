using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Zones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ZoneWordAr",
                table: "Projects",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ZoneWordEn",
                table: "Projects",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Zone",
                table: "Buildings",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MasterplanBorders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MasterplanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Zone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Points = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MasterplanBorders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MasterplanBorders_Masterplans_TenantId_ProjectId_MasterplanId",
                        columns: x => new { x.TenantId, x.ProjectId, x.MasterplanId },
                        principalTable: "Masterplans",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MasterplanBorders_MasterplanId_Zone",
                table: "MasterplanBorders",
                columns: new[] { "MasterplanId", "Zone" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MasterplanBorders_TenantId_ProjectId_MasterplanId",
                table: "MasterplanBorders",
                columns: new[] { "TenantId", "ProjectId", "MasterplanId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MasterplanBorders");

            migrationBuilder.DropColumn(
                name: "ZoneWordAr",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "ZoneWordEn",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Zone",
                table: "Buildings");
        }
    }
}
