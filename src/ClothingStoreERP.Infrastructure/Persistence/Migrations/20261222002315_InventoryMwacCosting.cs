using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventoryMwacCosting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TotalValue",
                table: "StocktakeLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdjustmentCategory",
                table: "StockMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalCost",
                table: "StockMovements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCostSnapshot",
                table: "StockMovements",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValueBalanceAfter",
                table: "StockMovements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RemainingValue",
                table: "StockBalances",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ReversedCogsAmount",
                table: "SalesReturnLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CogsAmount",
                table: "SalesInvoiceLines",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StocktakeLines_TotalValue_NonNegative",
                table: "StocktakeLines",
                sql: "[TotalValue] IS NULL OR [TotalValue] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_TotalCost_NonNegative",
                table: "StockMovements",
                sql: "[TotalCost] IS NULL OR [TotalCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_UnitCostSnapshot_NonNegative",
                table: "StockMovements",
                sql: "[UnitCostSnapshot] IS NULL OR [UnitCostSnapshot] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_ValueBalanceAfter_NonNegative",
                table: "StockMovements",
                sql: "[ValueBalanceAfter] IS NULL OR [ValueBalanceAfter] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockBalances_RemainingValue_NonNegative",
                table: "StockBalances",
                sql: "[RemainingValue] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockBalances_ZeroQuantity_ZeroValue",
                table: "StockBalances",
                sql: "[QuantityOnHand] > 0 OR [RemainingValue] = 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturnLines_ReversedCogsAmount_NonNegative",
                table: "SalesReturnLines",
                sql: "[ReversedCogsAmount] IS NULL OR [ReversedCogsAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesInvoiceLines_CogsAmount_NonNegative",
                table: "SalesInvoiceLines",
                sql: "[CogsAmount] IS NULL OR [CogsAmount] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StocktakeLines_TotalValue_NonNegative",
                table: "StocktakeLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_TotalCost_NonNegative",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_UnitCostSnapshot_NonNegative",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_ValueBalanceAfter_NonNegative",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockBalances_RemainingValue_NonNegative",
                table: "StockBalances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockBalances_ZeroQuantity_ZeroValue",
                table: "StockBalances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturnLines_ReversedCogsAmount_NonNegative",
                table: "SalesReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesInvoiceLines_CogsAmount_NonNegative",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "TotalValue",
                table: "StocktakeLines");

            migrationBuilder.DropColumn(
                name: "AdjustmentCategory",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "TotalCost",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "UnitCostSnapshot",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "ValueBalanceAfter",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "RemainingValue",
                table: "StockBalances");

            migrationBuilder.DropColumn(
                name: "ReversedCogsAmount",
                table: "SalesReturnLines");

            migrationBuilder.DropColumn(
                name: "CogsAmount",
                table: "SalesInvoiceLines");
        }
    }
}
