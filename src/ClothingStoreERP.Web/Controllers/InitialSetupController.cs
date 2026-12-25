using System.Security.Claims;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Route("seed")]
public sealed class InitialSetupController : Controller
{
    private readonly IInitialAdminSetupWorkflow _setupWorkflow;
    private readonly IDefaultWarehouseSetupWorkflow _warehouseWorkflow;
    private readonly IAccountingSeedProvisioner _accountingSeedProvisioner;
    private readonly IAccountingIntegrationSetupWorkflow _integrationSetupWorkflow;
    private readonly IAccountingUseCases _accountingUseCases;
    private readonly IAuthorizationService _authorizationService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public InitialSetupController(
        IInitialAdminSetupWorkflow setupWorkflow,
        IDefaultWarehouseSetupWorkflow warehouseWorkflow,
        IAccountingSeedProvisioner accountingSeedProvisioner,
        IAccountingIntegrationSetupWorkflow integrationSetupWorkflow,
        IAccountingUseCases accountingUseCases,
        IAuthorizationService authorizationService,
        IStringLocalizer<SharedResource> localizer)
    {
        _setupWorkflow = setupWorkflow;
        _warehouseWorkflow = warehouseWorkflow;
        _accountingSeedProvisioner = accountingSeedProvisioner;
        _integrationSetupWorkflow = integrationSetupWorkflow;
        _accountingUseCases = accountingUseCases;
        _authorizationService = authorizationService;
        _localizer = localizer;
    }

    [AllowAnonymous]
    [HttpGet("")]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = await BuildIndexModelAsync(cancellationToken);

        if (TempData["AccountingIntegrationSuccess"] is string successMsg)
        {
            model.AccountingIntegrationIsSuccess = true;
            model.AccountingIntegrationStatusMessage = successMsg;
        }
        else if (TempData["AccountingIntegrationError"] is string errorMsg)
        {
            model.AccountingIntegrationIsError = true;
            model.AccountingIntegrationStatusMessage = errorMsg;
        }

