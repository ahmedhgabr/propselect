using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InquiryAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "InquiryAlerts",
                table: "Memberships",
                type: "bit",
                nullable: false,
                defaultValue: false);
            // As for new workspaces: somebody hears about the first inquiry without having to find the setting.
            migrationBuilder.Sql("UPDATE [Memberships] SET [InquiryAlerts] = 1 WHERE [Role] = N'Owner'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InquiryAlerts",
                table: "Memberships");
        }
    }
}
