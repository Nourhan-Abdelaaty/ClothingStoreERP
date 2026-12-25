using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class ScreenPermissionsTests
{
    [Fact]
    public void Catalog_HasUniqueKeysAndExpectedGroups()
    {
        var allKeys = ScreenPermissionCatalog.AllKeys;
        Assert.NotEmpty(allKeys);
        Assert.Equal(allKeys.Count, allKeys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(allKeys, key => Assert.True(ScreenPermissionCatalog.IsValid(key)));
        Assert.False(ScreenPermissionCatalog.IsValid("screen.does.not.exist"));
    }

    [Fact]
    public void SidebarNavigation_FiltersByAllowedScreensAndHidesEmptyGroups()
    {
        var cashierUser = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "user-1"),
                new Claim(ClaimTypes.Role, "Cashier")
            ],
            "Test"));

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            ScreenPermissions.SalesPos,
            ScreenPermissions.SalesInvoices
        };

        var groups = SidebarNavigation.Build(cashierUser, "Sales", "Pos", allowed);
        var groupKeys = groups.Select(g => g.Key).ToList();

        Assert.DoesNotContain("main", groupKeys);
        Assert.Contains("sales", groupKeys);
        Assert.Contains("help", groupKeys);
        Assert.DoesNotContain("inventory", groupKeys);
        Assert.DoesNotContain("purchasing", groupKeys);
        Assert.DoesNotContain("catalog", groupKeys);
        Assert.DoesNotContain("accounting", groupKeys);
        Assert.DoesNotContain("reports", groupKeys);
        Assert.DoesNotContain("administration", groupKeys);

        var salesGroup = groups.Single(g => g.Key == "sales");
        Assert.Equal(2, salesGroup.Items.Count);
        Assert.Contains(salesGroup.Items, i => i.Action == "Pos");
        Assert.Contains(salesGroup.Items, i => i.Action == "Invoices");
    }

    [Fact]
    public void RolesController_EnforcesAdminRolesPermission_AndAntiForgery()
    {
        var type = typeof(RolesController);
        var attr = type.GetCustomAttribute<HasScreenPermissionAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(ScreenPermissions.AdminRoles, attr!.ScreenKey);

        var posts = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<HttpPostAttribute>() is not null)
            .ToList();
        Assert.NotEmpty(posts);
        Assert.All(posts, m => Assert.NotNull(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()));
    }

    [Fact]
    public void EveryControllerAction_HasExplicitAuthorizationMetadata()
    {
        var controllerTypes = typeof(RolesController).Assembly
            .GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        var unprotected = new List<string>();
        foreach (var type in controllerTypes)
        {
            var classHasAuth = type.GetCustomAttribute<AuthorizeAttribute>() is not null
                || type.GetCustomAttribute<AllowAnonymousAttribute>() is not null;

            var actions = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && m.GetCustomAttribute<NonActionAttribute>() is null)
                .Where(m => typeof(IActionResult).IsAssignableFrom(m.ReturnType)
                    || (m.ReturnType.IsGenericType && typeof(Task).IsAssignableFrom(m.ReturnType)));

            foreach (var action in actions)
            {
                var actionHasAuth = action.GetCustomAttribute<AuthorizeAttribute>() is not null
                    || action.GetCustomAttribute<AllowAnonymousAttribute>() is not null;

                if (!classHasAuth && !actionHasAuth)
                {
                    unprotected.Add($"{type.Name}.{action.Name}");
                }
            }
        }

        Assert.Empty(unprotected);
    }
}
