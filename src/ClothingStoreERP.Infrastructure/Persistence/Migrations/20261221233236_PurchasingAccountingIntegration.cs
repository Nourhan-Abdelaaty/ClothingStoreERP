using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchasingAccountingIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "GrossReturnAmount",
                table: "PurchaseReturnLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProratedDiscountAmount",
                table: "PurchaseReturnLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "SupplierRefunds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SupplierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PurchaseReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    RefundDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentMethod = table.Column<int>(type: "int", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierRefunds", x => x.Id);
                    table.CheckConstraint("CK_SupplierRefunds_Amount_Positive", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_SupplierRefunds_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierRefunds_PurchaseReturns_PurchaseReturnId",
                        column: x => x.PurchaseReturnId,
                        principalTable: "PurchaseReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierRefunds_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierCreditEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryType = table.Column<int>(type: "int", nullable: false),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PurchaseReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PurchaseInvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupplierRefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PerformedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierCreditEntries", x => x.Id);
                    table.CheckConstraint("CK_SupplierCreditEntries_Amount_Positive", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_SupplierCreditEntries_AspNetUsers_PerformedByUserId",
                        column: x => x.PerformedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierCreditEntries_PurchaseInvoices_PurchaseInvoiceId",
                        column: x => x.PurchaseInvoiceId,
                        principalTable: "PurchaseInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierCreditEntries_PurchaseReturns_PurchaseReturnId",
                        column: x => x.PurchaseReturnId,
                        principalTable: "PurchaseReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierCreditEntries_SupplierRefunds_SupplierRefundId",
                        column: x => x.SupplierRefundId,
                        principalTable: "SupplierRefunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierCreditEntries_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturnLines_GrossReturnAmount_NonNegative",
                table: "PurchaseReturnLines",
                sql: "[GrossReturnAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturnLines_ProratedDiscountAmount_NonNegative",
                table: "PurchaseReturnLines",
                sql: "[ProratedDiscountAmount] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierCreditEntries_PerformedByUserId",
                table: "SupplierCreditEntries",
                column: "PerformedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierCreditEntries_PurchaseInvoiceId",
                table: "SupplierCreditEntries",
                column: "PurchaseInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierCreditEntries_SupplierId_OccurredAtUtc",
                table: "SupplierCreditEntries",
                columns: new[] { "SupplierId", "OccurredAtUtc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "UX_SupplierCreditEntries_PurchaseReturnId_EntryType",
                table: "SupplierCreditEntries",
                columns: new[] { "PurchaseReturnId", "EntryType" },
                unique: true,
                filter: "[PurchaseReturnId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_SupplierCreditEntries_SupplierRefundId_EntryType",
                table: "SupplierCreditEntries",
                columns: new[] { "SupplierRefundId", "EntryType" },
                unique: true,
                filter: "[SupplierRefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierRefunds_CreatedByUserId",
                table: "SupplierRefunds",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierRefunds_PurchaseReturnId",
                table: "SupplierRefunds",
                column: "PurchaseReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierRefunds_RefundNumber",
                table: "SupplierRefunds",
                column: "RefundNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierRefunds_SupplierId_RefundDate",
                table: "SupplierRefunds",
                columns: new[] { "SupplierId", "RefundDate" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupplierCreditEntries");

            migrationBuilder.DropTable(
                name: "SupplierRefunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturnLines_GrossReturnAmount_NonNegative",
                table: "PurchaseReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturnLines_ProratedDiscountAmount_NonNegative",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "GrossReturnAmount",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "ProratedDiscountAmount",
                table: "PurchaseReturnLines");
        }
    }
}
