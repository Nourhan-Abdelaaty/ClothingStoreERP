using System.Security.Claims;
using ClothingStoreERP.Web.Navigation;

namespace ClothingStoreERP.UnitTests.Layout;

public sealed class SidebarNavigationTests
{
    [Fact]
    public void AnonymousPrincipalHasNoGroups()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.Empty(SidebarNavigation.Build(anonymous, "Home", "Index"));
        Assert.Empty(SidebarNavigation.Build(null, "Home", "Index"));
    }

    [Fact]
    public void AuthenticatedNonAdminHasMainGroupWithHomeOnly()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Home", "Index");

        var group = Assert.Single(groups);
        Assert.Equal("Navigation_MainGroup", group.LabelResourceKey);
        Assert.True(group.IsCurrent);
        var item = Assert.Single(group.Items);
        Assert.Equal("Navigation_Home", item.LabelResourceKey);
        Assert.Equal("Home", item.Controller);
        Assert.Equal("Index", item.Action);
        Assert.True(item.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeeCatalogGroupOnCatalogRoute()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Catalog", "Index");

        var group = Assert.Single(groups);
        Assert.False(group.IsCurrent);
        Assert.False(Assert.Single(group.Items).IsActive);
    }

    [Fact]
    public void AdminHasMainAndCatalogGroupsWithThreeEntries()
    {
        var user = CreateUser(admin: true);

        var groups = SidebarNavigation.Build(user, "Home", "Index");

        Assert.Equal(2, groups.Count);
        Assert.Equal("Navigation_MainGroup", groups[0].LabelResourceKey);
        Assert.Equal("Catalog_Title", groups[1].LabelResourceKey);
        Assert.False(groups[1].IsCurrent);
        Assert.Collection(
            groups[1].Items,
            item =>
            {
                Assert.Equal("Navigation_Catalog", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Index", item.Action);
            },
            item =>
            {
                Assert.Equal("Catalog_CategoriesTitle", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Categories", item.Action);
            },
            item =>
            {
                Assert.Equal("Catalog_BrandsTitle", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Brands", item.Action);
            });
    }

    [Theory]
    [InlineData("Index")]
    [InlineData("Details")]
    [InlineData("CreateProduct")]
    [InlineData("EditProduct")]
    [InlineData("AddVariant")]
    [InlineData("EditVariant")]
    public void CatalogProductActionsActivateProductsEntryOnly(string action)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", action);

        var catalogGroup = groups[1];
        Assert.True(catalogGroup.IsCurrent);
        Assert.Collection(
            catalogGroup.Items,
            item => Assert.True(item.IsActive),
            item => Assert.False(item.IsActive),
            item => Assert.False(item.IsActive));
        Assert.False(groups[0].Items[0].IsActive);

        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Categories", "Catalog_CategoriesTitle")]
    [InlineData("CreateCategory", "Catalog_CategoriesTitle")]
    [InlineData("EditCategory", "Catalog_CategoriesTitle")]
    [InlineData("Brands", "Catalog_BrandsTitle")]
    [InlineData("CreateBrand", "Catalog_BrandsTitle")]
    [InlineData("EditBrand", "Catalog_BrandsTitle")]
    public void CatalogSubPagesActivateTheirOwnEntry(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", action);

        var catalogGroup = groups[1];
        Assert.True(catalogGroup.IsCurrent);
        var active = Assert.Single(catalogGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void UnrelatedRouteHasNoActiveCatalogEntry()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", "UnknownAction");

        var catalogGroup = groups[1];
        Assert.False(catalogGroup.IsCurrent);
        Assert.DoesNotContain(catalogGroup.Items, item => item.IsActive);

        var homeGroups = SidebarNavigation.Build(CreateUser(admin: true), "Home", "Privacy");
        Assert.False(homeGroups[0].Items[0].IsActive);
        Assert.False(homeGroups[0].IsCurrent);
        Assert.DoesNotContain(homeGroups.SelectMany(group => group.Items), item => item.IsActive);
    }

    private static ClaimsPrincipal CreateUser(bool admin)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "layout-user") };
        if (admin)
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", ClaimTypes.Name, ClaimTypes.Role));
    }
}
