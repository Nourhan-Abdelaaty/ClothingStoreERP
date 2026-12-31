using ClothingStoreERP.Application.Catalog;

namespace ClothingStoreERP.IntegrationTests.Catalog;

internal static class CatalogTestBaseUnit
{
    public static async Task<Guid> EnsureActiveUnitIdAsync(
        ICatalogUseCases catalog,
        CancellationToken cancellationToken = default)
    {
        var list = await catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);
        if (list.Outcome == CatalogOutcome.Succeeded && list.Value is { Count: > 0 } existing)
        {
            return existing[0].Id;
        }

        var name = $"Piece-{Guid.NewGuid():N}"[..16];
        var created = await catalog.CreateUnitOfMeasureAsync(
            new CreateUnitOfMeasureInput(name, "pc", AllowFractions: false),
            cancellationToken);
        if (created.Outcome != CatalogOutcome.Succeeded)
        {
            throw new InvalidOperationException($"Failed to provision base unit for integration test: {created.Outcome}");
        }

        return created.Value;
    }
}
