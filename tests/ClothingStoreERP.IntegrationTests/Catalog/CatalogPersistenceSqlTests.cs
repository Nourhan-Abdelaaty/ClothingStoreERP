using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Catalog;

public sealed class Cat001SqlServerFactAttribute : FactAttribute
{
    public const string ApprovedConnectionEnvironmentVariable = "CAT001_APPROVED_TEST_CONNECTION";

    public Cat001SqlServerFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable(ApprovedConnectionEnvironmentVariable);
        if (!IsApprovedIsolatedTarget(connectionString))
        {
            Skip = $"Set {ApprovedConnectionEnvironmentVariable} only after explicit approval of the exact isolated CAT-001 SQL Server test target.";
        }
    }

    public static bool IsApprovedIsolatedTarget(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            var parsed = new SqlConnectionStringBuilder(connectionString);
            var isLocalServer = string.Equals(parsed.DataSource, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.DataSource, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.DataSource, ".", StringComparison.OrdinalIgnoreCase)
                || parsed.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase);

            return isLocalServer
                && parsed.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
                && parsed.IntegratedSecurity
                && string.IsNullOrEmpty(parsed.UserID)
                && string.IsNullOrEmpty(parsed.Password);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

public sealed class CatalogPersistenceSqlTests
{
    [Cat001SqlServerFact]
    public async Task CreateProductPersistsAtomicallyAndRollsBackOnVariantConstraintFailure()
    {
        await using var provider = await CreateValidatedProviderAsync();
        var suffix = Guid.NewGuid().ToString("N");
        var createdProductIds = new List<Guid>();
        var createdCategoryIds = new List<Guid>();

        try
        {
            using var setupScope = provider.CreateScope();
            var useCases = setupScope.ServiceProvider.GetRequiredService<ICatalogUseCases>();

            var categoryResult = await useCases.CreateCategoryAsync($"Cat-{suffix}");
            Assert.Equal(CatalogOutcome.Succeeded, categoryResult.Outcome);
            createdCategoryIds.Add(categoryResult.Value);
            var baseUnitId = await CatalogTestBaseUnit.EnsureActiveUnitIdAsync(useCases);

            var validSku = $"SKU-VALID-{suffix}";
            var validResult = await useCases.CreateProductAsync(new CreateProductInput(
                $"ValidProduct-{suffix}",
                categoryResult.Value,
                "Cotton",
                null,
                [new CreateVariantInput(validSku, 99.50m, $"BAR-{suffix}", "M", "Blue", BaseUnitId: baseUnitId)]));

            Assert.Equal(CatalogOutcome.Succeeded, validResult.Outcome);
            createdProductIds.Add(validResult.Value);

            // Simulate a concurrent/direct store failure on the second variant after the product insert would have run.
            using var rollbackScope = provider.CreateScope();
            var dbContext = rollbackScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store = rollbackScope.ServiceProvider.GetRequiredService<ICatalogStore>();
            var category = await store.GetCategoryAsync(categoryResult.Value, CancellationToken.None);
            Assert.NotNull(category);

            var failingProduct = Product.Create(
                $"RollbackProduct-{suffix}",
                category!,
                [
                    ProductVariant.Create($"SKU-FRESH-{suffix}", 50m),
                    ProductVariant.Create($"  {validSku.ToLowerInvariant()}  ", 60m)
                ]);

            var persistenceResult = await store.CreateProductAsync(failingProduct, CancellationToken.None);
            Assert.Equal(CatalogOutcome.Conflict, persistenceResult.Outcome);
            Assert.Equal("SkuConflict", Assert.Single(persistenceResult.Errors!).Code);

            using var verifyScope = provider.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await verifyDb.Products.AsNoTracking().AnyAsync(p => p.Id == failingProduct.Id));
            Assert.False(await verifyDb.ProductVariants.AsNoTracking().AnyAsync(v => v.Sku == $"SKU-FRESH-{suffix}"));
        }
        finally
        {
            await CleanupCatalogDataAsync(provider, createdProductIds, createdCategoryIds, []);
        }
    }

    [Cat001SqlServerFact]
    public async Task SqlServerEnforcesApprovedUniquenessConstraintsPermitsDuplicateSizeColorAndTranslatesSearch()
    {
        await using var provider = await CreateValidatedProviderAsync();
        var suffix = Guid.NewGuid().ToString("N");
        var createdProductIds = new List<Guid>();
        var createdCategoryIds = new List<Guid>();
        var createdBrandIds = new List<Guid>();

        try
        {
            using var scope = provider.CreateScope();
            var useCases = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();

            var sharedName = $"Shared-{suffix}";
            var categoryResult = await useCases.CreateCategoryAsync($"  {sharedName}  ");
            Assert.Equal(CatalogOutcome.Succeeded, categoryResult.Outcome);
            createdCategoryIds.Add(categoryResult.Value);

            var categoryConflict = await useCases.CreateCategoryAsync(sharedName.ToUpperInvariant());
            Assert.Equal(CatalogOutcome.Conflict, categoryConflict.Outcome);

            var brandResult = await useCases.CreateBrandAsync(sharedName);
            Assert.Equal(CatalogOutcome.Succeeded, brandResult.Outcome);
            createdBrandIds.Add(brandResult.Value);

            var brandConflict = await useCases.CreateBrandAsync($" {sharedName.ToLowerInvariant()} ");
            Assert.Equal(CatalogOutcome.Conflict, brandConflict.Outcome);

            var baseUnitId = await CatalogTestBaseUnit.EnsureActiveUnitIdAsync(useCases);

            // Multiple variants with null barcodes and identical Size/Color combinations are allowed.
            var productResult = await useCases.CreateProductAsync(new CreateProductInput(
                $"Shirt-{suffix}",
                categoryResult.Value,
                $"Soft cotton {suffix}",
                brandResult.Value,
                [
                    new CreateVariantInput($"SKU-A-{suffix}", 100m, null, "M", "Navy", BaseUnitId: baseUnitId),
                    new CreateVariantInput($"SKU-B-{suffix}", 120m, null, "M", "Navy", BaseUnitId: baseUnitId)
                ]));
            Assert.Equal(CatalogOutcome.Succeeded, productResult.Outcome);
            createdProductIds.Add(productResult.Value);

            var inactiveProductResult = await useCases.CreateProductAsync(new CreateProductInput(
                $"InactiveShirt-{suffix}",
                categoryResult.Value,
                null,
                null,
                [new CreateVariantInput($"SKU-C-{suffix}", 0m, $"BAR-C-{suffix}", "L", "Black", BaseUnitId: baseUnitId)]));
            Assert.Equal(CatalogOutcome.Succeeded, inactiveProductResult.Outcome);
            createdProductIds.Add(inactiveProductResult.Value);
            Assert.Equal(CatalogOutcome.Succeeded, (await useCases.DeactivateProductAsync(inactiveProductResult.Value)).Outcome);

            var defaultSearch = await useCases.SearchAsync(new CatalogSearchCriteria(
                suffix, null, null, null, null, null, null, null, IncludeInactive: false));
            Assert.Equal(CatalogOutcome.Succeeded, defaultSearch.Outcome);
            Assert.Single(defaultSearch.Value!, item => item.Id == productResult.Value);

            var includeInactiveSearch = await useCases.SearchAsync(new CatalogSearchCriteria(
                suffix, null, null, null, null, null, null, null, IncludeInactive: true));
            Assert.Equal(CatalogOutcome.Succeeded, includeInactiveSearch.Outcome);
            Assert.Equal(2, includeInactiveSearch.Value!.Count);

            var skuSearch = await useCases.SearchAsync(new CatalogSearchCriteria(
                null, null, null, null, $"  sku-a-{suffix.ToLowerInvariant()}  ", null, null, null, IncludeInactive: false));
            Assert.Equal(CatalogOutcome.Succeeded, skuSearch.Outcome);
            var matched = Assert.Single(skuSearch.Value!);
            Assert.Equal($"SKU-A-{suffix}", Assert.Single(matched.Variants).Sku);

            // Deterministic BIN2 + invariant upper-case keeps accented vs unaccented distinct and trims Unicode whitespace.
            var accentedCategory = await useCases.CreateCategoryAsync($"\tCafé-{suffix}\u00A0");
            Assert.Equal(CatalogOutcome.Succeeded, accentedCategory.Outcome);
            createdCategoryIds.Add(accentedCategory.Value);

            var unaccentedCategory = await useCases.CreateCategoryAsync($"Cafe-{suffix}");
            Assert.Equal(CatalogOutcome.Succeeded, unaccentedCategory.Outcome);
            createdCategoryIds.Add(unaccentedCategory.Value);

            var accentedConflict = await useCases.CreateCategoryAsync($"  CAFÉ-{suffix.ToUpperInvariant()}  ");
            Assert.Equal(CatalogOutcome.Conflict, accentedConflict.Outcome);

            var turkishVariantProduct = await useCases.CreateProductAsync(new CreateProductInput(
                $"Turkish-{suffix}",
                accentedCategory.Value,
                null,
                null,
                [new CreateVariantInput($"\tistanbul-{suffix}\u00A0", 50m, BaseUnitId: baseUnitId)]));
            Assert.Equal(CatalogOutcome.Succeeded, turkishVariantProduct.Outcome);
            createdProductIds.Add(turkishVariantProduct.Value);

            var turkishSkuConflict = await useCases.CreateProductAsync(new CreateProductInput(
                $"TurkishDup-{suffix}",
                accentedCategory.Value,
                null,
                null,
                [new CreateVariantInput($"ISTANBUL-{suffix.ToUpperInvariant()}", 50m, BaseUnitId: baseUnitId)]));
            Assert.Equal(CatalogOutcome.Conflict, turkishSkuConflict.Outcome);
        }
        finally
        {
            await CleanupCatalogDataAsync(provider, createdProductIds, createdCategoryIds, createdBrandIds);
        }
    }

    private static async Task<ServiceProvider> CreateValidatedProviderAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(Cat001SqlServerFactAttribute.ApprovedConnectionEnvironmentVariable);
        if (!Cat001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString))
        {
            throw new InvalidOperationException("The configured SQL Server target is not an approved isolated CAT-001 test database.");
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(connectionString!);
        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pending = await dbContext.Database.GetPendingMigrationsAsync();
        Assert.Empty(pending);

        return provider;
    }

    private static async Task CleanupCatalogDataAsync(
        ServiceProvider provider,
        IReadOnlyCollection<Guid> productIds,
        IReadOnlyCollection<Guid> categoryIds,
        IReadOnlyCollection<Guid> brandIds)
    {
        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (productIds.Count > 0)
        {
            await dbContext.ProductVariants
                .Where(variant => productIds.Contains(EF.Property<Guid>(variant, "ProductId")))
                .ExecuteDeleteAsync();

            await dbContext.Products
                .Where(product => productIds.Contains(product.Id))
                .ExecuteDeleteAsync();
        }

        if (categoryIds.Count > 0)
        {
            await dbContext.Categories
                .Where(category => categoryIds.Contains(category.Id))
                .ExecuteDeleteAsync();
        }

        if (brandIds.Count > 0)
        {
            await dbContext.Brands
                .Where(brand => brandIds.Contains(brand.Id))
                .ExecuteDeleteAsync();
        }
    }
}
