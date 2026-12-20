using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseInvoiceInitialPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "InitialPaidAmount",
                table: "PurchaseInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "InitialPaymentMethod",
                table: "PurchaseInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_InitialPaidAmount_NonNegative",
                table: "PurchaseInvoices",
                sql: "[InitialPaidAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_InitialPaidAmount_WithinTotal",
                table: "PurchaseInvoices",
                sql: "[InitialPaidAmount] <= [FinalTotal]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_InitialPaidAmount_NonNegative",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_InitialPaidAmount_WithinTotal",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "InitialPaidAmount",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "InitialPaymentMethod",
                table: "PurchaseInvoices");
        }
    }
}
