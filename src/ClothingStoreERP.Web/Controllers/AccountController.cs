using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.Web.Controllers;

public sealed class AccountController : Controller
{
    private const string GenericLoginFailureMessage = "Unable to sign in with those details.";

    private readonly IAuthenticationWorkflow _authenticationWorkflow;

    public AccountController(IAuthenticationWorkflow authenticationWorkflow)
    {
        _authenticationWorkflow = authenticationWorkflow;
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
            ModelState.AddModelError(string.Empty, GenericLoginFailureMessage);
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
