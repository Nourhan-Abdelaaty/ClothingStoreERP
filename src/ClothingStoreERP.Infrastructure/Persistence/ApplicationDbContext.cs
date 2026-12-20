using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ClothingStoreERP.Infrastructure.Persistence;

public sealed class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<OpeningBalanceBatch> OpeningBalanceBatches => Set<OpeningBalanceBatch>();

    public DbSet<StocktakeSession> StocktakeSessions => Set<StocktakeSession>();

    public DbSet<StocktakeLine> StocktakeLines => Set<StocktakeLine>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyCatalogNormalizedKeys();
        ApplyInventoryNormalizedKeys();
        GuardStockMovementImmutability();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyCatalogNormalizedKeys();
        ApplyInventoryNormalizedKeys();
        GuardStockMovementImmutability();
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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
