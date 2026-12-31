using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MasterplanFilesAndDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Uploads did not exist before this version, so the only drawing is the development sample's static file.
            // SampleProject puts it back as a stored file. Any other row would make the new foreign key fail.
            migrationBuilder.Sql("""
                DELETE s FROM MasterplanShapes s JOIN Masterplans m ON m.Id = s.MasterplanId WHERE m.ImageUrl = '/samples/masterplan.svg';
                DELETE FROM Masterplans WHERE ImageUrl = '/samples/masterplan.svg';
                """);

            migrationBuilder.DropIndex(
                name: "IX_Masterplans_CurrentPerProject",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "Masterplans");

            migrationBuilder.AddColumn<Guid>(
                name: "FileId",
                table: "Masterplans",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAt",
                table: "Masterplans",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Masterplans",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Masterplans",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "PlanFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanFiles", x => x.Id);
                    table.UniqueConstraint("AK_PlanFiles_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PlanFiles_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MasterplanShapes_MasterplanId_BuildingId",
                table: "MasterplanShapes",
                columns: new[] { "MasterplanId", "BuildingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Masterplans_DraftPerProject",
                table: "Masterplans",
                column: "ProjectId",
                unique: true,
                filter: "[PublishedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Masterplans_TenantId_FileId",
                table: "Masterplans",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Masterplans_PlanFiles_TenantId_FileId",
                table: "Masterplans",
                columns: new[] { "TenantId", "FileId" },
                principalTable: "PlanFiles",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Masterplans_PlanFiles_TenantId_FileId",
                table: "Masterplans");

            migrationBuilder.DropTable(
                name: "PlanFiles");

            migrationBuilder.DropIndex(
                name: "IX_MasterplanShapes_MasterplanId_BuildingId",
                table: "MasterplanShapes");

            migrationBuilder.DropIndex(
                name: "IX_Masterplans_DraftPerProject",
                table: "Masterplans");

            migrationBuilder.DropIndex(
                name: "IX_Masterplans_TenantId_FileId",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "FileId",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "PublishedAt",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Masterplans");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Masterplans");

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "Masterplans",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "Masterplans",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Masterplans_CurrentPerProject",
                table: "Masterplans",
                column: "ProjectId",
                unique: true,
                filter: "[IsCurrent] = 1");
        }
    }
}
