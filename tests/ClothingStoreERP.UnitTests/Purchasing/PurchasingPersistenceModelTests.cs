using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class PurchasingPersistenceModelTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=ModelOnly_NeverConnect;Trusted_Connection=True;")
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public void PurchasingModel_ConfiguresExpectedTablesAndRestrictDeletes()
    {
        using var context = CreateDbContext();
        var model = context.Model;

        var entityTables = new (Type Type, string TableName)[]
        {
            (typeof(Supplier), "Suppliers"),
            (typeof(PurchaseInvoice), "PurchaseInvoices"),
            (typeof(PurchaseInvoiceLine), "PurchaseInvoiceLines"),
            (typeof(SupplierPayment), "SupplierPayments"),
            (typeof(PurchaseReturn), "PurchaseReturns"),
            (typeof(PurchaseReturnLine), "PurchaseReturnLines")
        };

        foreach (var (type, tableName) in entityTables)
        {
            var entityType = model.FindEntityType(type);
            Assert.NotNull(entityType);
            Assert.Equal(tableName, entityType!.GetTableName());

            var pk = entityType.FindPrimaryKey();
            Assert.NotNull(pk);
            Assert.All(pk!.Properties, p => Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, p.ValueGenerated));

            Assert.All(entityType.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        }
    }

    [Fact]
    public void PurchasingModel_ConfiguresPrecisionsCollationsIndexesAndRowVersions()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var supplier = model.FindEntityType(typeof(Supplier))!;
        var normalizedName = supplier.FindProperty("NormalizedName")!;
        Assert.Equal("Latin1_General_100_BIN2", normalizedName.GetCollation());
        Assert.Contains(supplier.GetIndexes(), i => i.IsUnique && i.GetDatabaseName() == "IX_Suppliers_NormalizedName");

        var invoice = model.FindEntityType(typeof(PurchaseInvoice))!;
        Assert.Equal(18, invoice.FindProperty(nameof(PurchaseInvoice.Subtotal))!.GetPrecision());
        Assert.Equal(2, invoice.FindProperty(nameof(PurchaseInvoice.Subtotal))!.GetScale());
        Assert.Equal(18, invoice.FindProperty(nameof(PurchaseInvoice.FinalTotal))!.GetPrecision());
        Assert.Equal(2, invoice.FindProperty(nameof(PurchaseInvoice.FinalTotal))!.GetScale());
        Assert.Equal(18, invoice.FindProperty(nameof(PurchaseInvoice.InitialPaidAmount))!.GetPrecision());
        Assert.Equal(2, invoice.FindProperty(nameof(PurchaseInvoice.InitialPaidAmount))!.GetScale());
        Assert.True(invoice.FindProperty(nameof(PurchaseInvoice.InitialPaymentMethod))!.IsNullable);
        var initRefProp = invoice.FindProperty(nameof(PurchaseInvoice.InitialPaymentReferenceNumber))!;
        Assert.True(initRefProp.IsNullable);
        Assert.Equal(SupplierPayment.ReferenceNumberMaxLength, initRefProp.GetMaxLength());
        Assert.True(invoice.FindProperty(nameof(PurchaseInvoice.SupplierInvoiceNumber))!.IsNullable);
        var normalizedSupInv = invoice.FindProperty("NormalizedSupplierInvoiceNumber")!;
        Assert.True(normalizedSupInv.IsNullable);
        Assert.Equal("Latin1_General_100_BIN2", normalizedSupInv.GetCollation());
        Assert.Contains(invoice.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == "UX_PurchaseInvoices_Supplier_SupplierInvoiceNumber"
            && i.GetFilter() == "[NormalizedSupplierInvoiceNumber] IS NOT NULL AND [Status] <> 3");
        Assert.True(invoice.FindProperty("RowVersion")!.IsConcurrencyToken);

        var invoiceLine = model.FindEntityType(typeof(PurchaseInvoiceLine))!;
        Assert.Equal(18, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.Quantity))!.GetPrecision());
        Assert.Equal(3, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.Quantity))!.GetScale());
        Assert.Equal(18, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.AcceptedQuantity))!.GetPrecision());
        Assert.Equal(3, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.AcceptedQuantity))!.GetScale());
        Assert.Equal(18, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.UnitPurchasePrice))!.GetPrecision());
        Assert.Equal(2, invoiceLine.FindProperty(nameof(PurchaseInvoiceLine.UnitPurchasePrice))!.GetScale());

        var payment = model.FindEntityType(typeof(SupplierPayment))!;
        Assert.Equal(18, payment.FindProperty(nameof(SupplierPayment.Amount))!.GetPrecision());
        Assert.Equal(2, payment.FindProperty(nameof(SupplierPayment.Amount))!.GetScale());
        Assert.Contains(payment.GetIndexes(), i => i.IsUnique && i.GetDatabaseName() == "IX_SupplierPayments_PaymentNumber");

        var purchaseReturn = model.FindEntityType(typeof(PurchaseReturn))!;
        Assert.Equal(18, purchaseReturn.FindProperty(nameof(PurchaseReturn.TotalReturnAmount))!.GetPrecision());
        Assert.Equal(2, purchaseReturn.FindProperty(nameof(PurchaseReturn.TotalReturnAmount))!.GetScale());
        Assert.True(purchaseReturn.FindProperty("RowVersion")!.IsConcurrencyToken);

        var returnLine = model.FindEntityType(typeof(PurchaseReturnLine))!;
        Assert.Equal(18, returnLine.FindProperty(nameof(PurchaseReturnLine.ReturnQuantity))!.GetPrecision());
        Assert.Equal(3, returnLine.FindProperty(nameof(PurchaseReturnLine.ReturnQuantity))!.GetScale());
        Assert.Equal(18, returnLine.FindProperty(nameof(PurchaseReturnLine.ReturnAmount))!.GetPrecision());
        Assert.Equal(2, returnLine.FindProperty(nameof(PurchaseReturnLine.ReturnAmount))!.GetScale());
    }

    [Fact]
    public void StockMovementModel_ConfiguresPurchasingSourceColumnsAndUniqueIndexes()
    {
        using var context = CreateDbContext();
        var movement = context.Model.FindEntityType(typeof(StockMovement))!;

        Assert.True(movement.FindProperty(nameof(StockMovement.PurchaseInvoiceId))!.IsNullable);
        Assert.True(movement.FindProperty(nameof(StockMovement.PurchaseReturnId))!.IsNullable);

        Assert.Contains(movement.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == "UX_StockMovements_PurchaseInvoice_Warehouse_Variant"
            && i.GetFilter() == "[PurchaseInvoiceId] IS NOT NULL AND [MovementType] = 3");

        Assert.Contains(movement.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == "UX_StockMovements_PurchaseReturn_Warehouse_Variant"
            && i.GetFilter() == "[PurchaseReturnId] IS NOT NULL AND [MovementType] = 4");
    }

    [Fact]
    public void ApplyPurchasingNormalizedKeys_PopulatesSupplierAndOptionalInvoiceKeys()
    {
        using var context = CreateDbContext();
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

        var supplier = Supplier.Create("  Al  Nour  ", now, "user-1");
        context.Suppliers.Add(supplier);

        var invWithNumId = Guid.NewGuid();
        var line1 = PurchaseInvoiceLine.Create(invWithNumId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 1m, 0m, 10m);
        var invWithNum = PurchaseInvoice.CreateDraft(
            invWithNumId, PurchaseInvoice.GenerateInvoiceNumber(invWithNumId, now), supplier.Id,
            new DateOnly(2026, 12, 20), DiscountType.None, 0m, now, "user-1", [line1], supplierInvoiceNumber: " sup-01 ");
        context.PurchaseInvoices.Add(invWithNum);

        var invWithoutNumId = Guid.NewGuid();
        var line2 = PurchaseInvoiceLine.Create(invWithoutNumId, Guid.NewGuid(), Guid.NewGuid(), "SKU-2", 1m, 1m, 0m, 10m);
        var invWithoutNum = PurchaseInvoice.CreateDraft(
            invWithoutNumId, PurchaseInvoice.GenerateInvoiceNumber(invWithoutNumId, now), supplier.Id,
            new DateOnly(2026, 12, 20), DiscountType.None, 0m, now, "user-1", [line2], supplierInvoiceNumber: null);
        context.PurchaseInvoices.Add(invWithoutNum);

        context.ApplyPurchasingNormalizedKeys();

        Assert.Equal("AL  NOUR", context.Entry(supplier).Property<string>("NormalizedName").CurrentValue);
        Assert.Equal("SUP-01", context.Entry(invWithNum).Property<string?>("NormalizedSupplierInvoiceNumber").CurrentValue);
        Assert.Null(context.Entry(invWithoutNum).Property<string?>("NormalizedSupplierInvoiceNumber").CurrentValue);
    }

    [Fact]
    public void SearchSupplierRefundsQuery_TranslatesToSql()
    {
        using var context = CreateDbContext();
        var criteria = new ClothingStoreERP.Application.Purchasing.SupplierRefundSearchCriteria(
            Guid.NewGuid(),
            null,
            null,
            1,
            25);

        var sql = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore
            .BuildSupplierRefundsQuery(context, criteria)
            .ToQueryString();

        Assert.Contains("SupplierRefunds", sql);
        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
    }
}
