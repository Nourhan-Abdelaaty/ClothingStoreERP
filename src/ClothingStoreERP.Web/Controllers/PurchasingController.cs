using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using System.Globalization;
using System.Security.Claims;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using ClothingStoreERP.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class PurchasingController : Controller
{
    private const string DefaultWarehouseMissingCode = "DefaultWarehouseMissing";

    private readonly IPurchasingUseCases _purchasing;
    private readonly ICatalogUseCases _catalog;
    private readonly IInventoryUseCases _inventory;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IPurchasingExcelService _excelService;
    private readonly IScreenPermissionService? _screenPermissions;

    public PurchasingController(
        IPurchasingUseCases purchasing,
        ICatalogUseCases catalog,
        IInventoryUseCases inventory,
        IStringLocalizer<SharedResource> localizer,
        IPurchasingExcelService? excelService = null,
        IScreenPermissionService? screenPermissions = null)
    {
        ArgumentNullException.ThrowIfNull(purchasing);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(localizer);

        _purchasing = purchasing;
        _catalog = catalog;
        _inventory = inventory;
        _localizer = localizer;
        _excelService = excelService ?? new PurchasingExcelService();
        _screenPermissions = screenPermissions;
    }

    // --- Suppliers ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> Suppliers(SupplierSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        var result = await _purchasing.SearchSuppliersAsync(
            new SupplierSearchCriteria(model.Name, model.IsActive, pageNumber, pageSize),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public IActionResult CreateSupplier()
    {
        return View(new SupplierFormViewModel());
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> CreateSupplier(SupplierFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = GetCurrentUserId();
        var result = await _purchasing.CreateSupplierAsync(
            new CreateSupplierInput(model.Name, model.Phone, model.Email, model.Address, model.Notes),
            userId,
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_SupplierCreated"].Value;
            return RedirectToAction(nameof(Suppliers));
        }

        AddPurchasingErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> EditSupplier(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.GetSupplierAsync(id, cancellationToken);
        if (result.Outcome == PurchasingOutcome.NotFound || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        var supplier = result.Value;
        return View(new SupplierFormViewModel
        {
            Id = supplier.Id,
            Name = supplier.Name,
            Phone = supplier.Phone,
            Email = supplier.Email,
            Address = supplier.Address,
            Notes = supplier.Notes,
            IsActive = supplier.IsActive
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> EditSupplier(SupplierFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!model.Id.HasValue || model.Id.Value == Guid.Empty)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _purchasing.UpdateSupplierAsync(
            new UpdateSupplierInput(model.Id.Value, model.Name, model.Phone, model.Email, model.Address, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_SupplierUpdated"].Value;
            return RedirectToAction(nameof(Suppliers));
        }

        AddPurchasingErrors(result.Errors);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> ActivateSupplier(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.ActivateSupplierAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_SupplierActivated"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Suppliers));
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> DeactivateSupplier(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.DeactivateSupplierAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_SupplierDeactivated"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Suppliers));
    }

    // --- Purchase Invoices ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> Invoices(PurchaseInvoiceSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        var result = await _purchasing.SearchInvoicesAsync(
            new PurchaseInvoiceSearchCriteria(
                model.SupplierId,
                model.Status,
                model.InvoiceNumber,
                model.SupplierInvoiceNumber,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize,
                model.WarehouseId),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> CreateInvoice(CancellationToken cancellationToken)
    {
        var model = new PurchaseInvoiceFormViewModel();
        await PopulateInvoiceLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> CreateInvoice(PurchaseInvoiceFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var submittedLines = model.Lines
            .Where(l => l.ProductVariantId != Guid.Empty || l.Quantity > 0m)
            .Select(l => new PurchaseInvoiceLineInput(
                l.ProductVariantId,
                l.Quantity,
                l.AcceptedQuantity,
                l.RejectedQuantity,
                l.UnitPurchasePrice,
                l.RejectionReason,
                ProductId: null,
                UnitOfMeasureId: l.UnitOfMeasureId))
            .ToList();

        if (!ModelState.IsValid)
        {
            await PopulateInvoiceLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                model.SupplierId,
                model.InvoiceDate,
                submittedLines,
                model.SupplierInvoiceNumber,
                model.DiscountType,
                model.DiscountValue,
                model.Notes,
                model.InitialPaidAmount,
                model.InitialPaidAmount > 0m ? model.InitialPaymentMethod : null,
                model.InitialPaidAmount > 0m && model.InitialPaymentMethod != ClothingStoreERP.Domain.Purchasing.PaymentMethod.Cash
                    ? model.InitialPaymentReferenceNumber
                    : null,
                model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_InvoiceCreated"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = result.Value });
        }

        AddPurchasingErrors(result.Errors);
        await PopulateInvoiceLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> EditInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.GetInvoiceAsync(id, cancellationToken);
        if (result.Outcome == PurchasingOutcome.NotFound || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Invoices));
        }

        var invoice = result.Value;
        if (invoice.Status != ClothingStoreERP.Domain.Purchasing.PurchaseInvoiceStatus.Draft)
        {
            TempData["Error"] = _localizer["Purchasing_Error_InvalidInvoiceStatus"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id });
        }

        var model = new PurchaseInvoiceFormViewModel
        {
            Id = invoice.Id,
            SystemInvoiceNumber = invoice.InvoiceNumber,
            SupplierId = invoice.SupplierId,
            WarehouseId = invoice.WarehouseId,
            SupplierInvoiceNumber = invoice.SupplierInvoiceNumber,
            InvoiceDate = invoice.InvoiceDate,
            DiscountType = invoice.DiscountType,
            DiscountValue = invoice.DiscountValue,
            InitialPaidAmount = invoice.InitialPaidAmount,
            InitialPaymentMethod = invoice.InitialPaymentMethod,
            InitialPaymentReferenceNumber = invoice.InitialPaymentReferenceNumber,
            Notes = invoice.Notes,
            Lines = invoice.Lines.Select(l => new PurchaseInvoiceLineFormViewModel
            {
                ProductVariantId = l.ProductVariantId,
                UnitOfMeasureId = l.UnitOfMeasureId,
                Quantity = l.Quantity,
                AcceptedQuantity = l.AcceptedQuantity,
                RejectedQuantity = l.RejectedQuantity,
                UnitPurchasePrice = l.UnitPurchasePrice,
                RejectionReason = l.RejectionReason
            }).ToList()
        };

        await PopulateInvoiceLookupsAsync(model, cancellationToken, includeSupplierId: invoice.SupplierId);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> EditInvoice(PurchaseInvoiceFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!model.Id.HasValue || model.Id.Value == Guid.Empty)
        {
            return NotFound();
        }

        var submittedLines = model.Lines
            .Where(l => l.ProductVariantId != Guid.Empty || l.Quantity > 0m)
            .Select(l => new PurchaseInvoiceLineInput(
                l.ProductVariantId,
                l.Quantity,
                l.AcceptedQuantity,
                l.RejectedQuantity,
                l.UnitPurchasePrice,
                l.RejectionReason,
                ProductId: null,
                UnitOfMeasureId: l.UnitOfMeasureId))
            .ToList();

        if (!ModelState.IsValid)
        {
            await PopulateInvoiceLookupsAsync(model, cancellationToken, includeSupplierId: model.SupplierId);
            return View(model);
        }

        var result = await _purchasing.UpdatePurchaseInvoiceDraftAsync(
            new UpdatePurchaseInvoiceInput(
                model.Id.Value,
                model.SupplierId,
                model.InvoiceDate,
                submittedLines,
                model.SupplierInvoiceNumber,
                model.DiscountType,
                model.DiscountValue,
                model.Notes,
                model.InitialPaidAmount,
                model.InitialPaidAmount > 0m ? model.InitialPaymentMethod : null,
                model.InitialPaidAmount > 0m && model.InitialPaymentMethod != ClothingStoreERP.Domain.Purchasing.PaymentMethod.Cash
                    ? model.InitialPaymentReferenceNumber
                    : null,
                model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_InvoiceUpdated"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = model.Id.Value });
        }

        AddPurchasingErrors(result.Errors);
        await PopulateInvoiceLookupsAsync(model, cancellationToken, includeSupplierId: model.SupplierId);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> InvoiceDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.GetInvoiceAsync(id, cancellationToken);
        if (result.Outcome == PurchasingOutcome.NotFound || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Invoices));
        }

        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(result.Value.SupplierId, cancellationToken);
        var creditBalance = creditResult.Outcome == PurchasingOutcome.Succeeded ? creditResult.Value : 0m;

        return View(new PurchaseInvoiceDetailsViewModel
        {
            Invoice = result.Value,
            SupplierCreditBalance = creditBalance,
            NewPayment = new RecordPaymentFormViewModel
            {
                PurchaseInvoiceId = result.Value.Id,
                Amount = result.Value.RemainingBalance
            }
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> ApproveInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.ApprovePurchaseInvoiceAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_InvoiceApproved"].Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            TempData["DefaultWarehouseMissing"] = true;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> CancelInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.CancelPurchaseInvoiceAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_InvoiceCancelled"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id });
    }

    // --- Supplier Payments ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> Payments(SupplierPaymentSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        var result = await _purchasing.SearchPaymentsAsync(
            new SupplierPaymentSearchCriteria(
                model.PurchaseInvoiceId,
                model.SupplierId,
                model.PaymentMethod,
                model.Status,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> CreatePayment(Guid? supplierId, Guid? invoiceId, CancellationToken cancellationToken)
    {
        var model = new CreateSupplierPaymentViewModel
        {
            SupplierId = supplierId,
            PurchaseInvoiceId = invoiceId ?? Guid.Empty,
            Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken)
        };

        if (supplierId.HasValue && supplierId.Value != Guid.Empty)
        {
            model.EligibleInvoices = await LoadEligibleInvoicesForSupplierAsync(supplierId.Value, cancellationToken);
        }

        if (invoiceId.HasValue && invoiceId.Value != Guid.Empty)
        {
            var inv = model.EligibleInvoices.FirstOrDefault(i => i.Id == invoiceId.Value);
            if (inv is not null)
            {
                model.Amount = inv.RemainingBalance;
            }
        }

        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> CreatePayment(CreateSupplierPaymentViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);
            if (model.SupplierId.HasValue && model.SupplierId.Value != Guid.Empty)
            {
                model.EligibleInvoices = await LoadEligibleInvoicesForSupplierAsync(model.SupplierId.Value, cancellationToken);
            }
            return View(model);
        }

        // Verify the selected invoice actually belongs to the chosen supplier before recording payment.
        if (model.SupplierId.HasValue && model.SupplierId.Value != Guid.Empty)
        {
            var invCheck = await _purchasing.GetInvoiceAsync(model.PurchaseInvoiceId, cancellationToken);
            if (invCheck.Outcome != PurchasingOutcome.Succeeded || invCheck.Value is null || invCheck.Value.SupplierId != model.SupplierId.Value)
            {
                ModelState.AddModelError(nameof(model.PurchaseInvoiceId), _localizer["Purchasing_Error_InvoiceNotFound"].Value);
                model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);
                model.EligibleInvoices = await LoadEligibleInvoicesForSupplierAsync(model.SupplierId.Value, cancellationToken);
                return View(model);
            }
        }

        // Reuse the exact same RecordSupplierPaymentAsync use case used by InvoiceDetails.
        var normalizedReference = model.PaymentMethod == ClothingStoreERP.Domain.Purchasing.PaymentMethod.Cash
            ? null
            : model.ReferenceNumber;

        var result = await _purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(
                model.PurchaseInvoiceId,
                model.Amount,
                model.PaymentDate,
                model.PaymentMethod,
                normalizedReference,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_PaymentRecorded"].Value;
            return RedirectToAction(nameof(Payments));
        }

        AddPurchasingErrors(result.Errors);
        model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);
        if (model.SupplierId.HasValue && model.SupplierId.Value != Guid.Empty)
        {
            model.EligibleInvoices = await LoadEligibleInvoicesForSupplierAsync(model.SupplierId.Value, cancellationToken);
        }
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> RecordPayment(RecordPaymentFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? _localizer["Purchasing_Error_General"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = model.PurchaseInvoiceId });
        }

        var normalizedReference = model.PaymentMethod == ClothingStoreERP.Domain.Purchasing.PaymentMethod.Cash
            ? null
            : model.ReferenceNumber;

        var result = await _purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(
                model.PurchaseInvoiceId,
                model.Amount,
                model.PaymentDate,
                model.PaymentMethod,
                normalizedReference,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_PaymentRecorded"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id = model.PurchaseInvoiceId });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> VoidPayment(VoidPaymentFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            TempData["Error"] = _localizer["Purchasing_Error_VoidReasonRequired"].Value;
        }
        else
        {
            var result = await _purchasing.VoidSupplierPaymentAsync(
                new VoidSupplierPaymentInput(model.PaymentId, model.Reason),
                GetCurrentUserId(),
                cancellationToken);

            if (result.Outcome == PurchasingOutcome.Succeeded)
            {
                TempData["Success"] = _localizer["Purchasing_PaymentVoided"].Value;
            }
            else
            {
                TempData["Error"] = LocalizeFirstError(result.Errors);
            }
        }

        return model.ReturnInvoiceId.HasValue
            ? RedirectToAction(nameof(InvoiceDetails), new { id = model.ReturnInvoiceId.Value })
            : RedirectToAction(nameof(Payments));
    }

    // --- Purchase Returns ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> Returns(PurchaseReturnSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var result = await _purchasing.SearchReturnsAsync(
            new PurchaseReturnSearchCriteria(
                model.PurchaseInvoiceId,
                model.SupplierId,
                model.Status,
                model.ReturnNumber,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize,
                model.WarehouseId),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> CreateReturn(Guid invoiceId, Guid? warehouseId = null, CancellationToken cancellationToken = default)
    {
        var invoiceResult = await _purchasing.GetInvoiceAsync(invoiceId, cancellationToken);
        if (invoiceResult.Outcome == PurchasingOutcome.NotFound || invoiceResult.Value is null)
        {
            return NotFound();
        }

        var selectedWarehouseId = warehouseId.HasValue && warehouseId.Value != Guid.Empty
            ? warehouseId
            : invoiceResult.Value.WarehouseId;
        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(invoiceResult.Value.SupplierId, cancellationToken);
        var returnableResult = await _purchasing.GetReturnableInvoiceLinesAsync(invoiceId, selectedWarehouseId, cancellationToken);
        var model = new PurchaseReturnFormViewModel
        {
            PurchaseInvoiceId = invoiceId,
            InvoiceNumber = invoiceResult.Value.InvoiceNumber,
            SupplierId = invoiceResult.Value.SupplierId,
            SupplierName = invoiceResult.Value.SupplierName,
            InvoiceDiscountAmount = invoiceResult.Value.DiscountAmount,
            InvoiceRemainingBalance = invoiceResult.Value.RemainingBalance,
            SupplierCreditBalance = creditResult.Outcome == PurchasingOutcome.Succeeded ? creditResult.Value : 0m,
            WarehouseId = selectedWarehouseId,
            Warehouses = await LoadActiveWarehousesAsync(cancellationToken),
            DefaultWarehouseMissing = IsDefaultWarehouseMissing(returnableResult.Errors)
        };

        if (returnableResult.Outcome == PurchasingOutcome.Succeeded && returnableResult.Value is not null)
        {
            model.Lines = returnableResult.Value.Select(l => new PurchaseReturnLineFormViewModel
            {
                PurchaseInvoiceLineId = l.PurchaseInvoiceLineId,
                Sku = l.Sku,
                ProductName = l.ProductName,
                UnitNameSnapshot = l.UnitNameSnapshot,
                ConversionFactorSnapshot = l.ConversionFactorSnapshot > 0m ? l.ConversionFactorSnapshot : 1m,
                AcceptedQuantity = l.AcceptedQuantity,
                AlreadyReturnedQuantity = l.AlreadyReturnedQuantity,
                RemainingReturnableQuantity = l.RemainingReturnableQuantity,
                AvailableStockQuantity = l.AvailableStockQuantity,
                AvailableStockBaseQuantity = l.AvailableStockBaseQuantity,
                UnitPurchasePrice = l.UnitPurchasePrice,
                ReceivedDiscountShare = l.ReceivedDiscountShare,
                PreviouslyReversedDiscount = l.PreviouslyReversedDiscount,
                ReturnQuantity = 0m
            }).ToList();
        }
        else if (!model.DefaultWarehouseMissing)
        {
            TempData["Error"] = LocalizeFirstError(returnableResult.Errors);
            return RedirectToAction(nameof(InvoiceDetails), new { id = invoiceId });
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> ReturnableStock(Guid invoiceId, Guid? warehouseId, CancellationToken cancellationToken)
    {
        var result = await _purchasing.GetReturnableInvoiceLinesAsync(invoiceId, warehouseId, cancellationToken);
        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            return BadRequest(new { error = LocalizeFirstError(result.Errors) });
        }

        return Json(result.Value.Select(l => new
        {
            purchaseInvoiceLineId = l.PurchaseInvoiceLineId,
            availableStockQuantity = l.AvailableStockQuantity,
            availableStockBaseQuantity = l.AvailableStockBaseQuantity,
            conversionFactor = l.ConversionFactorSnapshot > 0m ? l.ConversionFactorSnapshot : 1m,
            unitName = l.UnitNameSnapshot
        }));
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> CreateReturn(PurchaseReturnFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var selectedLines = model.Lines
            .Where(l => l.ReturnQuantity != 0m)
            .Select(l => new PurchaseReturnLineInput(l.PurchaseInvoiceLineId, l.ReturnQuantity, l.Notes))
            .ToList();

        var isApprove = string.Equals(model.SubmitAction, "approve", StringComparison.OrdinalIgnoreCase);
        if (model.RefundPaymentMethod == PaymentMethod.Cash)
        {
            model.RefundReferenceNumber = null;
        }

        if (!isApprove && model.RefundAmount > 0m)
        {
            ModelState.AddModelError(nameof(model.RefundAmount), _localizer["Purchasing_Error_RefundRequiresApproval"].Value);
        }

        if (!ModelState.IsValid)
        {
            await RepopulateReturnFormMetadataAsync(model, cancellationToken);
            return View(model);
        }

        var returnInput = new CreatePurchaseReturnInput(model.PurchaseInvoiceId, model.ReturnDate, model.Reason, selectedLines, model.Notes, model.WarehouseId);
        PurchasingResult<Guid> result;
        if (isApprove)
        {
            var immediateRefund = model.RefundAmount > 0m
                ? new ImmediateSupplierRefundInput(
                    model.RefundAmount,
                    model.RefundPaymentMethod,
                    model.RefundReferenceNumber,
                    model.RefundNotes,
                    model.RefundDate ?? model.ReturnDate)
                : null;

            result = await _purchasing.CreateAndApprovePurchaseReturnAsync(
                returnInput,
                immediateRefund,
                GetCurrentUserId(),
                cancellationToken);
        }
        else
        {
            result = await _purchasing.CreatePurchaseReturnDraftAsync(
                returnInput,
                GetCurrentUserId(),
                cancellationToken);
        }

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = isApprove && model.RefundAmount > 0m
                ? _localizer["Purchasing_ReturnApprovedWithRefund"].Value
                : isApprove
                    ? _localizer["Purchasing_ReturnApproved"].Value
                    : _localizer["Purchasing_ReturnCreated"].Value;
            return RedirectToAction(nameof(ReturnDetails), new { id = result.Value });
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }

        AddPurchasingErrors(result.Errors);
        await RepopulateReturnFormMetadataAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> EditReturn(Guid id, CancellationToken cancellationToken)
    {
        var returnResult = await _purchasing.GetReturnAsync(id, cancellationToken);
        if (returnResult.Outcome == PurchasingOutcome.NotFound || returnResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(returnResult.Errors);
            return RedirectToAction(nameof(Returns));
        }

        var doc = returnResult.Value;
        if (doc.Status != ClothingStoreERP.Domain.Purchasing.PurchaseReturnStatus.Draft)
        {
            TempData["Error"] = _localizer["Purchasing_Error_InvalidReturnStatus"].Value;
            return RedirectToAction(nameof(ReturnDetails), new { id });
        }

        var returnableResult = await _purchasing.GetReturnableInvoiceLinesAsync(doc.PurchaseInvoiceId, doc.WarehouseId, cancellationToken);
        var existingByLine = doc.Lines.ToDictionary(l => l.PurchaseInvoiceLineId);
        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(doc.SupplierId, cancellationToken);
        var invResult = await _purchasing.GetInvoiceAsync(doc.PurchaseInvoiceId, cancellationToken);

        var model = new PurchaseReturnFormViewModel
        {
            Id = doc.Id,
            ReturnNumber = doc.ReturnNumber,
            PurchaseInvoiceId = doc.PurchaseInvoiceId,
            InvoiceNumber = doc.InvoiceNumber,
            SupplierId = doc.SupplierId,
            SupplierName = doc.SupplierName,
            InvoiceDiscountAmount = invResult.Outcome == PurchasingOutcome.Succeeded && invResult.Value is not null ? invResult.Value.DiscountAmount : 0m,
            InvoiceRemainingBalance = invResult.Outcome == PurchasingOutcome.Succeeded && invResult.Value is not null ? invResult.Value.RemainingBalance : 0m,
            SupplierCreditBalance = creditResult.Outcome == PurchasingOutcome.Succeeded ? creditResult.Value : 0m,
            WarehouseId = doc.WarehouseId,
            Warehouses = await LoadActiveWarehousesAsync(cancellationToken),
            ReturnDate = doc.ReturnDate,
            Reason = doc.Reason,
            Notes = doc.Notes,
            DefaultWarehouseMissing = IsDefaultWarehouseMissing(returnableResult.Errors)
        };

        if (returnableResult.Outcome == PurchasingOutcome.Succeeded && returnableResult.Value is not null)
        {
            model.Lines = returnableResult.Value.Select(l =>
            {
                existingByLine.TryGetValue(l.PurchaseInvoiceLineId, out var existing);
                return new PurchaseReturnLineFormViewModel
                {
                    PurchaseInvoiceLineId = l.PurchaseInvoiceLineId,
                    Sku = l.Sku,
                    ProductName = l.ProductName,
                    UnitNameSnapshot = l.UnitNameSnapshot,
                    ConversionFactorSnapshot = l.ConversionFactorSnapshot > 0m ? l.ConversionFactorSnapshot : 1m,
                    AcceptedQuantity = l.AcceptedQuantity,
                    AlreadyReturnedQuantity = l.AlreadyReturnedQuantity,
                    RemainingReturnableQuantity = l.RemainingReturnableQuantity,
                    AvailableStockQuantity = l.AvailableStockQuantity,
                    AvailableStockBaseQuantity = l.AvailableStockBaseQuantity,
                    UnitPurchasePrice = l.UnitPurchasePrice,
                    ReceivedDiscountShare = l.ReceivedDiscountShare,
                    PreviouslyReversedDiscount = l.PreviouslyReversedDiscount,
                    ReturnQuantity = existing?.ReturnQuantity ?? 0m,
                    Notes = existing?.Notes
                };
            }).ToList();
        }

        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> EditReturn(PurchaseReturnFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!model.Id.HasValue || model.Id.Value == Guid.Empty)
        {
            return NotFound();
        }

        var selectedLines = model.Lines
            .Where(l => l.ReturnQuantity != 0m)
            .Select(l => new PurchaseReturnLineInput(l.PurchaseInvoiceLineId, l.ReturnQuantity, l.Notes))
            .ToList();

        var isApprove = string.Equals(model.SubmitAction, "approve", StringComparison.OrdinalIgnoreCase);
        if (model.RefundPaymentMethod == PaymentMethod.Cash)
        {
            model.RefundReferenceNumber = null;
        }

        if (!isApprove && model.RefundAmount > 0m)
        {
            ModelState.AddModelError(nameof(model.RefundAmount), _localizer["Purchasing_Error_RefundRequiresApproval"].Value);
        }

        if (!ModelState.IsValid)
        {
            await RepopulateReturnFormMetadataAsync(model, cancellationToken);
            return View(model);
        }

        var updateInput = new UpdatePurchaseReturnInput(model.Id.Value, model.ReturnDate, model.Reason, selectedLines, model.Notes, model.WarehouseId);
        PurchasingResult result;
        if (isApprove)
        {
            var immediateRefund = model.RefundAmount > 0m
                ? new ImmediateSupplierRefundInput(
                    model.RefundAmount,
                    model.RefundPaymentMethod,
                    model.RefundReferenceNumber,
                    model.RefundNotes,
                    model.RefundDate ?? model.ReturnDate)
                : null;

            result = await _purchasing.UpdateAndApprovePurchaseReturnAsync(
                updateInput,
                immediateRefund,
                GetCurrentUserId(),
                cancellationToken);
        }
        else
        {
            result = await _purchasing.UpdatePurchaseReturnDraftAsync(
                updateInput,
                GetCurrentUserId(),
                cancellationToken);
        }

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = isApprove && model.RefundAmount > 0m
                ? _localizer["Purchasing_ReturnApprovedWithRefund"].Value
                : isApprove
                    ? _localizer["Purchasing_ReturnApproved"].Value
                    : _localizer["Purchasing_ReturnUpdated"].Value;
            return RedirectToAction(nameof(ReturnDetails), new { id = model.Id.Value });
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }

        AddPurchasingErrors(result.Errors);
        await RepopulateReturnFormMetadataAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> ReturnDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.GetReturnAsync(id, cancellationToken);
        if (result.Outcome == PurchasingOutcome.NotFound || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Returns));
        }

        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(result.Value.SupplierId, cancellationToken);
        var creditBalance = creditResult.Outcome == PurchasingOutcome.Succeeded ? creditResult.Value : 0m;
        decimal invoiceRemainingBalance = 0m;
        if (result.Value.Status == ClothingStoreERP.Domain.Purchasing.PurchaseReturnStatus.Draft)
        {
            var invResult = await _purchasing.GetInvoiceAsync(result.Value.PurchaseInvoiceId, cancellationToken);
            if (invResult.Outcome == PurchasingOutcome.Succeeded && invResult.Value is not null)
            {
                invoiceRemainingBalance = invResult.Value.RemainingBalance;
            }
        }

        return View(new PurchaseReturnDetailsViewModel
        {
            Return = result.Value,
            SupplierCreditBalance = creditBalance,
            InvoiceRemainingBalance = invoiceRemainingBalance
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> ApproveReturn(
        Guid id,
        decimal refundAmount = 0m,
        PaymentMethod refundPaymentMethod = PaymentMethod.Cash,
        string? refundReferenceNumber = null,
        string? refundNotes = null,
        DateOnly? refundDate = null,
        CancellationToken cancellationToken = default)
    {
        PurchasingResult result;
        if (refundAmount > 0m)
        {
            var immediateRefund = new ImmediateSupplierRefundInput(
                refundAmount,
                refundPaymentMethod,
                refundPaymentMethod == PaymentMethod.Cash ? null : refundReferenceNumber,
                refundNotes,
                refundDate);

            result = await _purchasing.ApprovePurchaseReturnWithRefundAsync(
                id,
                immediateRefund,
                GetCurrentUserId(),
                cancellationToken);
        }
        else
        {
            result = await _purchasing.ApprovePurchaseReturnAsync(id, GetCurrentUserId(), cancellationToken);
        }

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = refundAmount > 0m
                ? _localizer["Purchasing_ReturnApprovedWithRefund"].Value
                : _localizer["Purchasing_ReturnApproved"].Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            TempData["DefaultWarehouseMissing"] = true;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(ReturnDetails), new { id });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> CancelReturn(Guid id, CancellationToken cancellationToken)
    {
        var result = await _purchasing.CancelPurchaseReturnAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_ReturnCancelled"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(ReturnDetails), new { id });
    }

    // --- Helpers ---

    private async Task<IReadOnlyList<PurchaseInvoiceSummaryResult>> LoadEligibleInvoicesForSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        var eligible = new List<PurchaseInvoiceSummaryResult>();
        for (var page = 1; page <= 50; page++)
        {
            var result = await _purchasing.SearchInvoicesAsync(
                new PurchaseInvoiceSearchCriteria(
                    SupplierId: supplierId,
                    Status: ClothingStoreERP.Domain.Purchasing.PurchaseInvoiceStatus.Approved,
                    PageNumber: page,
                    PageSize: PurchasingDefaults.MaxPageSize),
                cancellationToken);

            if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null || result.Value.Items.Count == 0)
            {
                break;
            }

            eligible.AddRange(result.Value.Items.Where(i => i.RemainingBalance > 0m));

            if (page * PurchasingDefaults.MaxPageSize >= result.Value.TotalCount)
            {
                break;
            }
        }

        return eligible;
    }

    private async Task<IReadOnlyList<SupplierResult>> LoadAllSuppliersAsync(bool onlyActive, CancellationToken cancellationToken)
    {
        var all = new List<SupplierResult>();
        for (var page = 1; ; page++)
        {
            var result = await _purchasing.SearchSuppliersAsync(
                new SupplierSearchCriteria(null, onlyActive ? true : null, page, PurchasingDefaults.MaxPageSize),
                cancellationToken);

            if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null || result.Value.Items.Count == 0)
            {
                break;
            }

            all.AddRange(result.Value.Items);

            if (page * PurchasingDefaults.MaxPageSize >= result.Value.TotalCount)
            {
                break;
            }
        }

        return all;
    }

    private async Task<IReadOnlyList<VariantOptionViewModel>> LoadVariantOptionsAsync(CancellationToken cancellationToken)
    {
        var result = await _catalog.SearchAsync(
            new CatalogSearchCriteria(null, null, null, null, null, null, null, null, IncludeInactive: false),
            cancellationToken);

        if (result.Outcome != CatalogOutcome.Succeeded || result.Value is null)
        {
            return [];
        }

        return result.Value
            .SelectMany(p => p.Variants
                .Where(v => v.IsActive)
                .Select(v => new VariantOptionViewModel(
                    v.Id,
                    $"{p.Name} — {v.Sku}",
                    v.DefaultPurchasePrice)))
            .OrderBy(o => o.Label)
            .ToList();
    }

    private async Task<IReadOnlyList<WarehouseSummaryResult>> LoadActiveWarehousesAsync(CancellationToken cancellationToken)
    {
        var result = await _inventory.ListWarehousesAsync(cancellationToken);
        return result.Outcome == InventoryOutcome.Succeeded && result.Value is not null
            ? result.Value.Where(w => w.IsActive).ToList()
            : [];
    }

    private async Task PopulateInvoiceLookupsAsync(
        PurchaseInvoiceFormViewModel model,
        CancellationToken cancellationToken,
        Guid? includeSupplierId = null)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (!model.WarehouseId.HasValue || model.WarehouseId.Value == Guid.Empty)
        {
            model.WarehouseId = model.Warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? model.Warehouses.FirstOrDefault()?.Id;
        }

        var suppliers = (await LoadAllSuppliersAsync(onlyActive: true, cancellationToken)).ToList();
        if (includeSupplierId.HasValue
            && includeSupplierId.Value != Guid.Empty
            && suppliers.All(s => s.Id != includeSupplierId.Value))
        {
            var existingSupplier = await _purchasing.GetSupplierAsync(includeSupplierId.Value, cancellationToken);
            if (existingSupplier.Outcome == PurchasingOutcome.Succeeded && existingSupplier.Value is not null)
            {
                suppliers.Insert(0, existingSupplier.Value);
            }
        }

        model.Suppliers = suppliers;
        model.Variants = await LoadVariantOptionsAsync(cancellationToken);
        model.VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(model.Variants.Select(v => v.VariantId), cancellationToken);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>>> LoadVariantUnitsMapAsync(
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        var distinctIds = variantIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>>();
        }

        var res = await _catalog.ListVariantUnitsBatchAsync(distinctIds, includeInactive: false, cancellationToken);
        if (res.Outcome != ClothingStoreERP.Application.Catalog.CatalogOutcome.Succeeded || res.Value is not { Count: > 0 })
        {
            return new Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>>();
        }

        return res.Value
            .GroupBy(u => u.ProductVariantId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>)g.ToList());
    }

    // --- Supplier Details, Credit Settlement & Refunds (MVP-02 / G-05) ---

    private const int SupplierDetailsPreviewPageSize = 5;
    private const int SupplierDetailsOpenInvoicesPageSize = 10;

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> SupplierDetails(
        Guid id,
        int openInvoicesPage = 1,
        CancellationToken cancellationToken = default)
    {
        var supplierResult = await _purchasing.GetSupplierAsync(id, cancellationToken);
        if (supplierResult.Outcome != PurchasingOutcome.Succeeded || supplierResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(supplierResult.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        var summaryResult = await _purchasing.GetSupplierPayableSummaryAsync(id, cancellationToken);
        var paymentsResult = await _purchasing.SearchPaymentsAsync(
            new SupplierPaymentSearchCriteria(
                SupplierId: id,
                PageNumber: 1,
                PageSize: SupplierDetailsPreviewPageSize),
            cancellationToken);
        var creditBalanceResult = await _purchasing.GetSupplierCreditBalanceAsync(id, cancellationToken);
        var creditEntriesResult = await _purchasing.SearchSupplierCreditEntriesAsync(
            new SupplierCreditEntrySearchCriteria(
                SupplierId: id,
                PageNumber: 1,
                PageSize: SupplierDetailsPreviewPageSize),
            cancellationToken);
        var refundsResult = await _purchasing.SearchSupplierRefundsAsync(
            new SupplierRefundSearchCriteria(
                SupplierId: id,
                FromDate: null,
                ToDate: null,
                PageNumber: 1,
                PageSize: SupplierDetailsPreviewPageSize),
            cancellationToken);

        var model = new SupplierDetailsViewModel
        {
            Supplier = supplierResult.Value
        };

        if (summaryResult.Outcome == PurchasingOutcome.Succeeded && summaryResult.Value is not null)
        {
            model.UnpaidPayableBalance = summaryResult.Value.UnpaidPayableBalance;
            model.OpenInvoiceCount = summaryResult.Value.OpenInvoiceCount;
            var totalOpenPages = Math.Max(1, (int)Math.Ceiling(summaryResult.Value.OpenInvoices.Count / (double)SupplierDetailsOpenInvoicesPageSize));
            var safePage = Math.Clamp(openInvoicesPage, 1, totalOpenPages);
            model.OpenInvoicesPageNumber = safePage;
            model.OpenInvoicesPageSize = SupplierDetailsOpenInvoicesPageSize;
            model.OpenInvoices = summaryResult.Value.OpenInvoices
                .Skip((safePage - 1) * SupplierDetailsOpenInvoicesPageSize)
                .Take(SupplierDetailsOpenInvoicesPageSize)
                .ToList();
        }
        else
        {
            AddPurchasingErrors(summaryResult.Errors);
        }

        if (paymentsResult.Outcome == PurchasingOutcome.Succeeded && paymentsResult.Value is not null)
        {
            model.Payments = paymentsResult.Value;
        }
        else
        {
            AddPurchasingErrors(paymentsResult.Errors);
        }

        if (creditBalanceResult.Outcome == PurchasingOutcome.Succeeded)
        {
            model.SupplierCreditBalance = creditBalanceResult.Value;
        }
        else
        {
            AddPurchasingErrors(creditBalanceResult.Errors);
        }

        if (creditEntriesResult.Outcome == PurchasingOutcome.Succeeded && creditEntriesResult.Value is not null)
        {
            model.CreditEntries = creditEntriesResult.Value;
        }
        else
        {
            AddPurchasingErrors(creditEntriesResult.Errors);
        }

        if (refundsResult.Outcome == PurchasingOutcome.Succeeded && refundsResult.Value is not null)
        {
            model.Refunds = refundsResult.Value;
        }
        else
        {
            AddPurchasingErrors(refundsResult.Errors);
        }

        return View(model);
    }

    // --- Unified Supplier Statement & Print / Excel Exports ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> SupplierStatement(
        Guid id,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var model = new SupplierStatementViewModel
        {
            SupplierId = id,
            FromDate = fromDate,
            ToDate = toDate
        };

        var result = await _purchasing.GetSupplierStatementAsync(
            new SupplierStatementCriteria(id, fromDate, toDate),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.NotFound)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Statement = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> ExportSupplierStatementExcel(
        Guid id,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _purchasing.GetSupplierStatementAsync(
            new SupplierStatementCriteria(id, fromDate, toDate),
            cancellationToken);

        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return result.Outcome == PurchasingOutcome.NotFound
                ? RedirectToAction(nameof(Suppliers))
                : RedirectToAction(nameof(SupplierStatement), new { id, fromDate, toDate });
        }

        var isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
        var bytes = _excelService.BuildSupplierStatementWorkbook(result.Value, _localizer, isRtl);
        var fileName = $"supplier-statement-{SanitizeFileSegment(result.Value.SupplierName)}-{DateTime.UtcNow:yyyyMMdd}.xlsx";
        return File(bytes, PurchasingExcelService.ContentType, fileName);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingInvoices)]
    public async Task<IActionResult> ExportInvoiceExcel(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _purchasing.GetInvoiceAsync(id, cancellationToken);
        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Invoices));
        }

        var isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
        var bytes = _excelService.BuildInvoiceWorkbook(result.Value, _localizer, isRtl);
        var fileName = $"purchase-invoice-{SanitizeFileSegment(result.Value.InvoiceNumber)}.xlsx";
        return File(bytes, PurchasingExcelService.ContentType, fileName);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingReturns)]
    public async Task<IActionResult> ExportReturnExcel(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _purchasing.GetReturnAsync(id, cancellationToken);
        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Returns));
        }

        var isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
        var bytes = _excelService.BuildReturnWorkbook(result.Value, _localizer, isRtl);
        var fileName = $"purchase-return-{SanitizeFileSegment(result.Value.ReturnNumber)}.xlsx";
        return File(bytes, PurchasingExcelService.ContentType, fileName);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> PaymentReceipt(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _purchasing.GetPaymentAsync(id, cancellationToken);
        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Payments));
        }

        return View(new SupplierPaymentReceiptViewModel { Payment = result.Value });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> ExportPaymentExcel(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _purchasing.GetPaymentAsync(id, cancellationToken);
        if (result.Outcome != PurchasingOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Payments));
        }

        var isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
        var bytes = _excelService.BuildPaymentReceiptWorkbook(result.Value, _localizer, isRtl);
        var fileName = $"supplier-payment-{SanitizeFileSegment(result.Value.PaymentNumber)}.xlsx";
        return File(bytes, PurchasingExcelService.ContentType, fileName);
    }

    private static string SanitizeFileSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((value ?? "export").Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "export" : cleaned.Replace(' ', '-');
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> SupplierCreditLedger(
        SupplierCreditLedgerSearchViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var supplierResult = await _purchasing.GetSupplierAsync(model.SupplierId, cancellationToken);
        if (supplierResult.Outcome != PurchasingOutcome.Succeeded || supplierResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(supplierResult.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        model.Supplier = supplierResult.Value;

        var creditBalanceResult = await _purchasing.GetSupplierCreditBalanceAsync(model.SupplierId, cancellationToken);
        if (creditBalanceResult.Outcome == PurchasingOutcome.Succeeded)
        {
            model.SupplierCreditBalance = creditBalanceResult.Value;
        }
        else
        {
            AddPurchasingErrors(creditBalanceResult.Errors);
        }

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        var result = await _purchasing.SearchSupplierCreditEntriesAsync(
            new SupplierCreditEntrySearchCriteria(
                model.SupplierId,
                pageNumber,
                pageSize,
                model.EntryType,
                model.Direction,
                model.FromDate,
                model.ToDate),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingSuppliers)]
    public async Task<IActionResult> SupplierRefunds(
        SupplierRefundSearchViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Suppliers = await LoadAllSuppliersAsync(onlyActive: false, cancellationToken);

        if (model.SupplierId.HasValue && model.SupplierId.Value != Guid.Empty)
        {
            var supplierResult = await _purchasing.GetSupplierAsync(model.SupplierId.Value, cancellationToken);
            if (supplierResult.Outcome == PurchasingOutcome.Succeeded && supplierResult.Value is not null)
            {
                model.SelectedSupplier = supplierResult.Value;
                var creditBalanceResult = await _purchasing.GetSupplierCreditBalanceAsync(model.SupplierId.Value, cancellationToken);
                if (creditBalanceResult.Outcome == PurchasingOutcome.Succeeded)
                {
                    model.SelectedSupplierCreditBalance = creditBalanceResult.Value;
                }
            }
            else
            {
                AddPurchasingErrors(supplierResult.Errors);
                model.SupplierId = null;
            }
        }

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? PurchasingDefaults.DefaultPageSize : model.PageSize;

        var result = await _purchasing.SearchSupplierRefundsAsync(
            new SupplierRefundSearchCriteria(
                model.SupplierId,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize,
                model.PaymentMethod,
                model.Status),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddPurchasingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> SettleSupplierCredit(
        Guid supplierId,
        Guid? purchaseInvoiceId = null,
        string? returnTo = null,
        CancellationToken cancellationToken = default)
    {
        var supplierResult = await _purchasing.GetSupplierAsync(supplierId, cancellationToken);
        if (supplierResult.Outcome != PurchasingOutcome.Succeeded || supplierResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(supplierResult.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        var model = new SettleSupplierCreditFormViewModel
        {
            SupplierId = supplierId,
            PurchaseInvoiceId = purchaseInvoiceId ?? Guid.Empty,
            ReturnTo = NormalizeReturnTo(returnTo)
        };

        await PopulateSettleCreditLookupsAsync(model, cancellationToken);
        if (model.Amount <= 0m && model.AvailableCredit > 0m)
        {
            var selected = model.EligibleInvoices.FirstOrDefault(i => i.Id == model.PurchaseInvoiceId);
            if (selected is not null)
            {
                model.Amount = Math.Min(model.AvailableCredit, selected.RemainingBalance);
            }
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> SettleSupplierCredit(
        SettleSupplierCreditFormViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ReturnTo = NormalizeReturnTo(model.ReturnTo);

        if (!ModelState.IsValid)
        {
            await PopulateSettleCreditLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _purchasing.SettleSupplierCreditAsync(
            new SettleSupplierCreditInput(
                model.PurchaseInvoiceId,
                model.Amount,
                model.SettlementDate,
                model.Notes,
                ExpectedSupplierId: model.SupplierId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_CreditSettledSuccess"].Value;
            return model.ReturnTo == "invoice"
                ? RedirectToAction(nameof(InvoiceDetails), new { id = model.PurchaseInvoiceId })
                : RedirectToAction(nameof(SupplierDetails), new { id = model.SupplierId });
        }

        AddPurchasingErrors(result.Errors);
        await PopulateSettleCreditLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> RecordSupplierRefund(
        Guid supplierId,
        Guid? purchaseReturnId = null,
        string? returnTo = null,
        CancellationToken cancellationToken = default)
    {
        var supplierResult = await _purchasing.GetSupplierAsync(supplierId, cancellationToken);
        if (supplierResult.Outcome != PurchasingOutcome.Succeeded || supplierResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(supplierResult.Errors);
            return RedirectToAction(nameof(Suppliers));
        }

        var model = new RecordSupplierRefundFormViewModel
        {
            SupplierId = supplierId,
            PurchaseReturnId = purchaseReturnId,
            ReturnTo = NormalizeReturnTo(returnTo)
        };

        await PopulateRecordRefundLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> RecordSupplierRefund(
        RecordSupplierRefundFormViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ReturnTo = NormalizeReturnTo(model.ReturnTo);

        if (model.PaymentMethod == PaymentMethod.Cash)
        {
            model.ReferenceNumber = null;
        }

        if (!ModelState.IsValid)
        {
            await PopulateRecordRefundLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _purchasing.RecordSupplierRefundAsync(
            new RecordSupplierRefundInput(
                model.SupplierId,
                model.Amount,
                model.RefundDate,
                model.PaymentMethod,
                model.PurchaseReturnId,
                model.ReferenceNumber,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == PurchasingOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Purchasing_RefundRecordedSuccess"].Value;
            return model.ReturnTo == "return" && model.PurchaseReturnId.HasValue
                ? RedirectToAction(nameof(ReturnDetails), new { id = model.PurchaseReturnId.Value })
                : RedirectToAction(nameof(SupplierDetails), new { id = model.SupplierId });
        }

        AddPurchasingErrors(result.Errors);
        await PopulateRecordRefundLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.PurchasingPayments)]
    public async Task<IActionResult> VoidRefund(VoidSupplierRefundFormViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            TempData["Error"] = _localizer["Purchasing_Error_VoidReasonRequired"].Value;
        }
        else
        {
            var result = await _purchasing.VoidSupplierRefundAsync(
                new VoidSupplierRefundInput(model.RefundId, model.Reason),
                GetCurrentUserId(),
                cancellationToken);

            if (result.Outcome == PurchasingOutcome.Succeeded)
            {
                TempData["Success"] = _localizer["Purchasing_RefundVoided"].Value;
            }
            else
            {
                TempData["Error"] = LocalizeFirstError(result.Errors);
            }
        }

        if (!User.IsInRole("Admin") && _screenPermissions is not null)
        {
            var allowed = await _screenPermissions.GetAllowedScreensAsync(User, cancellationToken);
            if (!allowed.Contains(ScreenPermissions.PurchasingSuppliers))
            {
                return RedirectToAction(nameof(Payments), new { SupplierId = model.ReturnSupplierId });
            }
        }

        if (string.Equals(model.ReturnTo, "supplier", StringComparison.OrdinalIgnoreCase)
            && model.ReturnSupplierId.HasValue
            && model.ReturnSupplierId.Value != Guid.Empty)
        {
            return RedirectToAction(nameof(SupplierDetails), new { id = model.ReturnSupplierId.Value });
        }

        return RedirectToAction(nameof(SupplierRefunds), new { SupplierId = model.ReturnSupplierId });
    }

    private async Task PopulateSettleCreditLookupsAsync(
        SettleSupplierCreditFormViewModel model,
        CancellationToken cancellationToken)
    {
        var supplierResult = await _purchasing.GetSupplierAsync(model.SupplierId, cancellationToken);
        if (supplierResult.Outcome == PurchasingOutcome.Succeeded && supplierResult.Value is not null)
        {
            model.SupplierName = supplierResult.Value.Name;
        }

        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(model.SupplierId, cancellationToken);
        if (creditResult.Outcome == PurchasingOutcome.Succeeded)
        {
            model.AvailableCredit = creditResult.Value;
        }

        var summaryResult = await _purchasing.GetSupplierPayableSummaryAsync(model.SupplierId, cancellationToken);
        if (summaryResult.Outcome == PurchasingOutcome.Succeeded && summaryResult.Value is not null)
        {
            model.EligibleInvoices = summaryResult.Value.OpenInvoices;
        }
    }

    private async Task PopulateRecordRefundLookupsAsync(
        RecordSupplierRefundFormViewModel model,
        CancellationToken cancellationToken)
    {
        var supplierResult = await _purchasing.GetSupplierAsync(model.SupplierId, cancellationToken);
        if (supplierResult.Outcome == PurchasingOutcome.Succeeded && supplierResult.Value is not null)
        {
            model.SupplierName = supplierResult.Value.Name;
        }

        var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(model.SupplierId, cancellationToken);
        if (creditResult.Outcome == PurchasingOutcome.Succeeded)
        {
            model.AvailableCredit = creditResult.Value;
        }

        var returns = new List<PurchaseReturnSummaryResult>();
        for (var page = 1; page <= 10; page++)
        {
            var pageResult = await _purchasing.SearchReturnsAsync(
                new PurchaseReturnSearchCriteria(
                    PurchaseInvoiceId: null,
                    SupplierId: model.SupplierId,
                    Status: PurchaseReturnStatus.Approved,
                    ReturnNumber: null,
                    FromDate: null,
                    ToDate: null,
                    PageNumber: page,
                    PageSize: PurchasingDefaults.MaxPageSize),
                cancellationToken);
            if (pageResult.Outcome != PurchasingOutcome.Succeeded || pageResult.Value is null)
            {
                break;
            }

            returns.AddRange(pageResult.Value.Items);
            if (page * PurchasingDefaults.MaxPageSize >= pageResult.Value.TotalCount || pageResult.Value.Items.Count == 0)
            {
                break;
            }
        }

        model.EligibleReturns = returns;
    }

    private static string? NormalizeReturnTo(string? returnTo) =>
        returnTo switch
        {
            "invoice" => "invoice",
            "return" => "return",
            "supplier" => "supplier",
            _ => null
        };

    private async Task RepopulateReturnFormMetadataAsync(PurchaseReturnFormViewModel model, CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var inv = await _purchasing.GetInvoiceAsync(model.PurchaseInvoiceId, cancellationToken);
        if (inv.Outcome == PurchasingOutcome.Succeeded && inv.Value is not null)
        {
            model.InvoiceNumber = inv.Value.InvoiceNumber;
            model.SupplierId = inv.Value.SupplierId;
            model.SupplierName = inv.Value.SupplierName;
            model.InvoiceDiscountAmount = inv.Value.DiscountAmount;
            model.InvoiceRemainingBalance = inv.Value.RemainingBalance;
            var creditResult = await _purchasing.GetSupplierCreditBalanceAsync(inv.Value.SupplierId, cancellationToken);
            model.SupplierCreditBalance = creditResult.Outcome == PurchasingOutcome.Succeeded ? creditResult.Value : 0m;
        }

        var returnable = await _purchasing.GetReturnableInvoiceLinesAsync(model.PurchaseInvoiceId, model.WarehouseId, cancellationToken);
        if (returnable.Outcome == PurchasingOutcome.Succeeded && returnable.Value is not null)
        {
            var meta = returnable.Value.ToDictionary(r => r.PurchaseInvoiceLineId);
            foreach (var line in model.Lines)
            {
                if (meta.TryGetValue(line.PurchaseInvoiceLineId, out var r))
                {
                    line.Sku = r.Sku;
                    line.ProductName = r.ProductName;
                    line.UnitNameSnapshot = r.UnitNameSnapshot;
                    line.ConversionFactorSnapshot = r.ConversionFactorSnapshot > 0m ? r.ConversionFactorSnapshot : 1m;
                    line.AcceptedQuantity = r.AcceptedQuantity;
                    line.AlreadyReturnedQuantity = r.AlreadyReturnedQuantity;
                    line.RemainingReturnableQuantity = r.RemainingReturnableQuantity;
                    line.AvailableStockQuantity = r.AvailableStockQuantity;
                    line.AvailableStockBaseQuantity = r.AvailableStockBaseQuantity;
                    line.UnitPurchasePrice = r.UnitPurchasePrice;
                    line.ReceivedDiscountShare = r.ReceivedDiscountShare;
                    line.PreviouslyReversedDiscount = r.PreviouslyReversedDiscount;
                }
            }
        }
    }

    private string GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    private static bool IsDefaultWarehouseMissing(IReadOnlyList<PurchasingError>? errors)
    {
        return errors?.Any(e => e.Code == DefaultWarehouseMissingCode) == true;
    }

    private void AddPurchasingErrors(IReadOnlyList<PurchasingError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Purchasing_Error_General"].Value);
            return;
        }

        foreach (var error in errors)
        {
            ModelState.AddModelError(error.Field ?? string.Empty, LocalizeError(error));
        }
    }

    private string LocalizeFirstError(IReadOnlyList<PurchasingError>? errors)
    {
        return errors is { Count: > 0 }
            ? LocalizeError(errors[0])
            : _localizer["Purchasing_Error_General"].Value;
    }

    private string LocalizeError(PurchasingError error)
    {
        return error.Code switch
        {
            "DuplicateSupplierName" => _localizer["Purchasing_Error_DuplicateSupplierName"].Value,
            "SupplierNameRequired" => _localizer["Purchasing_Error_SupplierNameRequired"].Value,
            "SupplierNameMaxLength" => _localizer["Purchasing_Error_SupplierNameMaxLength"].Value,
            "SupplierRequired" => _localizer["Purchasing_Error_SupplierRequired"].Value,
            "SupplierInactive" => _localizer["Purchasing_Error_SupplierInactive"].Value,
            "SupplierNotFound" => _localizer["Purchasing_Error_SupplierNotFound"].Value,
            "DuplicateSupplierInvoiceNumber" => _localizer["Purchasing_Error_DuplicateSupplierInvoiceNumber"].Value,
            "InvoiceNotFound" => _localizer["Purchasing_Error_InvoiceNotFound"].Value,
            "InvoiceNotApproved" => _localizer["Purchasing_Error_InvoiceNotApproved"].Value,
            "InvalidInvoiceStatus" => _localizer["Purchasing_Error_InvalidInvoiceStatus"].Value,
            "AtLeastOneLine" => _localizer["Purchasing_Error_AtLeastOneLine"].Value,
            "VariantRequired" => _localizer["Purchasing_Error_VariantRequired"].Value,
            "DuplicateVariantLine" => _localizer["Purchasing_Error_DuplicateVariantLine"].Value,
            "QuantityPositive" => _localizer["Purchasing_Error_QuantityPositive"].Value,
            "QuantityBreakdownMismatch" => _localizer["Purchasing_Error_QuantityBreakdownMismatch"].Value,
            "RejectionReasonRequired" => _localizer["Purchasing_Error_RejectionReasonRequired"].Value,
            "InvalidUnitPrice" => _localizer["Purchasing_Error_InvalidUnitPrice"].Value,
            "InvalidMoneyScale" => _localizer["Purchasing_Error_InvalidMoneyScale"].Value,
            "AmountOutOfRange" => _localizer["Purchasing_Error_AmountOutOfRange"].Value,
            "InvalidDiscountType" => _localizer["Purchasing_Error_InvalidDiscountType"].Value,
            "InvalidDiscountAmount" => _localizer["Purchasing_Error_InvalidDiscountAmount"].Value,
            "InvalidDiscountBasis" => _localizer["Purchasing_Error_InvalidDiscountBasis"].Value,
            "InvalidDiscountPercentage" => _localizer["Purchasing_Error_InvalidDiscountPercentage"].Value,
            "DiscountExceedsSubtotal" => _localizer["Purchasing_Error_DiscountExceedsSubtotal"].Value,
            "QuantityOutOfRange" => _localizer["Purchasing_Error_QuantityOutOfRange"].Value,
            "InvalidAcceptedQuantity" => _localizer["Purchasing_Error_InvalidAcceptedQuantity"].Value,
            "InvalidRejectedQuantity" => _localizer["Purchasing_Error_InvalidRejectedQuantity"].Value,
            "ProductVariantMismatch" => _localizer["Purchasing_Error_VariantRequired"].Value,
            "SettlementDateRequired" => _localizer["Validation_Required"].Value,
            "RefundDateRequired" => _localizer["Validation_Required"].Value,
            "InvoiceIdRequired" => _localizer["Purchasing_Error_InvoiceNotFound"].Value,
            "InvalidReturnId" => _localizer["Purchasing_Error_ReturnNotFound"].Value,
            "InvalidRefundAmount" => _localizer["Purchasing_Error_PaymentAmountPositive"].Value,
            "InvalidPaymentAmount" => _localizer["Purchasing_Error_PaymentAmountPositive"].Value,
            "InvalidPaymentMethod" => _localizer["Purchasing_Error_PaymentMethodRequired"].Value,
            "PaymentExceedsOutstanding" => string.Format(
                _localizer["Purchasing_Error_PaymentExceedsOutstanding"].Value,
                error.RemainingBalance?.ToString("F2") ?? "0.00"),
            "InsufficientSupplierCredit" => string.Format(
                _localizer["Purchasing_Error_InsufficientSupplierCredit"].Value,
                error.RemainingBalance?.ToString("F2") ?? "0.00"),
            "RefundExceedsSupplierCredit" => string.Format(
                _localizer["Purchasing_Error_RefundExceedsSupplierCredit"].Value,
                error.RemainingBalance?.ToString("F2") ?? "0.00"),
            "InvalidReturnForRefund" => _localizer["Purchasing_Error_InvalidReturnForRefund"].Value,
            "InvoiceSupplierMismatch" => _localizer["Purchasing_Error_InvoiceSupplierMismatch"].Value,
            "SupplierIdRequired" => _localizer["Purchasing_Error_SupplierRequired"].Value,
            "OriginalJournalEntryNotFound" => _localizer["Purchasing_Error_OriginalJournalEntryNotFound"].Value,
            "VoidReasonRequired" => _localizer["Purchasing_Error_VoidReasonRequired"].Value,
            "PaymentAlreadyVoided" => _localizer["Purchasing_Error_PaymentAlreadyVoided"].Value,
            "PaymentNotFound" => _localizer["Purchasing_Error_PaymentNotFound"].Value,
            "RefundNotFound" => _localizer["Purchasing_Error_RefundNotFound"].Value,
            "RefundAlreadyVoided" => _localizer["Purchasing_Error_RefundAlreadyVoided"].Value,
            "InvalidRefundStatus" => _localizer["Purchasing_Error_InvalidRefundStatus"].Value,
            "InvalidPaymentStatus" => _localizer["Purchasing_Error_InvalidPaymentStatus"].Value,
            "InvalidCreditEntryType" => _localizer["Purchasing_Error_InvalidCreditEntryType"].Value,
            "InvalidCreditDirection" => _localizer["Purchasing_Error_InvalidCreditDirection"].Value,
            "InvalidDateRange" => _localizer["Purchasing_Error_InvalidDateRange"].Value,
            "InvalidPageNumber" => _localizer["Purchasing_Error_InvalidPageNumber"].Value,
            "InvalidPageSize" => _localizer["Purchasing_Error_InvalidPageSize"].Value,
            "VariantNotFound" => _localizer["Purchasing_Error_VariantNotFound"].Value,
            "DuplicateReturnLine" => _localizer["Purchasing_Error_DuplicateReturnLine"].Value,
            "InvoiceLineRequired" => _localizer["Purchasing_Error_InvoiceLineRequired"].Value,
            "InvoiceRequired" => _localizer["Purchasing_Error_InvoiceNotFound"].Value,
            "ConstraintViolation" => _localizer["Purchasing_Error_ConstraintViolation"].Value,
            "DuplicateRecord" => _localizer["Purchasing_Error_DuplicateRecord"].Value,
            "PurchasingPersistenceFailure" => _localizer["Purchasing_Error_PersistenceFailure"].Value,
            "UserRequired" => _localizer["Purchasing_Error_UserRequired"].Value,
            "UserIdMaxLength" => _localizer["Purchasing_Error_UserIdMaxLength"].Value,
            "LockFailed" => _localizer["Users_Error_LockTimeout"].Value,
            "InvalidLine" => _localizer["Purchasing_Error_General"].Value,
            "ReturnReasonRequired" => _localizer["Purchasing_Error_ReturnReasonRequired"].Value,
            "ReturnNotFound" => _localizer["Purchasing_Error_ReturnNotFound"].Value,
            "InvalidReturnStatus" => _localizer["Purchasing_Error_InvalidReturnStatus"].Value,
            "LineNotReturnable" => _localizer["Purchasing_Error_LineNotReturnable"].Value,
            "ReturnExceedsReturnableQuantity" => _localizer["Purchasing_Error_ReturnExceedsReturnableQuantity"].Value,
            "DuplicateStockMovement" => _localizer["Purchasing_Error_DuplicateStockMovement"].Value,
            "InitialPaidAmountNegative" => _localizer["Purchasing_Error_InitialPaidAmountNegative"].Value,
            "InitialPaidAmountExceedsTotal" => _localizer["Purchasing_Error_InitialPaidAmountExceedsTotal"].Value,
            "PaymentMethodRequired" => _localizer["Purchasing_Error_PaymentMethodRequired"].Value,
            "DuplicateInitialPayment" => _localizer["Purchasing_Error_DuplicateInitialPayment"].Value,
            "InsufficientStock" => string.Format(
                _localizer["Purchasing_Error_InsufficientStock"].Value,
                error.Sku ?? string.Empty,
                error.RequestedQuantity?.ToString("0.###") ?? "0",
                error.AvailableQuantity?.ToString("0.###") ?? "0"),
            DefaultWarehouseMissingCode => _localizer["Inventory_Error_DefaultWarehouseMissing"].Value,
            "WarehouseNotFound" => _localizer["Inventory_Error_WarehouseNotFound"].Value,
            "WarehouseInactive" => _localizer["Inventory_Error_WarehouseInactive"].Value,
            "PeriodClosed" => _localizer["Accounting_Error_PeriodClosed"].Value,
            "AnnualPeriodClosed" => _localizer["Expenses_Error_AnnualPeriodClosed"].Value,
            "PeriodNotFound" => _localizer["Accounting_Error_PeriodClosed"].Value,
            "BeforeCutoverDate" => _localizer["Accounting_Error_BeforeCutoverDate"].Value,
            "CutoverDateNotConfigured" => _localizer["Inventory_Error_CutoverDateNotConfigured"].Value,
            "AccountMappingMissing" => _localizer["Accounting_Error_AccountMappingMissing"].Value,
            "AccountInactiveOrNonPostable" => _localizer["Accounting_Error_AccountInactiveOrNonPostable"].Value,
            "InvalidInventoryCostState" => _localizer["Inventory_Error_InvalidInventoryCostState"].Value,
            "InventoryValueWouldBecomeNegative" => _localizer["Inventory_Error_InventoryValueWouldBecomeNegative"].Value,
            "InvalidVariantUnit" => _localizer["Purchasing_Error_InvalidVariantUnit"].Value,
            "FractionalQuantityNotAllowed" => _localizer["Purchasing_Error_FractionalQuantityNotAllowed"].Value,
            "ConcurrencyConflict" => _localizer["Accounting_Error_ConcurrencyConflict"].Value,
            "LockTimeout" => _localizer["Users_Error_LockTimeout"].Value,
            _ => _localizer["Purchasing_Error_General"].Value
        };
    }
}
