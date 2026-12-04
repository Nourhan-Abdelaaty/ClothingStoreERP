using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClothingStoreERP.Web.Controllers;

[AllowAnonymous]
[Route("seed")]
public sealed class InitialSetupController : Controller
{
    private readonly IInitialAdminSetupWorkflow _setupWorkflow;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public InitialSetupController(IInitialAdminSetupWorkflow setupWorkflow, IStringLocalizer<SharedResource> localizer)
    {
        _setupWorkflow = setupWorkflow;
        _localizer = localizer;
    }

    [HttpGet("")]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var availability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
        return View("Index", CreateViewModel(availability));
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> Create(InitialSetupViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            ClearPasswords(model);
            var availability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
            ApplyAvailability(model, availability);
            return View("Index", model);
        }

        var result = await _setupWorkflow.ProvisionAsync(model.Username, model.Password, cancellationToken);
        ClearPasswords(model);
        if (result.Outcome == InitialAdminProvisioningOutcome.Created)
        {
            TempData["InitialSetupSuccess"] = _localizer["InitialSetup_Created"].Value;
            return RedirectToAction("Login", "Account");
        }

        if (result.Outcome is InitialAdminProvisioningOutcome.NoOp or InitialAdminProvisioningOutcome.Conflict)
        {
            model.CanCreateAdmin = false;
            model.StatusMessage = _localizer["InitialSetup_ExistingUsers"].Value;
            return View("Index", model);
        }

        model.CanCreateAdmin = result.Outcome != InitialAdminProvisioningOutcome.InvalidConfiguration;
        model.StatusMessage = _localizer["InitialSetup_ProvisioningFailure"].Value;
        return View("Index", model);
    }

    private InitialSetupViewModel CreateViewModel(InitialAdminSetupAvailability availability)
    {
        var model = new InitialSetupViewModel();
        ApplyAvailability(model, availability);
        return model;
    }

    private void ApplyAvailability(
        InitialSetupViewModel model,
        InitialAdminSetupAvailability availability)
    {
        model.CanCreateAdmin = availability == InitialAdminSetupAvailability.Available;
        model.StatusMessage = availability switch
        {
            InitialAdminSetupAvailability.UsersExist => _localizer["InitialSetup_ExistingUsers"].Value,
            InitialAdminSetupAvailability.Failure => _localizer["InitialSetup_StatusFailure"].Value,
            _ => null
        };
    }

    private void ClearPasswords(InitialSetupViewModel model)
    {
        model.Password = string.Empty;
        model.ConfirmPassword = string.Empty;
        ModelState.SetModelValue(nameof(model.Password), string.Empty, string.Empty);
        ModelState.SetModelValue(nameof(model.ConfirmPassword), string.Empty, string.Empty);
    }
}
