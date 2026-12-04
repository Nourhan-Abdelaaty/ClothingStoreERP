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
    private readonly IStringLocalizer<SharedResource> _localizer;

    public AccountController(IAuthenticationWorkflow authenticationWorkflow, IStringLocalizer<SharedResource> localizer)
    {
        _authenticationWorkflow = authenticationWorkflow;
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
