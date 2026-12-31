using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FloorPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FloorPlanFileId",
                table: "UnitTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_UnitTypes_TenantId_FloorPlanFileId",
                table: "UnitTypes",
                columns: new[] { "TenantId", "FloorPlanFileId" });

            migrationBuilder.AddForeignKey(
                name: "FK_UnitTypes_PlanFiles_TenantId_FloorPlanFileId",
                table: "UnitTypes",
                columns: new[] { "TenantId", "FloorPlanFileId" },
                principalTable: "PlanFiles",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_UnitTypes_PlanFiles_TenantId_FloorPlanFileId",
                table: "UnitTypes");

            migrationBuilder.DropIndex(
                name: "IX_UnitTypes_TenantId_FloorPlanFileId",
                table: "UnitTypes");

            migrationBuilder.DropColumn(
                name: "FloorPlanFileId",
                table: "UnitTypes");
        }
    }
}
