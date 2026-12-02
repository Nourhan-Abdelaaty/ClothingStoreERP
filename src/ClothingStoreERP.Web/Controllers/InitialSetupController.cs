using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClothingStoreERP.Web.Controllers;

[AllowAnonymous]
[Route("seed")]
public sealed class InitialSetupController : Controller
{
    private const string ExistingUsersMessage = "Initial setup is unavailable. Users already exist in the system.";
    private const string AvailabilityFailureMessage = "Initial setup status could not be verified. Please check the database connection.";
    private const string ProvisioningFailureMessage = "Initial setup could not be completed. Please try again later.";
    private readonly IInitialAdminSetupWorkflow _setupWorkflow;

    public InitialSetupController(IInitialAdminSetupWorkflow setupWorkflow)
    {
        _setupWorkflow = setupWorkflow;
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
            TempData["InitialSetupSuccess"] = "The Admin account was created. You can now sign in.";
            return RedirectToAction("Login", "Account");
        }

        if (result.Outcome is InitialAdminProvisioningOutcome.NoOp or InitialAdminProvisioningOutcome.Conflict)
        {
            model.CanCreateAdmin = false;
            model.StatusMessage = ExistingUsersMessage;
            return View("Index", model);
        }

        model.CanCreateAdmin = result.Outcome != InitialAdminProvisioningOutcome.InvalidConfiguration;
        model.StatusMessage = ProvisioningFailureMessage;
        return View("Index", model);
    }

    private static InitialSetupViewModel CreateViewModel(InitialAdminSetupAvailability availability)
    {
        var model = new InitialSetupViewModel();
        ApplyAvailability(model, availability);
        return model;
    }

    private static void ApplyAvailability(
        InitialSetupViewModel model,
        InitialAdminSetupAvailability availability)
    {
        model.CanCreateAdmin = availability == InitialAdminSetupAvailability.Available;
        model.StatusMessage = availability switch
        {
            InitialAdminSetupAvailability.UsersExist => ExistingUsersMessage,
            InitialAdminSetupAvailability.Failure => AvailabilityFailureMessage,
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