        return View("Index", model);
    }

    [AllowAnonymous]
    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> Create(InitialSetupViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            ClearPasswords(model);
            await PopulateSupportingSectionsAsync(model, cancellationToken);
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
            await PopulateSupportingSectionsAsync(model, cancellationToken, includeAdminAvailability: false);
            return View("Index", model);
        }

        model.CanCreateAdmin = result.Outcome != InitialAdminProvisioningOutcome.InvalidConfiguration;
        model.StatusMessage = _localizer["InitialSetup_ProvisioningFailure"].Value;
        await PopulateSupportingSectionsAsync(model, cancellationToken, includeAdminAvailability: false);
        return View("Index", model);
    }

    [AllowAnonymous]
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
        await ApplyAccountingIntegrationSectionAsync(model, cancellationToken);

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

    [AllowAnonymous]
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
        await ApplyAccountingIntegrationSectionAsync(model, cancellationToken);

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

    [HasScreenPermission(ScreenPermissions.AdminSystemSetup)]
    [HttpPost("cutover-date")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> SetCutoverDate(
        DateOnly cutoverDateInput,
        CancellationToken cancellationToken)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(currentUserId))
        {
            return Forbid();
        }

        var result = await _accountingUseCases.SetCutoverDateAsync(
            new SetCutoverDateInput(cutoverDateInput),
            currentUserId,
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["AccountingIntegrationSuccess"] = _localizer["Accounting_CutoverDateSaved"].Value;
        }
        else
        {
            var err = result.Errors?.FirstOrDefault();
            var localized = err is null ? null : _localizer[$"Accounting_Error_{err.Code}"];
            TempData["AccountingIntegrationError"] = localized is { ResourceNotFound: false }
                ? localized.Value
                : (!string.IsNullOrWhiteSpace(err?.Message) ? err.Message : _localizer["Accounting_Error_Generic"].Value);
        }

        return RedirectToAction(nameof(Index));
    }

    [HasScreenPermission(ScreenPermissions.AdminSystemSetup)]
    [HttpPost("accounting-integration")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("InitialSetup")]
    public async Task<IActionResult> ConfigureAccountingIntegration(
        AccountingIntegrationSetupFormModel form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(currentUserId))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            var invalidModel = await BuildIndexModelAsync(cancellationToken);
            invalidModel.AccountingIntegrationIsError = true;
            invalidModel.AccountingIntegrationStatusMessage = ResolveIntegrationModelStateError();
            invalidModel.IntegrationPurchasingActive = form.IntegrationPurchasingActive;
            invalidModel.IntegrationSalesActive = form.IntegrationSalesActive;
            invalidModel.IntegrationInventoryActive = form.IntegrationInventoryActive;
            invalidModel.IntegrationConfirmed = form.IntegrationConfirmed;
            invalidModel.IntegrationReason = form.IntegrationReason;
            return View("Index", invalidModel);
        }

        var result = await _integrationSetupWorkflow.UpdateFlagsAsync(
            new UpdateAccountingIntegrationFlagsInput(
                form.IntegrationPurchasingActive,
                form.IntegrationSalesActive,
                form.IntegrationInventoryActive,
                form.IntegrationRowVersionBase64,
                form.IntegrationConfirmed,
                form.IntegrationReason),
            currentUserId,
            cancellationToken);

        if (result.Outcome == AccountingIntegrationSetupOutcome.Forbidden)
        {
            return Forbid();
        }

        if (result.Succeeded)
        {
            TempData["AccountingIntegrationSuccess"] = form.IntegrationPurchasingActive
                ? _localizer["InitialSetup_Integration_Activated"].Value
                : _localizer["InitialSetup_Integration_Deactivated"].Value;
            return RedirectToAction(nameof(Index));
        }

        var model = await BuildIndexModelAsync(cancellationToken);
        model.AccountingIntegrationIsError = true;
        model.AccountingIntegrationStatusMessage = LocalizeIntegrationErrors(result.Errors);
        model.IntegrationPurchasingActive = form.IntegrationPurchasingActive;
        model.IntegrationSalesActive = form.IntegrationSalesActive;
        model.IntegrationInventoryActive = form.IntegrationInventoryActive;
        model.IntegrationConfirmed = false;
        model.IntegrationReason = form.IntegrationReason;
        return View("Index", model);
    }

    private async Task<InitialSetupViewModel> BuildIndexModelAsync(CancellationToken cancellationToken)
    {
        var model = new InitialSetupViewModel();
        await PopulateSupportingSectionsAsync(model, cancellationToken, includeAdminAvailability: true);
        return model;
    }

    private async Task PopulateSupportingSectionsAsync(
        InitialSetupViewModel model,
        CancellationToken cancellationToken,
        bool includeAdminAvailability = true)
    {
        if (includeAdminAvailability)
        {
            var availability = await _setupWorkflow.CheckAvailabilityAsync(cancellationToken);
            ApplyAvailability(model, availability);
        }

        var warehouseAvailability = await _warehouseWorkflow.CheckAvailabilityAsync(cancellationToken);
        var accountingAvailability = await _accountingSeedProvisioner.CheckAvailabilityAsync(cancellationToken);
        ApplyWarehouseAvailability(model, warehouseAvailability);
        ApplyAccountingAvailability(model, accountingAvailability);
        await ApplyAccountingIntegrationSectionAsync(model, cancellationToken);
    }

    private async Task ApplyAccountingIntegrationSectionAsync(
        InitialSetupViewModel model,
        CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            model.CanViewAccountingIntegration = false;
            return;
        }

        var authResult = await _authorizationService.AuthorizeAsync(User, "AdminOnly");
        if (!authResult.Succeeded)
        {
            model.CanViewAccountingIntegration = false;
            return;
        }

        model.CanViewAccountingIntegration = true;
        var readinessResult = await _integrationSetupWorkflow.GetReadinessAsync(cancellationToken);
        if (!readinessResult.Succeeded || readinessResult.Value is null)
        {
            model.AccountingIntegrationIsError = true;
            model.AccountingIntegrationStatusMessage = _localizer["InitialSetup_Integration_LoadFailure"].Value;
            return;
        }

        var r = readinessResult.Value;
        model.AccountingIntegrationReadiness = r;
        model.IntegrationPurchasingActive = r.IsPurchasingActive;
        model.IntegrationSalesActive = r.IsSalesActive;
        model.IntegrationInventoryActive = r.IsInventoryActive;
        model.IntegrationRowVersionBase64 = r.RowVersionBase64;
        model.CutoverDateInput = r.CutoverDate ?? DateOnly.FromDateTime(DateTime.Today);
        model.CanEditCutoverDate = r.HasSettingsRow
            && !r.IsPurchasingActive
            && !r.IsSalesActive
            && !r.IsInventoryActive
            && r.Modules.All(m => m.PostedJournalEntryCount == 0);
    }

    private string LocalizeIntegrationErrors(IReadOnlyList<AccountingIntegrationSetupError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            return _localizer["InitialSetup_Integration_Error_Generic"].Value;
        }

        var messages = new List<string>(errors.Count);
        foreach (var err in errors)
        {
            var localized = _localizer[$"InitialSetup_Integration_Error_{err.Code}"];
            var text = localized.ResourceNotFound
                ? _localizer["InitialSetup_Integration_Error_Generic"].Value
                : localized.Value;
            if (!messages.Contains(text, StringComparer.Ordinal))
            {
                messages.Add(text);
            }
        }

        return string.Join(" ", messages);
    }

    private string ResolveIntegrationModelStateError()
    {
        if (ModelState.TryGetValue(nameof(AccountingIntegrationSetupFormModel.IntegrationReason), out var reasonState)
            && reasonState.Errors.Count > 0)
        {
            return _localizer["InitialSetup_Integration_Error_ReasonTooLong"].Value;
        }

        if (ModelState.TryGetValue(nameof(AccountingIntegrationSetupFormModel.IntegrationRowVersionBase64), out var versionState)
            && versionState.Errors.Count > 0)
        {
            return _localizer["InitialSetup_Integration_Error_ConcurrencyConflict"].Value;
        }

        return _localizer["InitialSetup_Integration_Error_Generic"].Value;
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
