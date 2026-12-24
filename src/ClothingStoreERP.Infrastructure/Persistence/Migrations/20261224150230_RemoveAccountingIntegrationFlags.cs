using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveAccountingIntegrationFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsInventoryIntegrationActive",
                table: "AccountingSettings");

            migrationBuilder.DropColumn(
                name: "IsPurchasingIntegrationActive",
                table: "AccountingSettings");

            migrationBuilder.DropColumn(
                name: "IsSalesIntegrationActive",
                table: "AccountingSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInventoryIntegrationActive",
                table: "AccountingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsPurchasingIntegrationActive",
                table: "AccountingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSalesIntegrationActive",
                table: "AccountingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }
    }
}
