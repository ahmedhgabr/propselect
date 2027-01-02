using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InquiryUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Inquiries_TenantId_ProjectId_Id",
                table: "Inquiries",
                columns: new[] { "TenantId", "ProjectId", "Id" });

            migrationBuilder.CreateTable(
                name: "InquiryUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InquiryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InquiryUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InquiryUnits_Inquiries_TenantId_ProjectId_InquiryId",
                        columns: x => new { x.TenantId, x.ProjectId, x.InquiryId },
                        principalTable: "Inquiries",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InquiryUnits_Units_TenantId_ProjectId_UnitId",
                        columns: x => new { x.TenantId, x.ProjectId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InquiryUnits_InquiryId_UnitId",
                table: "InquiryUnits",
                columns: new[] { "InquiryId", "UnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InquiryUnits_TenantId_ProjectId_InquiryId",
                table: "InquiryUnits",
                columns: new[] { "TenantId", "ProjectId", "InquiryId" });

            migrationBuilder.CreateIndex(
                name: "IX_InquiryUnits_TenantId_ProjectId_UnitId",
                table: "InquiryUnits",
                columns: new[] { "TenantId", "ProjectId", "UnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InquiryUnits");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Inquiries_TenantId_ProjectId_Id",
                table: "Inquiries");
        }
    }
}
