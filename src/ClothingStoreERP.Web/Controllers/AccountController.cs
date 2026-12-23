using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.Web.Controllers;

public sealed class AccountController : Controller
{
    private readonly IAuthenticationWorkflow _authenticationWorkflow;
    private readonly IUserManagementWorkflow _userManagementWorkflow;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public AccountController(
        IAuthenticationWorkflow authenticationWorkflow,
        IUserManagementWorkflow userManagementWorkflow,
        IStringLocalizer<SharedResource> localizer)
    {
        _authenticationWorkflow = authenticationWorkflow;
        _userManagementWorkflow = userManagementWorkflow;
        _localizer = localizer;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel
        {
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null
        });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        model.ReturnUrl = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : null;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _authenticationWorkflow.SignInAsync(
            model.Identifier,
            model.Password,
            cancellationToken);
        if (result.Outcome != AuthenticationOutcome.Succeeded)
        {
            ModelState.AddModelError(string.Empty, _localizer["Login_GenericFailure"]);
            ModelState.Remove(nameof(LoginViewModel.Password));
            model.Password = string.Empty;
            return View(model);
        }

        if (!string.IsNullOrEmpty(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await _authenticationWorkflow.SignOutAsync(cancellationToken);
        return RedirectToAction(nameof(Login));
    }

    [Authorize]
    [HttpGet]
    public IActionResult ChangePassword()
    {
        return View(new ChangePasswordViewModel());
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            model.CurrentPassword = string.Empty;
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var result = await _userManagementWorkflow.ChangeOwnPasswordAsync(
            userId,
            model.CurrentPassword,
            model.NewPassword,
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Account_ChangePasswordSuccess"].Value;
            return RedirectToAction(nameof(ChangePassword));
        }

        ClearChangePasswords(model);

        if (result.Errors is { Count: > 0 })
        {
            foreach (var error in result.Errors)
            {
                var message = error.Code switch
                {
                    "PasswordMismatch" => _localizer["Users_Error_PasswordMismatch"].Value,
                    "PasswordPolicy" => _localizer["Users_Error_PasswordPolicy"].Value,
                    "NotFound" => _localizer["Users_Error_NotFound"].Value,
                    _ => _localizer["Users_Error_Generic"].Value
                };
                ModelState.AddModelError(error.Field ?? string.Empty, message);
            }
        }
        else
        {
            ModelState.AddModelError(string.Empty, _localizer["Users_Error_Generic"].Value);
        }

        return View(model);
    }

    private void ClearChangePasswords(ChangePasswordViewModel model)
    {
        ModelState.Remove(nameof(ChangePasswordViewModel.CurrentPassword));
        ModelState.Remove(nameof(ChangePasswordViewModel.NewPassword));
        ModelState.Remove(nameof(ChangePasswordViewModel.ConfirmPassword));
        model.CurrentPassword = string.Empty;
        model.NewPassword = string.Empty;
        model.ConfirmPassword = string.Empty;
    }

    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        var reExecuteFeature = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        if (reExecuteFeature is not null && reExecuteFeature.OriginalStatusCode != StatusCodes.Status403Forbidden)
        {
            Response.StatusCode = reExecuteFeature.OriginalStatusCode;
            return new EmptyResult();
        }

        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }
}
