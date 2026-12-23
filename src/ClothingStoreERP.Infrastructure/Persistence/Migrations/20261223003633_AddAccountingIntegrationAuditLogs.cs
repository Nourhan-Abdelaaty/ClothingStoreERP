using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothingStoreERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountingIntegrationAuditLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountingIntegrationAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false),
                    PreviousPurchasingActive = table.Column<bool>(type: "bit", nullable: false),
                    PreviousSalesActive = table.Column<bool>(type: "bit", nullable: false),
                    PreviousInventoryActive = table.Column<bool>(type: "bit", nullable: false),
                    NewPurchasingActive = table.Column<bool>(type: "bit", nullable: false),
                    NewSalesActive = table.Column<bool>(type: "bit", nullable: false),
                    NewInventoryActive = table.Column<bool>(type: "bit", nullable: false),
                    CutoverDateSnapshot = table.Column<DateOnly>(type: "date", nullable: true),
                    ReadinessSummary = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PerformedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PerformedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountingIntegrationAuditLogs", x => x.Id);
                    table.CheckConstraint("CK_AccountingIntegrationAuditLogs_TargetInvariant", "[NewPurchasingActive] = [NewSalesActive] AND [NewSalesActive] = [NewInventoryActive]");
                    table.ForeignKey(
                        name: "FK_AccountingIntegrationAuditLogs_AspNetUsers_PerformedByUserId",
                        column: x => x.PerformedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountingIntegrationAuditLogs_PerformedAtUtc",
                table: "AccountingIntegrationAuditLogs",
                column: "PerformedAtUtc",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_AccountingIntegrationAuditLogs_PerformedByUserId",
                table: "AccountingIntegrationAuditLogs",
                column: "PerformedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountingIntegrationAuditLogs");
        }
    }
}
