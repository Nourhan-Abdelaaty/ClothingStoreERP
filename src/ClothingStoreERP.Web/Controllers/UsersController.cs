using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[HasScreenPermission(ScreenPermissions.AdminUsers)]
public sealed class UsersController : Controller
{
    private readonly IUserManagementWorkflow _users;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public UsersController(
        IUserManagementWorkflow users,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(localizer);

        _users = users;
        _localizer = localizer;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var result = await _users.GetUsersAsync(cancellationToken);
        var model = new UserListViewModel
        {
            CurrentUserId = GetCurrentUserId()
        };

        if (result.Succeeded && result.Value is not null)
        {
            model.Users = result.Value;
        }
        else
        {
            AddUserErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        return View(new CreateUserViewModel
        {
            AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            model.AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken);
            model.Password = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        var result = await _users.CreateAdminUserAsync(
            new CreateAdminUserInput(model.UserName, model.Email, model.Password, model.RoleId),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Users_UserCreatedSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        model.AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken);
        ClearPasswords(model);
        AddUserErrors(result.Errors, mapPasswordFieldTo: nameof(CreateUserViewModel.Password));
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id, CancellationToken cancellationToken)
    {
        var result = await _users.GetUserAsync(id, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            TempData["Error"] = _localizer["Users_Error_NotFound"].Value;
            return RedirectToAction(nameof(Index));
        }

        return View(new EditUserViewModel
        {
            UserId = result.Value.Id,
            UserName = result.Value.UserName,
            Email = result.Value.Email ?? string.Empty,
            RoleId = result.Value.RoleId ?? string.Empty,
            AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditUserViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            model.AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken);
            var userInfo = await _users.GetUserAsync(model.UserId, cancellationToken);
            if (userInfo.Succeeded && userInfo.Value is not null)
            {
                model.UserName = userInfo.Value.UserName;
            }
            return View(model);
        }

        var result = await _users.UpdateUserAsync(
            new UpdateUserInput(model.UserId, model.Email, model.RoleId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Users_UserUpdatedSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        model.AvailableRoles = await _users.GetRolesForSelectionAsync(cancellationToken);
        var current = await _users.GetUserAsync(model.UserId, cancellationToken);
        if (current.Succeeded && current.Value is not null)
        {
            model.UserName = current.Value.UserName;
        }
        AddUserErrors(result.Errors);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(string id, bool isActive, CancellationToken cancellationToken)
    {
        var result = await _users.SetUserActiveAsync(id, isActive, GetCurrentUserId(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer[isActive ? "Users_UserActivatedSuccess" : "Users_UserDeactivatedSuccess"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string id, CancellationToken cancellationToken)
    {
        if (string.Equals(id, GetCurrentUserId(), StringComparison.Ordinal))
        {
            TempData["Info"] = _localizer["Users_UseChangePasswordForSelf"].Value;
            return RedirectToAction("ChangePassword", "Account");
        }

        var result = await _users.GetUserAsync(id, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            TempData["Error"] = _localizer["Users_Error_NotFound"].Value;
            return RedirectToAction(nameof(Index));
        }

        return View(new ResetUserPasswordViewModel
        {
            UserId = result.Value.Id,
            UserName = result.Value.UserName,
            Email = result.Value.Email,
            IsCurrentlyLockedOut = result.Value.IsLockedOut,
            UnlockAccount = result.Value.IsLockedOut
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetUserPasswordViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.Equals(model.UserId, GetCurrentUserId(), StringComparison.Ordinal))
        {
            TempData["Info"] = _localizer["Users_UseChangePasswordForSelf"].Value;
            return RedirectToAction("ChangePassword", "Account");
        }

        if (!ModelState.IsValid)
        {
            await PopulateResetContextAsync(model, cancellationToken);
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        var result = await _users.ResetPasswordAsync(
            new ResetUserPasswordInput(model.UserId, model.NewPassword, model.UnlockAccount),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Users_PasswordResetSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        if (result.Errors?.Any(e => e.Code == "UseChangePasswordForSelf") == true)
        {
            TempData["Info"] = _localizer["Users_UseChangePasswordForSelf"].Value;
            return RedirectToAction("ChangePassword", "Account");
        }

        ClearPasswords(model);
        AddUserErrors(result.Errors);
        await PopulateResetContextAsync(model, cancellationToken);
        return View(model);
    }

    private async Task PopulateResetContextAsync(ResetUserPasswordViewModel model, CancellationToken cancellationToken)
    {
        var userResult = await _users.GetUserAsync(model.UserId, cancellationToken);
        if (userResult.Succeeded && userResult.Value is not null)
        {
            model.UserName = userResult.Value.UserName;
            model.Email = userResult.Value.Email;
            model.IsCurrentlyLockedOut = userResult.Value.IsLockedOut;
        }
    }

    private void ClearPasswords(CreateUserViewModel model)
    {
        ModelState.Remove(nameof(CreateUserViewModel.Password));
        ModelState.Remove(nameof(CreateUserViewModel.ConfirmPassword));
        model.Password = string.Empty;
        model.ConfirmPassword = string.Empty;
    }

    private void ClearPasswords(ResetUserPasswordViewModel model)
    {
        ModelState.Remove(nameof(ResetUserPasswordViewModel.NewPassword));
        ModelState.Remove(nameof(ResetUserPasswordViewModel.ConfirmPassword));
        model.NewPassword = string.Empty;
        model.ConfirmPassword = string.Empty;
    }

    private string GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private void AddUserErrors(IReadOnlyList<UserManagementError>? errors, string? mapPasswordFieldTo = null)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Users_Error_Generic"].Value);
            return;
        }

        foreach (var error in errors)
        {
            var field = error.Field ?? string.Empty;
            if (mapPasswordFieldTo is not null && error.Code == "PasswordPolicy")
            {
                field = mapPasswordFieldTo;
            }

            ModelState.AddModelError(field, LocalizeError(error));
        }
    }

    private string LocalizeFirstError(IReadOnlyList<UserManagementError>? errors) =>
        errors is { Count: > 0 }
            ? LocalizeError(errors[0])
            : _localizer["Users_Error_Generic"].Value;

    private string LocalizeError(UserManagementError error) =>
        error.Code switch
        {
            "NotFound" => _localizer["Users_Error_NotFound"].Value,
            "DuplicateUserName" => _localizer["Users_Error_DuplicateUserName"].Value,
            "DuplicateEmail" => _localizer["Users_Error_DuplicateEmail"].Value,
            "SelfDeactivation" => _localizer["Users_Error_SelfDeactivation"].Value,
            "LastActiveAdmin" => _localizer["Users_Error_LastActiveAdmin"].Value,
            "PasswordMismatch" => _localizer["Users_Error_PasswordMismatch"].Value,
            "PasswordPolicy" => _localizer["Users_Error_PasswordPolicy"].Value,
            "RoleMissing" => _localizer["Users_Error_RoleMissing"].Value,
            "ValidationRequired" => _localizer["Users_Error_ValidationRequired"].Value,
            "UseChangePasswordForSelf" => _localizer["Users_UseChangePasswordForSelf"].Value,
            "LockTimeout" => _localizer["Users_Error_LockTimeout"].Value,
            "LockFailed" => _localizer["Users_Error_Generic"].Value,
            "UnlockFailed" => _localizer["Users_Error_UnlockFailed"].Value,
            _ => _localizer["Users_Error_Generic"].Value
        };
}
