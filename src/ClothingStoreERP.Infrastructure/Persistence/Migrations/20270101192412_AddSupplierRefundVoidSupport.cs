using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierRefundVoidSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "SupplierRefunds",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                table: "SupplierRefunds",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VoidedAtUtc",
                table: "SupplierRefunds",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidedByUserId",
                table: "SupplierRefunds",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierRefunds_VoidedByUserId",
                table: "SupplierRefunds",
                column: "VoidedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_SupplierRefunds_AspNetUsers_VoidedByUserId",
                table: "SupplierRefunds",
                column: "VoidedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SupplierRefunds_AspNetUsers_VoidedByUserId",
                table: "SupplierRefunds");

            migrationBuilder.DropIndex(
                name: "IX_SupplierRefunds_VoidedByUserId",
                table: "SupplierRefunds");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "SupplierRefunds");

            migrationBuilder.DropColumn(
                name: "VoidReason",
                table: "SupplierRefunds");

            migrationBuilder.DropColumn(
                name: "VoidedAtUtc",
                table: "SupplierRefunds");

            migrationBuilder.DropColumn(
                name: "VoidedByUserId",
                table: "SupplierRefunds");
        }
    }
}
