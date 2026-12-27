using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Expenses;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ClothingStoreERP.Infrastructure.Persistence;

public sealed class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<ProductVariantUnit> ProductVariantUnits => Set<ProductVariantUnit>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<OpeningBalanceBatch> OpeningBalanceBatches => Set<OpeningBalanceBatch>();

    public DbSet<StocktakeSession> StocktakeSessions => Set<StocktakeSession>();

    public DbSet<StocktakeLine> StocktakeLines => Set<StocktakeLine>();

    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();

    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();

    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();

    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();

    public DbSet<SupplierCreditEntry> SupplierCreditEntries => Set<SupplierCreditEntry>();

    public DbSet<SupplierRefund> SupplierRefunds => Set<SupplierRefund>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();

    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();

    public DbSet<SalesPayment> SalesPayments => Set<SalesPayment>();

    public DbSet<SalesPaymentMethodLine> SalesPaymentMethodLines => Set<SalesPaymentMethodLine>();

    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();

    public DbSet<SalesReturnLine> SalesReturnLines => Set<SalesReturnLine>();

    public DbSet<CustomerCreditEntry> CustomerCreditEntries => Set<CustomerCreditEntry>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();

    public DbSet<AccountingPeriodAuditLog> AccountingPeriodAuditLogs => Set<AccountingPeriodAuditLog>();

    public DbSet<AccountingIntegrationAuditLog> AccountingIntegrationAuditLogs => Set<AccountingIntegrationAuditLog>();

    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public DbSet<JournalEntryLine> JournalEntryLines => Set<JournalEntryLine>();

    public DbSet<JournalNumberSequence> JournalNumberSequences => Set<JournalNumberSequence>();

    public DbSet<AccountMapping> AccountMappings => Set<AccountMapping>();

    public DbSet<AccountingSettings> AccountingSettings => Set<AccountingSettings>();

    public DbSet<OpeningBalanceRecord> OpeningBalanceRecords => Set<OpeningBalanceRecord>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyCatalogNormalizedKeys();
        ApplyInventoryNormalizedKeys();
        ApplyPurchasingNormalizedKeys();
        ApplySalesNormalizedKeys();
        ApplyAccountingNormalizedKeys();
        GuardStockMovementImmutability();
        GuardCustomerCreditEntryImmutability();
        GuardSupplierCreditEntryImmutability();
        GuardJournalEntryImmutability();
        GuardAccountingPeriodAuditLogImmutability();
        GuardAccountingIntegrationAuditLogImmutability();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyCatalogNormalizedKeys();
        ApplyInventoryNormalizedKeys();
        ApplyPurchasingNormalizedKeys();
        ApplySalesNormalizedKeys();
        ApplyAccountingNormalizedKeys();
        GuardStockMovementImmutability();
        GuardCustomerCreditEntryImmutability();
        GuardSupplierCreditEntryImmutability();
        GuardJournalEntryImmutability();
        GuardAccountingPeriodAuditLogImmutability();
        GuardAccountingIntegrationAuditLogImmutability();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    internal void ApplyCatalogNormalizedKeys()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<Category>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue =
                    entry.Entity.GetNameComparisonKey();
            }
        }

        foreach (var entry in ChangeTracker.Entries<Brand>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue =
                    entry.Entity.GetNameComparisonKey();
            }
        }

        foreach (var entry in ChangeTracker.Entries<ProductVariant>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(CatalogModelConstants.NormalizedSkuColumn).CurrentValue =
                    entry.Entity.GetSkuComparisonKey();
            }
        }

        foreach (var entry in ChangeTracker.Entries<UnitOfMeasure>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue =
                    entry.Entity.GetNameComparisonKey();
            }
        }
    }

    internal void ApplyInventoryNormalizedKeys()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<Warehouse>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(InventoryModelConstants.NormalizedCodeColumn).CurrentValue =
                    entry.Entity.GetCodeComparisonKey();
            }
        }
    }

    internal void ApplyPurchasingNormalizedKeys()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<Supplier>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(PurchasingModelConstants.NormalizedNameColumn).CurrentValue =
                    entry.Entity.GetNameComparisonKey();
            }
        }

        foreach (var entry in ChangeTracker.Entries<PurchaseInvoice>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string?>(PurchasingModelConstants.NormalizedSupplierInvoiceNumberColumn).CurrentValue =
                    entry.Entity.GetSupplierInvoiceNumberComparisonKey();
            }
        }
    }

    internal void ApplySalesNormalizedKeys()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<Customer>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(SalesModelConstants.NormalizedNameColumn).CurrentValue =
                    entry.Entity.GetNameComparisonKey();
            }
        }
    }

    internal void GuardStockMovementImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<StockMovement>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Posted StockMovement records are immutable and cannot be modified or deleted.");
            }
        }
    }

    internal void GuardCustomerCreditEntryImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<CustomerCreditEntry>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("CustomerCreditEntry ledger records are immutable and cannot be modified or deleted.");
            }
        }
    }

    internal void GuardSupplierCreditEntryImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<SupplierCreditEntry>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("SupplierCreditEntry ledger records are immutable and cannot be modified or deleted.");
            }
        }
    }

    internal void ApplyAccountingNormalizedKeys()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<Account>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(AccountingModelConstants.NormalizedCodeColumn).CurrentValue =
                    entry.Entity.GetCodeComparisonKey();
            }
        }

        foreach (var entry in ChangeTracker.Entries<AccountMapping>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(AccountingModelConstants.NormalizedMappingKeyColumn).CurrentValue =
                    entry.Entity.MappingKey.ToUpperInvariant();
            }
        }
    }

    internal void GuardJournalEntryImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        var postedEntryIds = new HashSet<Guid>();

        foreach (var entry in ChangeTracker.Entries<JournalEntry>())
        {
            if (entry.State == EntityState.Added)
            {
                continue;
            }

            var originalStatus = entry.OriginalValues.GetValue<JournalEntryStatus>(nameof(JournalEntry.Status));
            if (originalStatus == JournalEntryStatus.Posted)
            {
                postedEntryIds.Add(entry.Entity.Id);
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                {
                    throw new InvalidOperationException("Posted JournalEntry records are immutable and cannot be modified or deleted.");
                }
            }
        }

        foreach (var lineEntry in ChangeTracker.Entries<JournalEntryLine>())
        {
            if (lineEntry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                var journalEntryId = lineEntry.State == EntityState.Deleted
                    ? lineEntry.OriginalValues.GetValue<Guid>(nameof(JournalEntryLine.JournalEntryId))
                    : lineEntry.Entity.JournalEntryId;

                if (postedEntryIds.Contains(journalEntryId))
                {
                    throw new InvalidOperationException("JournalEntryLine records belonging to a posted JournalEntry are immutable.");
                }
            }
        }
    }

    internal void GuardAccountingPeriodAuditLogImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<AccountingPeriodAuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("AccountingPeriodAuditLog records are immutable and cannot be modified or deleted.");
            }
        }
    }

    internal void GuardAccountingIntegrationAuditLogImmutability()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
        {
            ChangeTracker.DetectChanges();
        }

        foreach (var entry in ChangeTracker.Entries<AccountingIntegrationAuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("AccountingIntegrationAuditLog records are immutable and cannot be modified or deleted.");
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
