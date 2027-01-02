using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BrokerAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Memberships_TenantId_UserId",
                table: "Memberships");

            migrationBuilder.AddColumn<Guid>(
                name: "BrokerId",
                table: "SourceLinks",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BrokerId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhatsApp",
                table: "Memberships",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grants",
                table: "Invitations",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "SharedWithBroker",
                table: "Inquiries",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Memberships_TenantId_UserId",
                table: "Memberships",
                columns: new[] { "TenantId", "UserId" });

            migrationBuilder.CreateTable(
                name: "BrokerAccesses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BrokerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeePlan = table.Column<bool>(type: "bit", nullable: false),
                    SeePrices = table.Column<bool>(type: "bit", nullable: false),
                    ShareLink = table.Column<bool>(type: "bit", nullable: false),
                    AskReservations = table.Column<bool>(type: "bit", nullable: false),
                    SeeBuyers = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BrokerAccesses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BrokerAccesses_Memberships_TenantId_BrokerId",
                        columns: x => new { x.TenantId, x.BrokerId },
                        principalTable: "Memberships",
                        principalColumns: new[] { "TenantId", "UserId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BrokerAccesses_Projects_TenantId_ProjectId",
                        columns: x => new { x.TenantId, x.ProjectId },
                        principalTable: "Projects",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReservationAsks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BrokerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Answer = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationAsks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReservationAsks_Memberships_TenantId_BrokerId",
                        columns: x => new { x.TenantId, x.BrokerId },
                        principalTable: "Memberships",
                        principalColumns: new[] { "TenantId", "UserId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReservationAsks_Units_TenantId_ProjectId_UnitId",
                        columns: x => new { x.TenantId, x.ProjectId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "TenantId", "ProjectId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SourceLinks_BrokerId",
                table: "SourceLinks",
                column: "BrokerId");

            migrationBuilder.CreateIndex(
                name: "IX_SourceLinks_ProjectId_BrokerId",
                table: "SourceLinks",
                columns: new[] { "ProjectId", "BrokerId" },
                unique: true,
                filter: "[BrokerId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_BrokerId",
                table: "Reservations",
                column: "BrokerId");

            migrationBuilder.CreateIndex(
                name: "IX_BrokerAccesses_ProjectId_BrokerId",
                table: "BrokerAccesses",
                columns: new[] { "ProjectId", "BrokerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BrokerAccesses_TenantId_BrokerId",
                table: "BrokerAccesses",
                columns: new[] { "TenantId", "BrokerId" });

            migrationBuilder.CreateIndex(
                name: "IX_BrokerAccesses_TenantId_ProjectId",
                table: "BrokerAccesses",
                columns: new[] { "TenantId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationAsks_TenantId_BrokerId",
                table: "ReservationAsks",
                columns: new[] { "TenantId", "BrokerId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationAsks_TenantId_ProjectId_UnitId",
                table: "ReservationAsks",
                columns: new[] { "TenantId", "ProjectId", "UnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationAsks_UnitId_BrokerId",
                table: "ReservationAsks",
                columns: new[] { "UnitId", "BrokerId" },
                unique: true,
                filter: "[Answer] = 'Waiting'");

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_AspNetUsers_BrokerId",
                table: "Reservations",
                column: "BrokerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SourceLinks_AspNetUsers_BrokerId",
                table: "SourceLinks",
                column: "BrokerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_AspNetUsers_BrokerId",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_SourceLinks_AspNetUsers_BrokerId",
                table: "SourceLinks");

            migrationBuilder.DropTable(
                name: "BrokerAccesses");

            migrationBuilder.DropTable(
                name: "ReservationAsks");

            migrationBuilder.DropIndex(
                name: "IX_SourceLinks_BrokerId",
                table: "SourceLinks");

            migrationBuilder.DropIndex(
                name: "IX_SourceLinks_ProjectId_BrokerId",
                table: "SourceLinks");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_BrokerId",
                table: "Reservations");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Memberships_TenantId_UserId",
                table: "Memberships");

            migrationBuilder.DropColumn(
                name: "BrokerId",
                table: "SourceLinks");

            migrationBuilder.DropColumn(
                name: "BrokerId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "WhatsApp",
                table: "Memberships");

            migrationBuilder.DropColumn(
                name: "Grants",
                table: "Invitations");

            migrationBuilder.DropColumn(
                name: "SharedWithBroker",
                table: "Inquiries");

            migrationBuilder.CreateIndex(
                name: "IX_Memberships_TenantId_UserId",
                table: "Memberships",
                columns: new[] { "TenantId", "UserId" },
                unique: true);
        }
    }
}
