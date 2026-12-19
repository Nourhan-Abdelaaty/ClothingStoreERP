using System.Security.Claims;

namespace ClothingStoreERP.Web.Navigation;

public sealed record SidebarNavigationItem(
    string LabelResourceKey,
    string Controller,
    string Action,
    bool IsActive);

public sealed record SidebarNavigationGroup(
    string LabelResourceKey,
    IReadOnlyList<SidebarNavigationItem> Items,
    bool IsCurrent);

public static class SidebarNavigation
{
    private const string AdminRole = "Admin";

    private static readonly string[] ProductActions =
    [
        "Index",
        "Details",
        "CreateProduct",
        "EditProduct",
        "AddVariant",
        "EditVariant"
    ];

    private static readonly string[] CategoryActions =
    [
        "Categories",
        "CreateCategory",
        "EditCategory"
    ];

    private static readonly string[] BrandActions =
    [
        "Brands",
        "CreateBrand",
        "EditBrand"
    ];

    public static IReadOnlyList<SidebarNavigationGroup> Build(
        ClaimsPrincipal? user,
        string? controller,
        string? action)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        var controllerName = controller ?? string.Empty;
        var actionName = action ?? string.Empty;

        var homeItem = new SidebarNavigationItem(
            "Navigation_Home",
            "Home",
            "Index",
            IsAction(controllerName, actionName, "Home", "Index"));

        var groups = new List<SidebarNavigationGroup>
        {
            new("Navigation_MainGroup", [homeItem], homeItem.IsActive)
        };

        if (user.IsInRole(AdminRole))
        {
            var catalogItems = new List<SidebarNavigationItem>
            {
                new(
                    "Navigation_Catalog",
                    "Catalog",
                    "Index",
                    IsCatalogProductAction(controllerName, actionName)),
                new(
                    "Catalog_CategoriesTitle",
                    "Catalog",
                    "Categories",
                    IsCatalogAction(controllerName, actionName, CategoryActions)),
                new(
                    "Catalog_BrandsTitle",
                    "Catalog",
                    "Brands",
                    IsCatalogAction(controllerName, actionName, BrandActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Catalog_Title",
                catalogItems,
                catalogItems.Any(item => item.IsActive)));
        }

        return groups;
    }

    public static string GetIconName(SidebarNavigationItem item)
    {
        return (item.Controller, item.Action) switch
        {
            ("Home", "Index") => "home",
            ("Catalog", "Index") => "products",
            ("Catalog", "Categories") => "categories",
            ("Catalog", "Brands") => "brands",
            _ => "dot"
        };
    }

    private static bool IsCatalogProductAction(string controller, string action)
    {
        return IsCatalogAction(controller, action, ProductActions);
    }

    private static bool IsCatalogAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Catalog", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsAction(string controller, string action, string expectedController, string expectedAction)
    {
        return string.Equals(controller, expectedController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(action, expectedAction, StringComparison.OrdinalIgnoreCase);
    }
}
