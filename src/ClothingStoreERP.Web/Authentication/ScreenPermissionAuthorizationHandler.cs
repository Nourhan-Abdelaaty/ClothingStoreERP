using ClothingStoreERP.Application.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace ClothingStoreERP.Web.Authentication;

public sealed class ScreenPermissionAuthorizationHandler : AuthorizationHandler<ScreenPermissionRequirement>
{
    private readonly IScreenPermissionService _screenPermissions;

    public ScreenPermissionAuthorizationHandler(IScreenPermissionService screenPermissions)
    {
        ArgumentNullException.ThrowIfNull(screenPermissions);
        _screenPermissions = screenPermissions;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ScreenPermissionRequirement requirement)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var hasAccess = requirement.ScreenKeys.Count == 1
            ? await _screenPermissions.HasScreenAsync(context.User, requirement.ScreenKeys[0])
            : await _screenPermissions.HasAnyScreenAsync(context.User, requirement.ScreenKeys);

        if (hasAccess)
        {
            context.Succeed(requirement);
        }
    }
}
