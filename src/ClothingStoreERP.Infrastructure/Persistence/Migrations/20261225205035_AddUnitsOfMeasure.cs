using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUnitsOfMeasure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BaseQuantity",
                table: "SalesReturnLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionFactorSnapshot",
                table: "SalesReturnLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "UnitNameSnapshot",
                table: "SalesReturnLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitOfMeasureId",
                table: "SalesReturnLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseQuantity",
                table: "SalesInvoiceLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionFactorSnapshot",
                table: "SalesInvoiceLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "UnitNameSnapshot",
                table: "SalesInvoiceLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitOfMeasureId",
                table: "SalesInvoiceLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseQuantity",
                table: "PurchaseReturnLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionFactorSnapshot",
                table: "PurchaseReturnLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "UnitNameSnapshot",
                table: "PurchaseReturnLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitOfMeasureId",
                table: "PurchaseReturnLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseAcceptedQuantity",
                table: "PurchaseInvoiceLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseQuantity",
                table: "PurchaseInvoiceLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionFactorSnapshot",
                table: "PurchaseInvoiceLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "UnitNameSnapshot",
                table: "PurchaseInvoiceLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitOfMeasureId",
                table: "PurchaseInvoiceLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UnitsOfMeasure",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Symbol = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    AllowFractions = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitsOfMeasure", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductVariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConversionFactor = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    SellingPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Barcode = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsBaseUnit = table.Column<bool>(type: "bit", nullable: false),
                    IsDefaultSalesUnit = table.Column<bool>(type: "bit", nullable: false),
                    IsDefaultPurchaseUnit = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantUnits", x => x.Id);
                    table.CheckConstraint("CK_ProductVariantUnits_BaseUnit_FactorOne", "[IsBaseUnit] = 0 OR [ConversionFactor] = 1");
                    table.CheckConstraint("CK_ProductVariantUnits_ConversionFactor_Positive", "[ConversionFactor] > 0");
                    table.CheckConstraint("CK_ProductVariantUnits_SellingPrice_NonNegative", "[SellingPrice] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductVariantUnits_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductVariantUnits_UnitsOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("UPDATE [SalesInvoiceLines] SET [BaseQuantity] = [Quantity] WHERE [BaseQuantity] = 0;");
            migrationBuilder.Sql("UPDATE [SalesReturnLines] SET [BaseQuantity] = [Quantity] WHERE [BaseQuantity] = 0;");
            migrationBuilder.Sql("UPDATE [PurchaseInvoiceLines] SET [BaseQuantity] = [Quantity], [BaseAcceptedQuantity] = [AcceptedQuantity] WHERE [BaseQuantity] = 0;");
            migrationBuilder.Sql("UPDATE [PurchaseReturnLines] SET [BaseQuantity] = [ReturnQuantity] WHERE [BaseQuantity] = 0;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturnLines_BaseQuantity_Positive",
                table: "SalesReturnLines",
                sql: "[BaseQuantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturnLines_ConversionFactor_Positive",
                table: "SalesReturnLines",
                sql: "[ConversionFactorSnapshot] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesInvoiceLines_BaseQuantity_Positive",
                table: "SalesInvoiceLines",
                sql: "[BaseQuantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesInvoiceLines_ConversionFactor_Positive",
                table: "SalesInvoiceLines",
                sql: "[ConversionFactorSnapshot] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturnLines_BaseQuantity_Positive",
                table: "PurchaseReturnLines",
                sql: "[BaseQuantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseReturnLines_ConversionFactor_Positive",
                table: "PurchaseReturnLines",
                sql: "[ConversionFactorSnapshot] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_BaseAcceptedQuantity_NonNegative",
                table: "PurchaseInvoiceLines",
                sql: "[BaseAcceptedQuantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_BaseQuantity_Positive",
                table: "PurchaseInvoiceLines",
                sql: "[BaseQuantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_ConversionFactor_Positive",
                table: "PurchaseInvoiceLines",
                sql: "[ConversionFactorSnapshot] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantUnits_Barcode",
                table: "ProductVariantUnits",
                column: "Barcode",
                unique: true,
                filter: "[Barcode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantUnits_ProductVariantId_UnitOfMeasureId",
                table: "ProductVariantUnits",
                columns: new[] { "ProductVariantId", "UnitOfMeasureId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantUnits_UnitOfMeasureId",
                table: "ProductVariantUnits",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_UnitsOfMeasure_NormalizedName",
                table: "UnitsOfMeasure",
                column: "NormalizedName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductVariantUnits");

            migrationBuilder.DropTable(
                name: "UnitsOfMeasure");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturnLines_BaseQuantity_Positive",
                table: "SalesReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturnLines_ConversionFactor_Positive",
                table: "SalesReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesInvoiceLines_BaseQuantity_Positive",
                table: "SalesInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesInvoiceLines_ConversionFactor_Positive",
                table: "SalesInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturnLines_BaseQuantity_Positive",
                table: "PurchaseReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseReturnLines_ConversionFactor_Positive",
                table: "PurchaseReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_BaseAcceptedQuantity_NonNegative",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_BaseQuantity_Positive",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_ConversionFactor_Positive",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "BaseQuantity",
                table: "SalesReturnLines");

            migrationBuilder.DropColumn(
                name: "ConversionFactorSnapshot",
                table: "SalesReturnLines");

            migrationBuilder.DropColumn(
                name: "UnitNameSnapshot",
                table: "SalesReturnLines");

            migrationBuilder.DropColumn(
                name: "UnitOfMeasureId",
                table: "SalesReturnLines");

            migrationBuilder.DropColumn(
                name: "BaseQuantity",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "ConversionFactorSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitNameSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitOfMeasureId",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "BaseQuantity",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "ConversionFactorSnapshot",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "UnitNameSnapshot",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "UnitOfMeasureId",
                table: "PurchaseReturnLines");

            migrationBuilder.DropColumn(
                name: "BaseAcceptedQuantity",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "BaseQuantity",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "ConversionFactorSnapshot",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitNameSnapshot",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitOfMeasureId",
                table: "PurchaseInvoiceLines");
        }
    }
}
