using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FloorDrawings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Floors_TenantId_BuildingId_Number",
                table: "Floors",
                columns: new[] { "TenantId", "BuildingId", "Number" });

            migrationBuilder.CreateTable(
                name: "FloorLayouts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Floor = table.Column<int>(type: "int", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Width = table.Column<int>(type: "int", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FloorLayouts", x => x.Id);
                    table.UniqueConstraint("AK_FloorLayouts_TenantId_BuildingId_Id", x => new { x.TenantId, x.BuildingId, x.Id });
                    table.CheckConstraint("CK_FloorLayouts_Size", "[Width] > 0 AND [Height] > 0");
                    table.ForeignKey(
                        name: "FK_FloorLayouts_Floors_TenantId_BuildingId_Floor",
                        columns: x => new { x.TenantId, x.BuildingId, x.Floor },
                        principalTable: "Floors",
                        principalColumns: new[] { "TenantId", "BuildingId", "Number" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FloorLayouts_PlanFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalTable: "PlanFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FloorLayoutShapes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FloorLayoutId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Points = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FloorLayoutShapes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FloorLayoutShapes_FloorLayouts_TenantId_BuildingId_FloorLayoutId",
                        columns: x => new { x.TenantId, x.BuildingId, x.FloorLayoutId },
                        principalTable: "FloorLayouts",
                        principalColumns: new[] { "TenantId", "BuildingId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FloorLayoutShapes_Units_TenantId_BuildingId_UnitId",
                        columns: x => new { x.TenantId, x.BuildingId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "TenantId", "BuildingId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayouts_BuildingId_Floor",
                table: "FloorLayouts",
                columns: new[] { "BuildingId", "Floor" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayouts_TenantId_BuildingId_Floor",
                table: "FloorLayouts",
                columns: new[] { "TenantId", "BuildingId", "Floor" });

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayouts_TenantId_FileId",
                table: "FloorLayouts",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayoutShapes_FloorLayoutId_UnitId",
                table: "FloorLayoutShapes",
                columns: new[] { "FloorLayoutId", "UnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayoutShapes_TenantId_BuildingId_FloorLayoutId",
                table: "FloorLayoutShapes",
                columns: new[] { "TenantId", "BuildingId", "FloorLayoutId" });

            migrationBuilder.CreateIndex(
                name: "IX_FloorLayoutShapes_TenantId_BuildingId_UnitId",
                table: "FloorLayoutShapes",
                columns: new[] { "TenantId", "BuildingId", "UnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FloorLayoutShapes");

            migrationBuilder.DropTable(
                name: "FloorLayouts");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Floors_TenantId_BuildingId_Number",
                table: "Floors");
        }
    }
}
