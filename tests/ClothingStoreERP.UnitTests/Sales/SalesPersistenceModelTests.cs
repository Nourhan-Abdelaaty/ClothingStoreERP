using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesPersistenceModelTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 21, 16, 0, 0, TimeSpan.Zero);

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public void SalesEntitiesUseExpectedTablesKeysAndRestrictDeleteBehavior()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var expectedTables = new Dictionary<Type, string>
        {
            [typeof(Customer)] = "Customers",
            [typeof(SalesInvoice)] = "SalesInvoices",
            [typeof(SalesInvoiceLine)] = "SalesInvoiceLines",
            [typeof(SalesPayment)] = "SalesPayments",
            [typeof(SalesPaymentMethodLine)] = "SalesPaymentMethodLines",
            [typeof(SalesReturn)] = "SalesReturns",
            [typeof(SalesReturnLine)] = "SalesReturnLines",
            [typeof(CustomerCreditEntry)] = "CustomerCreditEntries"
        };

        foreach (var (clrType, expectedTable) in expectedTables)
        {
            var entityType = model.FindEntityType(clrType);
            Assert.NotNull(entityType);
            Assert.Equal(expectedTable, entityType.GetTableName());

            var pk = entityType.FindPrimaryKey();
            Assert.NotNull(pk);
            Assert.All(pk.Properties, p => Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, p.ValueGenerated));

            foreach (var fk in entityType.GetForeignKeys())
            {
                Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
            }
        }
    }

    [Fact]
    public void DecimalPrecisionAndRowVersionTokensMatchDomainRequirements()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var customer = model.FindEntityType(typeof(Customer))!;
        Assert.Equal(18, customer.FindProperty(nameof(Customer.CreditLimit))!.GetPrecision());
        Assert.Equal(2, customer.FindProperty(nameof(Customer.CreditLimit))!.GetScale());
        Assert.True(customer.FindProperty("RowVersion")!.IsConcurrencyToken);

        var inv = model.FindEntityType(typeof(SalesInvoice))!;
        Assert.Equal(18, inv.FindProperty(nameof(SalesInvoice.Subtotal))!.GetPrecision());
        Assert.Equal(2, inv.FindProperty(nameof(SalesInvoice.Subtotal))!.GetScale());
        Assert.Equal(18, inv.FindProperty(nameof(SalesInvoice.FinalTotal))!.GetPrecision());
        Assert.Equal(2, inv.FindProperty(nameof(SalesInvoice.FinalTotal))!.GetScale());
        Assert.True(inv.FindProperty("RowVersion")!.IsConcurrencyToken);

        var invLine = model.FindEntityType(typeof(SalesInvoiceLine))!;
        Assert.Equal(18, invLine.FindProperty(nameof(SalesInvoiceLine.Quantity))!.GetPrecision());
        Assert.Equal(3, invLine.FindProperty(nameof(SalesInvoiceLine.Quantity))!.GetScale());
        Assert.Equal(18, invLine.FindProperty(nameof(SalesInvoiceLine.NetLineTotal))!.GetPrecision());
        Assert.Equal(2, invLine.FindProperty(nameof(SalesInvoiceLine.NetLineTotal))!.GetScale());

        var pay = model.FindEntityType(typeof(SalesPayment))!;
        Assert.True(pay.FindProperty("RowVersion")!.IsConcurrencyToken);

        var ret = model.FindEntityType(typeof(SalesReturn))!;
        Assert.True(ret.FindProperty("RowVersion")!.IsConcurrencyToken);

        var credit = model.FindEntityType(typeof(CustomerCreditEntry))!;
        Assert.False(credit.FindProperty(nameof(CustomerCreditEntry.CustomerId))!.IsNullable);
        Assert.Equal(18, credit.FindProperty(nameof(CustomerCreditEntry.Amount))!.GetPrecision());
        Assert.Equal(2, credit.FindProperty(nameof(CustomerCreditEntry.Amount))!.GetScale());
    }

    [Fact]
    public void RequiredUniqueAndFilteredIndexesAndCheckConstraintsAreConfigured()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var invLine = model.FindEntityType(typeof(SalesInvoiceLine))!;
        Assert.Contains(invLine.GetIndexes(), i => i.GetDatabaseName() == "UX_SalesInvoiceLines_SalesInvoiceId_ProductVariantId" && i.IsUnique);

        var retLine = model.FindEntityType(typeof(SalesReturnLine))!;
        Assert.Contains(retLine.GetIndexes(), i => i.GetDatabaseName() == "UX_SalesReturnLines_SalesReturnId_SalesInvoiceLineId" && i.IsUnique);

        var stockMove = model.FindEntityType(typeof(StockMovement))!;
        Assert.Contains(stockMove.GetIndexes(), i =>
            i.GetDatabaseName() == "UX_StockMovements_SalesInvoice_Warehouse_Variant"
            && i.IsUnique
            && i.GetFilter() == "[SalesInvoiceId] IS NOT NULL AND [MovementType] = 5");
        Assert.Contains(stockMove.GetIndexes(), i =>
            i.GetDatabaseName() == "UX_StockMovements_SalesReturn_Warehouse_Variant"
            && i.IsUnique
            && i.GetFilter() == "[SalesReturnId] IS NOT NULL AND [MovementType] = 6");

        var credit = model.FindEntityType(typeof(CustomerCreditEntry))!;
        Assert.Contains(credit.GetIndexes(), i => i.GetDatabaseName() == "UX_CustomerCreditEntries_SalesPaymentId_EntryType" && i.IsUnique);
        Assert.Contains(credit.GetIndexes(), i => i.GetDatabaseName() == "UX_CustomerCreditEntries_SalesReturnId_EntryType" && i.IsUnique);

        var inv = model.FindEntityType(typeof(SalesInvoice))!;
        Assert.Contains(inv.GetIndexes(), i => i.GetDatabaseName() == "UX_SalesInvoices_InvoiceNumber" && i.IsUnique);
        Assert.Contains(inv.GetCheckConstraints(), c => c.Name == "CK_SalesInvoices_CreditRequiresCustomer");
        Assert.Contains(inv.GetCheckConstraints(), c => c.Name == "CK_SalesInvoices_DiscountAmount_WithinSubtotal");

        Assert.Contains(invLine.GetCheckConstraints(), c => c.Name == "CK_SalesInvoiceLines_Quantity_Positive");

        var pay = model.FindEntityType(typeof(SalesPayment))!;
        Assert.Contains(pay.GetIndexes(), i => i.GetDatabaseName() == "UX_SalesPayments_PaymentNumber" && i.IsUnique);
        Assert.Contains(pay.GetCheckConstraints(), c => c.Name == "CK_SalesPayments_TotalAmount_Positive");

        var customer = model.FindEntityType(typeof(Customer))!;
        Assert.Contains(customer.GetCheckConstraints(), c => c.Name == "CK_Customers_CreditLimit_NonNegative");

        Assert.Contains(credit.GetCheckConstraints(), c => c.Name == "CK_CustomerCreditEntries_Amount_Positive");

        var ret = model.FindEntityType(typeof(SalesReturn))!;
        Assert.Contains(ret.GetIndexes(), i => i.GetDatabaseName() == "UX_SalesReturns_ReturnNumber" && i.IsUnique);
        Assert.Contains(ret.GetCheckConstraints(), c => c.Name == "CK_SalesReturns_WalkInNoCustomerCredit");
    }

    [Fact]
    public void CustomerNormalizedNameIsPopulatedAndCreditEntriesAreImmutable()
    {
        using var context = CreateDbContext();

        var customer = Customer.Create("  Ahmed Ali  ", BaseTimestamp, "admin-001");
        context.Customers.Add(customer);
        context.ApplySalesNormalizedKeys();
        Assert.Equal("AHMED ALI", context.Entry(customer).Property<string>("NormalizedName").CurrentValue);

        var entry = CustomerCreditEntry.CreateReturnCredit(
            customer.Id, 100m, Guid.NewGuid(), BaseTimestamp, "admin-001");
        context.CustomerCreditEntries.Attach(entry);
        context.Entry(entry).State = EntityState.Modified;

        Assert.Throws<InvalidOperationException>(() => context.GuardCustomerCreditEntryImmutability());

        context.Entry(entry).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => context.GuardCustomerCreditEntryImmutability());
    }
}
