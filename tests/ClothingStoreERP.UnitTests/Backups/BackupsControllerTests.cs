using System.Reflection;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.UnitTests.Backups;

public sealed class BackupsControllerTests
{
    [Fact]
    public void BackupsController_EnforcesAdminBackupsPermission_AndAntiForgeryOnPosts()
    {
        var type = typeof(BackupsController);
        var attr = type.GetCustomAttribute<HasScreenPermissionAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(ScreenPermissions.AdminBackups, attr!.ScreenKey);

        var posts = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<HttpPostAttribute>() is not null)
            .ToList();

        Assert.Equal(3, posts.Count);
        Assert.All(posts, m => Assert.NotNull(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()));
    }
}
