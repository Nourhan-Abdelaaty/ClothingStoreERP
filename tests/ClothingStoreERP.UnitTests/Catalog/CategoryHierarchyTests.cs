using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class CategoryHierarchyTests
{
    [Fact]
    public void BuildPathLookup_ResolvesMultiLevelPaths()
    {
        var menId = Guid.NewGuid();
        var topsId = Guid.NewGuid();
        var poloId = Guid.NewGuid();
        var womenId = Guid.NewGuid();

        CategoryHierarchyNode[] nodes =
        [
            new(menId, "رجالي", null),
            new(topsId, "تيشيرتات", menId),
            new(poloId, "بولو", topsId),
            new(womenId, "حريمي", null)
        ];

        var paths = CategoryHierarchy.BuildPathLookup(nodes);

        Assert.Equal("رجالي", paths[menId]);
        Assert.Equal($"رجالي{CategoryHierarchy.PathSeparator}تيشيرتات", paths[topsId]);
        Assert.Equal($"رجالي{CategoryHierarchy.PathSeparator}تيشيرتات{CategoryHierarchy.PathSeparator}بولو", paths[poloId]);
        Assert.Equal("حريمي", paths[womenId]);
    }

    [Fact]
    public void ExpandWithDescendants_ReturnsSelfAndAllNestedChildren()
    {
        var rootId = Guid.NewGuid();
        var childAId = Guid.NewGuid();
        var grandChildAId = Guid.NewGuid();
        var childBId = Guid.NewGuid();
        var unrelatedId = Guid.NewGuid();

        CategoryHierarchyNode[] nodes =
        [
            new(rootId, "Men", null),
            new(childAId, "Shirts", rootId),
            new(grandChildAId, "Polo", childAId),
            new(childBId, "Pants", rootId),
            new(unrelatedId, "Women", null)
        ];

        var expanded = CategoryHierarchy.ExpandWithDescendants(nodes, [rootId]);

        Assert.Equal(4, expanded.Count);
        Assert.Contains(rootId, expanded);
        Assert.Contains(childAId, expanded);
        Assert.Contains(grandChildAId, expanded);
        Assert.Contains(childBId, expanded);
        Assert.DoesNotContain(unrelatedId, expanded);
    }

    [Fact]
    public void ExpandWithDescendants_HandlesCyclesSafely()
    {
        var aId = Guid.NewGuid();
        var bId = Guid.NewGuid();

        CategoryHierarchyNode[] nodes =
        [
            new(aId, "A", bId),
            new(bId, "B", aId)
        ];

        var expanded = CategoryHierarchy.ExpandWithDescendants(nodes, [aId]);

        Assert.Equal(2, expanded.Count);
        Assert.Contains(aId, expanded);
        Assert.Contains(bId, expanded);
    }

    [Fact]
    public void WithPathsAndHierarchy_OrdersParentsBeforeChildrenAndAllowsDuplicateLeafNames()
    {
        var menId = Guid.NewGuid();
        var womenId = Guid.NewGuid();
        var menPantsId = Guid.NewGuid();
        var womenPantsId = Guid.NewGuid();

        CatalogCategoryResult[] categories =
        [
            new(womenPantsId, "Pants", womenId, "Women"),
            new(menPantsId, "Pants", menId, "Men"),
            new(womenId, "Women", null, null),
            new(menId, "Men", null, null)
        ];

        var ordered = CategoryHierarchy.WithPathsAndHierarchy(categories);

        Assert.Equal([menId, menPantsId, womenId, womenPantsId], ordered.Select(c => c.Id).ToArray());
        Assert.Equal($"Men{CategoryHierarchy.PathSeparator}Pants", ordered[1].DisplayPath);
        Assert.Equal($"Women{CategoryHierarchy.PathSeparator}Pants", ordered[3].DisplayPath);
    }

    [Fact]
    public void Category_DuplicateNameAllowedUnderDifferentParents_ConceptuallySupported()
    {
        var men = Category.Create("Men");
        var women = Category.Create("Women");
        var menPants = Category.Create("Pants", men);
        var womenPants = Category.Create("Pants", women);

        Assert.NotEqual(menPants.Id, womenPants.Id);
        Assert.Equal(men.Id, menPants.Parent!.Id);
        Assert.Equal(women.Id, womenPants.Parent!.Id);
    }
}
