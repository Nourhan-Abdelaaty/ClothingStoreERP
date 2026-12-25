using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[HasScreenPermission(ScreenPermissions.AdminRoles)]
public sealed class RolesController : Controller
{
    private readonly IRoleManagementWorkflow _roles;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public RolesController(
        IRoleManagementWorkflow roles,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(localizer);

        _roles = roles;
        _localizer = localizer;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var result = await _roles.GetRolesAsync(cancellationToken);
        var model = new RoleListViewModel
        {
            Roles = result.Succeeded && result.Value is not null ? result.Value : []
        };

        if (!result.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new RoleFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoleFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ScreenGroups = ScreenPermissionCatalog.Groups;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _roles.CreateRoleAsync(
            new CreateRoleInput(model.Name, model.Description, model.SelectedScreens ?? []),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Roles_CreatedSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        AddRoleErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id, CancellationToken cancellationToken)
    {
        var result = await _roles.GetRoleAsync(id, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            TempData["Error"] = _localizer["Roles_Error_NotFound"].Value;
            return RedirectToAction(nameof(Index));
        }

        return View(new RoleFormViewModel
        {
            RoleId = result.Value.Id,
            Name = result.Value.Name,
            Description = result.Value.Description,
            IsSystemRole = result.Value.IsSystemRole,
            SelectedScreens = result.Value.ScreenKeys.ToList(),
            ScreenGroups = ScreenPermissionCatalog.Groups
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RoleFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ScreenGroups = ScreenPermissionCatalog.Groups;

        if (string.IsNullOrWhiteSpace(model.RoleId))
        {
            TempData["Error"] = _localizer["Roles_Error_NotFound"].Value;
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _roles.UpdateRoleAsync(
            new UpdateRoleInput(model.RoleId, model.Name, model.Description, model.SelectedScreens ?? []),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Roles_UpdatedSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        AddRoleErrors(result.Errors);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        var result = await _roles.DeleteRoleAsync(id, cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Roles_DeletedSuccess"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Index));
    }

    private void AddRoleErrors(IReadOnlyList<UserManagementError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Users_Error_Generic"].Value);
            return;
        }

        foreach (var error in errors)
        {
            ModelState.AddModelError(error.Field ?? string.Empty, LocalizeError(error));
        }
    }

    private string LocalizeFirstError(IReadOnlyList<UserManagementError>? errors) =>
        errors is { Count: > 0 }
            ? LocalizeError(errors[0])
            : _localizer["Users_Error_Generic"].Value;

    private string LocalizeError(UserManagementError error) =>
        error.Code switch
        {
            "RoleNotFound" => _localizer["Roles_Error_NotFound"].Value,
            "DuplicateRoleName" => _localizer["Roles_Error_DuplicateName"].Value,
            "SystemRoleProtected" => _localizer["Roles_Error_SystemRoleProtected"].Value,
            "RoleInUse" => _localizer["Roles_Error_RoleInUse"].Value,
            "ValidationRequired" => _localizer["Users_Error_ValidationRequired"].Value,
            _ => _localizer["Users_Error_Generic"].Value
        };
}
