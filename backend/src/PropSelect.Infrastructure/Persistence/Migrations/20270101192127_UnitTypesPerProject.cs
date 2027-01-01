using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnitTypesPerProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Units_Buildings_TenantId_BuildingId",
                table: "Units");

            migrationBuilder.DropForeignKey(
                name: "FK_Units_UnitTypes_TenantId_UnitTypeId",
                table: "Units");

            migrationBuilder.DropForeignKey(
                name: "FK_UnitTypes_Tenants_TenantId",
                table: "UnitTypes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_UnitTypes_TenantId_Id",
                table: "UnitTypes");

            migrationBuilder.DropIndex(
                name: "IX_Units_TenantId_UnitTypeId",
                table: "Units");

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "UnitTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Rooms",
                table: "UnitTypes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "Units",
                type: "uniqueidentifier",
                nullable: true);

            // Types used to be shared by a company's projects. Each project that uses one gets its own, with the same
            // floor plan; the first keeps the original. Types that no unit uses go to the company's oldest project
            // (IDs grow with time). Without any project there is nowhere to keep them.
            migrationBuilder.Sql("""
                UPDATE u SET ProjectId = b.ProjectId FROM Units u JOIN Buildings b ON b.Id = u.BuildingId;

                SELECT x.UnitTypeId AS OldId, x.ProjectId, NEWID() AS NewId, ROW_NUMBER() OVER (PARTITION BY x.UnitTypeId ORDER BY x.ProjectId) AS Place
                INTO #Uses FROM (SELECT DISTINCT UnitTypeId, ProjectId FROM Units) x;

                UPDATE t SET ProjectId = x.ProjectId FROM UnitTypes t JOIN #Uses x ON x.OldId = t.Id AND x.Place = 1;

                INSERT UnitTypes (Id, TenantId, ProjectId, NameEn, NameAr, FloorPlanUrl, FloorPlanFileId, Rooms)
                SELECT x.NewId, t.TenantId, x.ProjectId, t.NameEn, t.NameAr, t.FloorPlanUrl, t.FloorPlanFileId, t.Rooms
                FROM UnitTypes t JOIN #Uses x ON x.OldId = t.Id AND x.Place > 1;

                UPDATE u SET UnitTypeId = x.NewId FROM Units u JOIN #Uses x ON x.OldId = u.UnitTypeId AND x.ProjectId = u.ProjectId AND x.Place > 1;

                UPDATE t SET ProjectId = (SELECT TOP 1 p.Id FROM Projects p WHERE p.TenantId = t.TenantId ORDER BY p.Id) FROM UnitTypes t WHERE t.ProjectId IS NULL;

                DELETE UnitTypes WHERE ProjectId IS NULL;
                DROP TABLE #Uses;
                """);

            migrationBuilder.AlterColumn<Guid>(name: "ProjectId", table: "UnitTypes", type: "uniqueidentifier", nullable: false, oldClrType: typeof(Guid), oldType: "uniqueidentifier", oldNullable: true);
            migrationBuilder.AlterColumn<Guid>(name: "ProjectId", table: "Units", type: "uniqueidentifier", nullable: false, oldClrType: typeof(Guid), oldType: "uniqueidentifier", oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_UnitTypes_TenantId_ProjectId_Id",
                table: "UnitTypes",
                columns: new[] { "TenantId", "ProjectId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Units_TenantId_ProjectId_BuildingId",
                table: "Units",
                columns: new[] { "TenantId", "ProjectId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_Units_TenantId_ProjectId_UnitTypeId",
                table: "Units",
                columns: new[] { "TenantId", "ProjectId", "UnitTypeId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Units_Buildings_TenantId_ProjectId_BuildingId",
                table: "Units",
                columns: new[] { "TenantId", "ProjectId", "BuildingId" },
                principalTable: "Buildings",
                principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Units_UnitTypes_TenantId_ProjectId_UnitTypeId",
                table: "Units",
                columns: new[] { "TenantId", "ProjectId", "UnitTypeId" },
                principalTable: "UnitTypes",
                principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UnitTypes_Projects_TenantId_ProjectId",
                table: "UnitTypes",
                columns: new[] { "TenantId", "ProjectId" },
                principalTable: "Projects",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Units_Buildings_TenantId_ProjectId_BuildingId",
                table: "Units");

            migrationBuilder.DropForeignKey(
                name: "FK_Units_UnitTypes_TenantId_ProjectId_UnitTypeId",
                table: "Units");

            migrationBuilder.DropForeignKey(
                name: "FK_UnitTypes_Projects_TenantId_ProjectId",
                table: "UnitTypes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_UnitTypes_TenantId_ProjectId_Id",
                table: "UnitTypes");

            migrationBuilder.DropIndex(
                name: "IX_Units_TenantId_ProjectId_BuildingId",
                table: "Units");

            migrationBuilder.DropIndex(
                name: "IX_Units_TenantId_ProjectId_UnitTypeId",
                table: "Units");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "UnitTypes");

            migrationBuilder.DropColumn(
                name: "Rooms",
                table: "UnitTypes");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "Units");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_UnitTypes_TenantId_Id",
                table: "UnitTypes",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Units_TenantId_UnitTypeId",
                table: "Units",
                columns: new[] { "TenantId", "UnitTypeId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Units_Buildings_TenantId_BuildingId",
                table: "Units",
                columns: new[] { "TenantId", "BuildingId" },
                principalTable: "Buildings",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Units_UnitTypes_TenantId_UnitTypeId",
                table: "Units",
                columns: new[] { "TenantId", "UnitTypeId" },
                principalTable: "UnitTypes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UnitTypes_Tenants_TenantId",
                table: "UnitTypes",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
