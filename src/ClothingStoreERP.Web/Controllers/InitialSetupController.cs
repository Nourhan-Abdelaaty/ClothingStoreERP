using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Inventory;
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
    private readonly IDefaultWarehouseSetupWorkflow _warehouseWorkflow;
    private readonly IAccountingSeedProvisioner _accountingSeedProvisioner;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public InitialSetupController(
        IInitialAdminSetupWorkflow setupWorkflow,
        IDefaultWarehouseSetupWorkflow warehouseWorkflow,
        IAccountingSeedProvisioner accountingSeedProvisioner,
        IStringLocalizer<SharedResource> localizer)
    {
        _setupWorkflow = setupWorkflow;
        _warehouseWorkflow = warehouseWorkflow;
        _accountingSeedProvisioner = accountingSeedProvisioner;
        _localizer = localizer;
    }

    [HttpGet("")]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var availability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
        var warehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
        var accountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
        return View("Index", CreateViewModel(availability, warehouseAvailability, accountingAvailability));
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
            var warehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
            var accountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
            ApplyAvailability(model, availability);
            ApplyWarehouseAvailability(model, warehouseAvailability);
            ApplyAccountingAvailability(model, accountingAvailability);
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
            var warehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
            var accountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
            ApplyWarehouseAvailability(model, warehouseAvailability);
            ApplyAccountingAvailability(model, accountingAvailability);
            return View("Index", model);
        }

        model.CanCreateAdmin = result.Outcome != InitialAdminProvisioningOutcome.InvalidConfiguration;
        model.StatusMessage = _localizer["InitialSetup_ProvisioningFailure"].Value;
        var currentWarehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
        var currentAccountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
        ApplyWarehouseAvailability(model, currentWarehouseAvailability);
        ApplyAccountingAvailability(model, currentAccountingAvailability);
        return View("Index", model);
    }

    [HttpPost("warehouse")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> ProvisionDefaultWarehouse(CancellationToken cancellationToken)
    {
        var adminAvailability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
        var accountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
        var result = await _warehouseWorkflow.ProvisionAsync(cancellationToken);
        var model = new InitialSetupViewModel();
        ApplyAvailability(model, adminAvailability);
        ApplyAccountingAvailability(model, accountingAvailability);

        switch (result.Outcome)
        {
            case DefaultWarehouseProvisioningOutcome.Created:
                model.CanProvisionDefaultWarehouse = false;
                model.DefaultWarehouseIsSuccess = true;
                model.DefaultWarehouseStatusMessage = _localizer["InitialSetup_DefaultWarehouseCreated"].Value;
                break;
            case DefaultWarehouseProvisioningOutcome.NoOp:
            case DefaultWarehouseProvisioningOutcome.Conflict:
                model.CanProvisionDefaultWarehouse = false;
                model.DefaultWarehouseStatusMessage = _localizer["InitialSetup_DefaultWarehouseExists"].Value;
                break;
            default:
                model.CanProvisionDefaultWarehouse = true;
                model.DefaultWarehouseIsError = true;
                model.DefaultWarehouseStatusMessage = _localizer["InitialSetup_DefaultWarehouseProvisionFailure"].Value;
                break;
        }

        return View("Index", model);
    }

    [HttpPost("accounting")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> ProvisionAccountingFoundation(CancellationToken cancellationToken)
    {
        var adminAvailability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
        var warehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
        var result = await _accountingSeedProvisioner.ProvisionAsync(performedByUserId: null, cancellationToken);
        var model = new InitialSetupViewModel();
        ApplyAvailability(model, adminAvailability);
        ApplyWarehouseAvailability(model, warehouseAvailability);

        switch (result.Outcome)
        {
            case AccountingSeedOutcome.Seeded:
                model.CanProvisionAccountingSeed = false;
                model.AccountingSeedIsSuccess = true;
                model.AccountingSeedStatusMessage = _localizer["InitialSetup_AccountingSeedCreated"].Value;
                break;
            case AccountingSeedOutcome.NoOp:
                model.CanProvisionAccountingSeed = false;
                model.AccountingSeedStatusMessage = _localizer["InitialSetup_AccountingSeedExists"].Value;
                break;
            case AccountingSeedOutcome.Conflict:
                model.CanProvisionAccountingSeed = true;
                model.AccountingSeedIsError = true;
                model.AccountingSeedStatusMessage = _localizer["InitialSetup_AccountingSeedAdminRequired"].Value;
                break;
            default:
                model.CanProvisionAccountingSeed = true;
                model.AccountingSeedIsError = true;
                model.AccountingSeedStatusMessage = _localizer["InitialSetup_AccountingSeedFailure"].Value;
                break;
        }

        return View("Index", model);
    }

    private InitialSetupViewModel CreateViewModel(
        InitialAdminSetupAvailability availability,
        DefaultWarehouseSetupAvailability warehouseAvailability,
        AccountingSeedAvailability accountingAvailability)
    {
        var model = new InitialSetupViewModel();
        ApplyAvailability(model, availability);
        ApplyWarehouseAvailability(model, warehouseAvailability);
        ApplyAccountingAvailability(model, accountingAvailability);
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

    private void ApplyWarehouseAvailability(
        InitialSetupViewModel model,
        DefaultWarehouseSetupAvailability availability)
    {
        model.CanProvisionDefaultWarehouse = availability == DefaultWarehouseSetupAvailability.Available;
        model.DefaultWarehouseIsError = availability == DefaultWarehouseSetupAvailability.Failure;
        model.DefaultWarehouseIsSuccess = false;
        model.DefaultWarehouseStatusMessage = availability switch
        {
            DefaultWarehouseSetupAvailability.Available => _localizer["InitialSetup_DefaultWarehouseAvailable"].Value,
            DefaultWarehouseSetupAvailability.Exists => _localizer["InitialSetup_DefaultWarehouseExists"].Value,
            DefaultWarehouseSetupAvailability.Failure => _localizer["InitialSetup_DefaultWarehouseStatusFailure"].Value,
            _ => null
        };
    }

    private void ApplyAccountingAvailability(
        InitialSetupViewModel model,
        AccountingSeedAvailability availability)
    {
        model.CanProvisionAccountingSeed = availability == AccountingSeedAvailability.Available;
        model.AccountingSeedIsError = availability == AccountingSeedAvailability.Failure;
        model.AccountingSeedIsSuccess = false;
        model.AccountingSeedStatusMessage = availability switch
        {
            AccountingSeedAvailability.Available => _localizer["InitialSetup_AccountingSeedAvailable"].Value,
            AccountingSeedAvailability.AlreadySeeded => _localizer["InitialSetup_AccountingSeedExists"].Value,
            AccountingSeedAvailability.Failure => _localizer["InitialSetup_AccountingSeedFailure"].Value,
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
