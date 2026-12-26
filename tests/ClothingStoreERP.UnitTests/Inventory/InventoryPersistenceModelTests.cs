using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryPersistenceModelTests
{
    private const string PlaceholderConnectionString =
        "Server=localhost;Database=ClothingStoreERP_ModelInspection_Unused;Trusted_Connection=True;";

    [Fact]
    public void AddInfrastructureRegistersInventoryServicesTimeProviderAndPreservesExistingServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddInfrastructure(PlaceholderConnectionString);

        Assert.Contains(services, d => d.ServiceType == typeof(TimeProvider) && d.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(services, d => d.ServiceType == typeof(IInventoryStore) && d.ImplementationType == typeof(InventoryStore) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(IInventoryUseCases) && d.ImplementationType == typeof(InventoryUseCases) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(IDefaultWarehouseSetupWorkflow) && d.ImplementationType == typeof(DefaultWarehouseProvisioner) && d.Lifetime == ServiceLifetime.Scoped);

        Assert.DoesNotContain(services, d =>
            d.ServiceType.Name.Contains("Repository", StringComparison.OrdinalIgnoreCase)
            || d.ServiceType.Name.Contains("UnitOfWork", StringComparison.OrdinalIgnoreCase));

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IInventoryStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IInventoryUseCases>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICatalogUseCases>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IInitialAdminSetupWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuthenticationWorkflow>());
    }

    [Fact]
    public void InventoryModelMapsApprovedTablesPrecisionConstraintsIndexesAndPreservesCatalogAndIdentity()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        // Identity and Catalog tables remain intact.
        Assert.NotNull(model.FindEntityType(typeof(ApplicationUser)));
        Assert.NotNull(model.FindEntityType(typeof(Product)));
        Assert.NotNull(model.FindEntityType(typeof(ProductVariant)));

        // Warehouse
        var warehouse = model.FindEntityType(typeof(Warehouse))!;
        Assert.Equal(InventoryModelConstants.WarehousesTable, warehouse.GetTableName());
        Assert.Equal(ValueGenerated.Never, warehouse.FindProperty(nameof(Warehouse.Id))!.ValueGenerated);
        var normalizedCode = warehouse.FindProperty(InventoryModelConstants.NormalizedCodeColumn)!;
        Assert.Equal(InventoryModelConstants.NormalizedComparisonCollation, normalizedCode.GetCollation());
        Assert.Contains(warehouse.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.WarehouseCodeUniqueIndex);
        Assert.Contains(warehouse.GetIndexes(), i =>
            i.IsUnique
            && i.GetDatabaseName() == InventoryModelConstants.WarehouseIsDefaultUniqueIndex
            && i.GetFilter() == "[IsDefault] = 1");
        var responsibleUserProp = warehouse.FindProperty(nameof(Warehouse.ResponsibleUserId))!;
        Assert.True(responsibleUserProp.IsNullable);
        Assert.Equal(Warehouse.UserIdMaxLength, responsibleUserProp.GetMaxLength());
        Assert.Contains(warehouse.GetIndexes(), i =>
            !i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.WarehouseResponsibleUserIdIndex);
        Assert.Contains(warehouse.GetForeignKeys(), fk =>
            fk.PrincipalEntityType.ClrType == typeof(ApplicationUser)
            && fk.DeleteBehavior == DeleteBehavior.Restrict);

        // StockBalance
        var balance = model.FindEntityType(typeof(StockBalance))!;
        Assert.Equal(InventoryModelConstants.StockBalancesTable, balance.GetTableName());
        Assert.Equal(ValueGenerated.Never, balance.FindProperty(nameof(StockBalance.Id))!.ValueGenerated);
        AssertDecimal18Scale3(balance.FindProperty(nameof(StockBalance.QuantityOnHand))!);
        var rowVersion = balance.FindProperty(InventoryModelConstants.RowVersionColumn)!;
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.Contains(balance.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.StockBalanceWarehouseVariantUniqueIndex);
        Assert.Contains(balance.GetCheckConstraints(), c =>
            c.Name == InventoryModelConstants.StockBalanceNonNegativeCheckConstraint
            && c.Sql == "[QuantityOnHand] >= 0");
        Assert.All(balance.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        // StockMovement
        var movement = model.FindEntityType(typeof(StockMovement))!;
        Assert.Equal(InventoryModelConstants.StockMovementsTable, movement.GetTableName());
        Assert.Equal(ValueGenerated.Never, movement.FindProperty(nameof(StockMovement.Id))!.ValueGenerated);
        Assert.False(movement.FindProperty(nameof(StockMovement.SkuSnapshot))!.IsNullable);
        AssertDecimal18Scale3(movement.FindProperty(nameof(StockMovement.Quantity))!);
        AssertDecimal18Scale3(movement.FindProperty(nameof(StockMovement.BalanceAfter))!);
        Assert.Contains(movement.GetIndexes(), i =>
            i.IsUnique
            && i.GetDatabaseName() == InventoryModelConstants.StockMovementOpeningBalanceUniqueIndex
            && i.GetFilter() == "[MovementType] = 1");
        Assert.Contains(movement.GetIndexes(), i =>
            i.IsUnique
            && i.GetDatabaseName() == InventoryModelConstants.StockMovementTransferOutUniqueIndex
            && i.GetFilter() == "[StockTransferId] IS NOT NULL AND [MovementType] = 7");
        Assert.Contains(movement.GetIndexes(), i =>
            i.IsUnique
            && i.GetDatabaseName() == InventoryModelConstants.StockMovementTransferInUniqueIndex
            && i.GetFilter() == "[StockTransferId] IS NOT NULL AND [MovementType] = 8");
        Assert.Contains(movement.GetCheckConstraints(), c =>
            c.Name == InventoryModelConstants.StockMovementQuantityPositiveCheckConstraint
            && c.Sql == "[Quantity] > 0");
        Assert.Contains(movement.GetCheckConstraints(), c =>
            c.Name == InventoryModelConstants.StockMovementBalanceAfterNonNegativeCheckConstraint
            && c.Sql == "[BalanceAfter] >= 0");
        Assert.All(movement.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        // OpeningBalanceBatch
        var batch = model.FindEntityType(typeof(OpeningBalanceBatch))!;
        Assert.Equal(InventoryModelConstants.OpeningBalanceBatchesTable, batch.GetTableName());
        Assert.Contains(batch.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.OpeningBalanceBatchNumberUniqueIndex);
        Assert.All(batch.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        // StocktakeSession & StocktakeLine
        var session = model.FindEntityType(typeof(StocktakeSession))!;
        Assert.Equal(InventoryModelConstants.StocktakeSessionsTable, session.GetTableName());
        Assert.Contains(session.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.StocktakeReferenceNumberUniqueIndex);
        Assert.All(session.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        var line = model.FindEntityType(typeof(StocktakeLine))!;
        Assert.Equal(InventoryModelConstants.StocktakeLinesTable, line.GetTableName());
        AssertDecimal18Scale3(line.FindProperty(nameof(StocktakeLine.SystemQuantitySnapshot))!);
        var physical = line.FindProperty(nameof(StocktakeLine.PhysicalQuantity))!;
        AssertDecimal18Scale3(physical);
        Assert.True(physical.IsNullable);
        Assert.Contains(line.GetIndexes(), i =>
            i.IsUnique && i.GetDatabaseName() == InventoryModelConstants.StocktakeLineSessionVariantUniqueIndex);
        Assert.Contains(line.GetCheckConstraints(), c =>
            c.Name == InventoryModelConstants.StocktakeLineSystemSnapshotNonNegativeCheckConstraint
            && c.Sql == "[SystemQuantitySnapshot] >= 0");
        Assert.Contains(line.GetCheckConstraints(), c =>
            c.Name == InventoryModelConstants.StocktakeLinePhysicalQuantityNonNegativeCheckConstraint
            && c.Sql == "[PhysicalQuantity] IS NULL OR [PhysicalQuantity] >= 0");
        Assert.All(line.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
    }

    [Fact]
    public void ApplyInventoryNormalizedKeysAndImmutabilityGuardWorkAsExpected()
    {
        using var context = CreateContext();

        var warehouse = Warehouse.Create("  main-01  ", "Main Warehouse", isDefault: true, isActive: true);
        context.Warehouses.Add(warehouse);
        context.ApplyInventoryNormalizedKeys();

        Assert.Equal(
            "MAIN-01",
            context.Entry(warehouse).Property<string>(InventoryModelConstants.NormalizedCodeColumn).CurrentValue);

        var movement = StockMovement.CreateManualAdjustment(
            warehouse.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-1",
            StockMovementDirection.Increase,
            1m,
            1m,
            "Found",
            new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero),
            "admin-1");

        // Added movement passes immutability guard.
        context.StockMovements.Add(movement);
        context.GuardStockMovementImmutability();

        // Modified movement throws.
        context.Entry(movement).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => context.GuardStockMovementImmutability());

        // Deleted movement throws.
        context.Entry(movement).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => context.GuardStockMovementImmutability());
    }

    [Fact]
    public void MapAppLockResultAndMapLockOutcomeHandleAllReturnCodes()
    {
        Assert.Equal(InventoryOutcome.Succeeded, InventoryStore.MapAppLockResult(0).Outcome);
        Assert.Equal(InventoryOutcome.Succeeded, InventoryStore.MapAppLockResult(1).Outcome);

        var timeout = InventoryStore.MapAppLockResult(-1);
        Assert.Equal(InventoryOutcome.Conflict, timeout.Outcome);
        Assert.Equal("LockTimeout", Assert.Single(timeout.Errors!).Code);

        Assert.Equal(InventoryOutcome.Cancelled, InventoryStore.MapAppLockResult(-2).Outcome);

        var deadlock = InventoryStore.MapAppLockResult(-3);
        Assert.Equal(InventoryOutcome.Conflict, deadlock.Outcome);
        Assert.Equal("ConcurrencyConflict", Assert.Single(deadlock.Errors!).Code);

        var failed = InventoryStore.MapAppLockResult(-999);
        Assert.Equal(InventoryOutcome.Failure, failed.Outcome);
        Assert.Equal("LockFailed", Assert.Single(failed.Errors!).Code);

        Assert.Equal(InventoryOutcome.Failure, InventoryStore.MapAppLockResult(null).Outcome);
        Assert.Equal(InventoryOutcome.Failure, InventoryStore.MapAppLockResult("bad").Outcome);

        Assert.Equal(DefaultWarehouseProvisioningOutcome.Cancelled, DefaultWarehouseProvisioner.MapLockOutcome(InventoryOutcome.Cancelled).Outcome);
        Assert.Equal(DefaultWarehouseProvisioningOutcome.Conflict, DefaultWarehouseProvisioner.MapLockOutcome(InventoryOutcome.Conflict).Outcome);
        Assert.Equal(DefaultWarehouseProvisioningOutcome.Failure, DefaultWarehouseProvisioner.MapLockOutcome(InventoryOutcome.Failure).Outcome);
    }

    [Fact]
    public void MapSqlErrorTranslatesInventoryUniqueAndCheckConstraints()
    {
        var openingDup = InventoryStore.MapSqlError(2601, $"Duplicate key in '{InventoryModelConstants.StockMovementOpeningBalanceUniqueIndex}'.");
        Assert.Equal(InventoryOutcome.Conflict, openingDup.Outcome);
        Assert.Equal("OpeningBalanceExists", Assert.Single(openingDup.Errors!).Code);

        var balanceDup = InventoryStore.MapSqlError(2627, $"Violation of '{InventoryModelConstants.StockBalanceWarehouseVariantUniqueIndex}'.");
        Assert.Equal(InventoryOutcome.Conflict, balanceDup.Outcome);
        Assert.Equal("ConcurrencyConflict", Assert.Single(balanceDup.Errors!).Code);

        var negBalance = InventoryStore.MapSqlError(547, $"CHECK constraint \"{InventoryModelConstants.StockBalanceNonNegativeCheckConstraint}\".");
        Assert.Equal(InventoryOutcome.ValidationFailed, negBalance.Outcome);
        Assert.Equal("InsufficientStock", Assert.Single(negBalance.Errors!).Code);

        var nonPosQty = InventoryStore.MapSqlError(547, $"CHECK constraint \"{InventoryModelConstants.StockMovementQuantityPositiveCheckConstraint}\".");
        Assert.Equal(InventoryOutcome.ValidationFailed, nonPosQty.Outcome);
        Assert.Equal("QuantityPositive", Assert.Single(nonPosQty.Errors!).Code);

        var negPhys = InventoryStore.MapSqlError(547, $"CHECK constraint \"{InventoryModelConstants.StocktakeLinePhysicalQuantityNonNegativeCheckConstraint}\".");
        Assert.Equal(InventoryOutcome.ValidationFailed, negPhys.Outcome);
        Assert.Equal("PhysicalQuantityNonNegative", Assert.Single(negPhys.Errors!).Code);

        var unknown = InventoryStore.MapSqlError(50000, "Unknown failure");
        Assert.Equal(InventoryOutcome.Failure, unknown.Outcome);
        Assert.Equal("InventoryPersistenceFailure", Assert.Single(unknown.Errors!).Code);
    }

    private static void AssertDecimal18Scale3(IProperty property)
    {
        Assert.Equal(18, property.GetPrecision());
        Assert.Equal(3, property.GetScale());
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(PlaceholderConnectionString)
            .Options;

        return new ApplicationDbContext(options);
    }
}
