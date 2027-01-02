using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentPlanPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentPlans_TenantId_ProjectId",
                table: "PaymentPlans");

            migrationBuilder.AddColumn<bool>(
                name: "HasOwnPrices",
                table: "PaymentPlans",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Units_TenantId_ProjectId_Id",
                table: "Units",
                columns: new[] { "TenantId", "ProjectId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PaymentPlans_TenantId_ProjectId_Id",
                table: "PaymentPlans",
                columns: new[] { "TenantId", "ProjectId", "Id" });

            migrationBuilder.CreateTable(
                name: "PaymentPlanPrices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentPlanPrices", x => x.Id);
                    table.CheckConstraint("CK_PaymentPlanPrices_Price", "[Price] > 0");
                    table.ForeignKey(
                        name: "FK_PaymentPlanPrices_PaymentPlans_TenantId_ProjectId_PaymentPlanId",
                        columns: x => new { x.TenantId, x.ProjectId, x.PaymentPlanId },
                        principalTable: "PaymentPlans",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PaymentPlanPrices_Units_TenantId_ProjectId_UnitId",
                        columns: x => new { x.TenantId, x.ProjectId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentPlanPrices_TenantId_ProjectId_PaymentPlanId",
                table: "PaymentPlanPrices",
                columns: new[] { "TenantId", "ProjectId", "PaymentPlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentPlanPrices_TenantId_ProjectId_UnitId",
                table: "PaymentPlanPrices",
                columns: new[] { "TenantId", "ProjectId", "UnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentPlanPrices_UnitId_PaymentPlanId",
                table: "PaymentPlanPrices",
                columns: new[] { "UnitId", "PaymentPlanId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentPlanPrices");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Units_TenantId_ProjectId_Id",
                table: "Units");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PaymentPlans_TenantId_ProjectId_Id",
                table: "PaymentPlans");

            migrationBuilder.DropColumn(
                name: "HasOwnPrices",
                table: "PaymentPlans");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentPlans_TenantId_ProjectId",
                table: "PaymentPlans",
                columns: new[] { "TenantId", "ProjectId" });
        }
    }
}
