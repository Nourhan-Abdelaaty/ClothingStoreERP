using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using Microsoft.EntityFrameworkCore;

namespace ClothingStoreERP.Infrastructure.Catalog;

internal static class CategoryHierarchyQueries
{
    public static async Task<IReadOnlyList<CategoryHierarchyNode>> LoadActiveNodesAsync(
        ApplicationDbContext dbContext,
        CancellationToken cancellationToken)
    {
        return await dbContext.Categories
            .AsNoTracking()
            .Where(category => !category.IsDeleted)
            .Select(category => new CategoryHierarchyNode(
                category.Id,
                category.Name,
                EF.Property<Guid?>(category, CatalogModelConstants.ParentCategoryIdColumn)))
            .ToListAsync(cancellationToken);
    }
}
