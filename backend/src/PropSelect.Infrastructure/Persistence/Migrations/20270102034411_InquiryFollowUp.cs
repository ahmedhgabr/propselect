using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PropSelect.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InquiryFollowUp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "FollowUpOn",
                table: "Inquiries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "Inquiries",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerId",
                table: "Inquiries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Inquiries",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_OwnerId",
                table: "Inquiries",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Inquiries_AspNetUsers_OwnerId",
                table: "Inquiries",
                column: "OwnerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inquiries_AspNetUsers_OwnerId",
                table: "Inquiries");

            migrationBuilder.DropIndex(
                name: "IX_Inquiries_OwnerId",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "FollowUpOn",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Inquiries");
        }
    }
}
