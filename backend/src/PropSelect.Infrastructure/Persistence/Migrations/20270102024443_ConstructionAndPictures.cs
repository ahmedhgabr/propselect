using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConstructionAndPictures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId",
                table: "ProjectPhotos");

            migrationBuilder.AddColumn<string>(
                name: "Finishing",
                table: "Units",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BuildingId",
                table: "ProjectPhotos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProgress",
                table: "ProjectPhotos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "ProjectPhotos",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoteAr",
                table: "ProjectPhotos",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoteEn",
                table: "ProjectPhotos",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SpotId",
                table: "ProjectPhotos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TakenOn",
                table: "ProjectPhotos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitTypeId",
                table: "ProjectPhotos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeliveryQuarter",
                table: "Buildings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeliveryYear",
                table: "Buildings",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PhotoSpots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    X = table.Column<double>(type: "float", nullable: true),
                    Y = table.Column<double>(type: "float", nullable: true),
                    Direction = table.Column<int>(type: "int", nullable: true),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoSpots", x => x.Id);
                    table.UniqueConstraint("AK_PhotoSpots_TenantId_ProjectId_Id", x => new { x.TenantId, x.ProjectId, x.Id });
                    table.CheckConstraint("CK_PhotoSpots_Point", "([X] IS NULL AND [Y] IS NULL) OR ([X] BETWEEN 0 AND 1 AND [Y] BETWEEN 0 AND 1)");
                    table.ForeignKey(
                        name: "FK_PhotoSpots_Projects_TenantId_ProjectId",
                        columns: x => new { x.TenantId, x.ProjectId },
                        principalTable: "Projects",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_BuildingId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_SpotId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "SpotId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_UnitTypeId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "UnitTypeId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProjectPhotos_Real",
                table: "ProjectPhotos",
                sql: "([Kind] = 'Real' AND [TakenOn] IS NOT NULL) OR (([Kind] IS NULL OR [Kind] = 'Render') AND [TakenOn] IS NULL AND [IsProgress] = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Buildings_Delivery",
                table: "Buildings",
                sql: "([DeliveryYear] IS NULL AND [DeliveryQuarter] IS NULL) OR ([DeliveryYear] IS NOT NULL AND [DeliveryQuarter] BETWEEN 1 AND 4)");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectPhotos_Buildings_TenantId_ProjectId_BuildingId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "BuildingId" },
                principalTable: "Buildings",
                principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectPhotos_PhotoSpots_TenantId_ProjectId_SpotId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "SpotId" },
                principalTable: "PhotoSpots",
                principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectPhotos_UnitTypes_TenantId_ProjectId_UnitTypeId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId", "UnitTypeId" },
                principalTable: "UnitTypes",
                principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProjectPhotos_Buildings_TenantId_ProjectId_BuildingId",
                table: "ProjectPhotos");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectPhotos_PhotoSpots_TenantId_ProjectId_SpotId",
                table: "ProjectPhotos");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectPhotos_UnitTypes_TenantId_ProjectId_UnitTypeId",
                table: "ProjectPhotos");

            migrationBuilder.DropTable(
                name: "PhotoSpots");

            migrationBuilder.DropIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_BuildingId",
                table: "ProjectPhotos");

            migrationBuilder.DropIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_SpotId",
                table: "ProjectPhotos");

            migrationBuilder.DropIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId_UnitTypeId",
                table: "ProjectPhotos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProjectPhotos_Real",
                table: "ProjectPhotos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Buildings_Delivery",
                table: "Buildings");

            migrationBuilder.DropColumn(
                name: "Finishing",
                table: "Units");

            migrationBuilder.DropColumn(
                name: "BuildingId",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "IsProgress",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "NoteAr",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "NoteEn",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "SpotId",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "TakenOn",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "UnitTypeId",
                table: "ProjectPhotos");

            migrationBuilder.DropColumn(
                name: "DeliveryQuarter",
                table: "Buildings");

            migrationBuilder.DropColumn(
                name: "DeliveryYear",
                table: "Buildings");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPhotos_TenantId_ProjectId",
                table: "ProjectPhotos",
                columns: new[] { "TenantId", "ProjectId" });
        }
    }
}
