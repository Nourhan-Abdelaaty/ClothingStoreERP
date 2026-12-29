using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using System.Security.Claims;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class SalesController : Controller
{
    private const string DefaultWarehouseMissingCode = "DefaultWarehouseMissing";
    private const int MaxPreloadedVariants = 500;
    private const int MaxLiveSearchResults = 25;

    private readonly ISalesUseCases _sales;
    private readonly ICatalogUseCases _catalog;
    private readonly IInventoryUseCases _inventory;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public SalesController(
        ISalesUseCases sales,
        ICatalogUseCases catalog,
        IInventoryUseCases inventory,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(sales);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(localizer);

        _sales = sales;
        _catalog = catalog;
        _inventory = inventory;
        _localizer = localizer;
    }

    // --- Customers ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> Customers(CustomerSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? SalesDefaults.DefaultPageSize : model.PageSize;

        var result = await _sales.SearchCustomersAsync(
            new CustomerSearchCriteria(model.Name, model.IsActive, pageNumber, pageSize),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddSalesErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public IActionResult CreateCustomer()
    {
        return View(new CustomerFormViewModel());
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> CreateCustomer(CustomerFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _sales.CreateCustomerAsync(
            new CreateCustomerInput(model.Name, model.CreditLimit, model.Phone, model.Email, model.Address, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_CustomerCreated"].Value;
            return RedirectToAction(nameof(CustomerDetails), new { id = result.Value });
        }

        AddSalesErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> EditCustomer(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.GetCustomerAsync(id, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Customers));
        }

        var c = result.Value;
        return View(new CustomerFormViewModel
        {
            Id = c.Id,
            Name = c.Name,
            CreditLimit = c.CreditLimit,
            Phone = c.Phone,
            Email = c.Email,
            Address = c.Address,
            Notes = c.Notes
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> EditCustomer(CustomerFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid || !model.Id.HasValue)
        {
            return View(model);
        }

        var result = await _sales.UpdateCustomerAsync(
            new UpdateCustomerInput(model.Id.Value, model.Name, model.Phone, model.Email, model.Address, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            var creditResult = await _sales.UpdateCustomerCreditLimitAsync(
                new UpdateCustomerCreditLimitInput(model.Id.Value, model.CreditLimit),
                GetCurrentUserId(),
                cancellationToken);

            if (creditResult.Outcome != SalesOutcome.Succeeded)
            {
                AddSalesErrors(creditResult.Errors);
                return View(model);
            }

            TempData["Success"] = _localizer["Sales_Success_CustomerUpdated"].Value;
            return RedirectToAction(nameof(CustomerDetails), new { id = model.Id.Value });
        }

        AddSalesErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> CustomerDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.GetCustomerAsync(id, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Customers));
        }

        return View(new CustomerDetailsViewModel
        {
            Customer = result.Value,
            CreditLimitForm = new CustomerCreditLimitFormViewModel
            {
                CustomerId = result.Value.Id,
                NewCreditLimit = result.Value.CreditLimit
            }
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> UpdateCreditLimit(CustomerCreditLimitFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            TempData["Error"] = _localizer["Validation_Required"].Value;
            return RedirectToAction(nameof(CustomerDetails), new { id = model.CustomerId });
        }

        var result = await _sales.UpdateCustomerCreditLimitAsync(
            new UpdateCustomerCreditLimitInput(model.CustomerId, model.NewCreditLimit),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_CreditLimitUpdated"].Value;
        }
        else
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
        }

        return RedirectToAction(nameof(CustomerDetails), new { id = model.CustomerId });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> ToggleCustomerActive(Guid id, bool isActive, CancellationToken cancellationToken)
    {
        var result = await _sales.SetCustomerActiveAsync(id, isActive, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_CustomerUpdated"].Value;
        }
        else
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
        }

        return RedirectToAction(nameof(CustomerDetails), new { id });
    }

    // --- POS ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesPos)]
    public async Task<IActionResult> Pos(CancellationToken cancellationToken)
    {
        var warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var defaultWarehouseId = warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? warehouses.FirstOrDefault()?.Id;
        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, defaultWarehouseId);
        var model = new PosViewModel
        {
            Warehouses = warehouses,
            WarehouseId = defaultWarehouseId,
            Customers = await LoadActiveCustomersAsync(cancellationToken),
            VariantOptions = variants,
            VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken),
            VariantPickerUsesLiveSearch = usesLiveSearch
        };
        return View(model);
    }

    [HttpGet]
    [HasAnyScreenPermission(ScreenPermissions.SalesPos, ScreenPermissions.SalesInvoices, ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> LookupVariant(string query, Guid? warehouseId, CancellationToken cancellationToken)
    {
        var result = await _sales.LookupVariantAsync(query, warehouseId, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            return NotFound(new { message = ResolveErrorMessage(result.Errors) });
        }

        return Ok(result.Value);
    }

    [HttpGet]
    [HasAnyScreenPermission(ScreenPermissions.SalesPos, ScreenPermissions.SalesInvoices, ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> SearchVariants(string? query, Guid? warehouseId = null, CancellationToken cancellationToken = default)
    {
        var term = query?.Trim() ?? string.Empty;
        var catalogResult = await _catalog.SearchAsync(
            new CatalogSearchCriteria(null, null, null, null, null, null, null, null, IncludeInactive: false),
            cancellationToken);
        if (catalogResult.Outcome != CatalogOutcome.Succeeded || catalogResult.Value is null)
        {
            return Ok(Array.Empty<VariantLookupResult>());
        }

        var matched = catalogResult.Value
            .SelectMany(p => p.Variants
                .Where(v => v.IsActive)
                .Select(v => new { Product = p, Variant = v }))
            .Where(x => string.IsNullOrEmpty(term)
                || x.Product.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || x.Variant.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(x.Variant.Barcode) && x.Variant.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrEmpty(x.Variant.Size) && x.Variant.Size.Contains(term, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrEmpty(x.Variant.Color) && x.Variant.Color.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => x.Product.Name)
            .ThenBy(x => x.Variant.Sku)
            .Take(MaxLiveSearchResults)
            .ToList();

        var stockMap = await BuildStockByVariantMapAsync(warehouseId, cancellationToken);
        var items = new List<VariantLookupResult>(matched.Count);
        foreach (var x in matched)
        {
            var unitsRes = await _catalog.ListVariantUnitsAsync(x.Variant.Id, includeInactive: false, cancellationToken);
            var availableUnits = unitsRes.Outcome == CatalogOutcome.Succeeded && unitsRes.Value is not null
                ? unitsRes.Value.Select(u => new VariantUnitOptionResult(
                    u.UnitOfMeasureId, u.UnitName, u.UnitSymbol, u.AllowFractions,
                    u.ConversionFactor, u.SellingPrice, u.Barcode,
                    u.IsBaseUnit, u.IsDefaultSalesUnit, u.IsDefaultPurchaseUnit)).ToList()
                : new List<VariantUnitOptionResult>();
            var defaultUnit = availableUnits.FirstOrDefault(u => u.IsDefaultSalesUnit)
                ?? availableUnits.FirstOrDefault(u => u.IsBaseUnit);

            items.Add(new VariantLookupResult(
                x.Product.Id,
                x.Variant.Id,
                x.Product.Name,
                x.Variant.Sku,
                x.Variant.Barcode,
                x.Variant.Size,
                x.Variant.Color,
                defaultUnit?.SellingPrice ?? x.Variant.SellingPrice,
                stockMap.GetValueOrDefault(x.Variant.Id, 0m),
                x.Product.IsActive && x.Variant.IsActive,
                defaultUnit?.UnitOfMeasureId,
                defaultUnit?.UnitName,
                defaultUnit?.ConversionFactor ?? 1m,
                defaultUnit?.AllowFractions ?? true,
                availableUnits));
        }

        return Ok(items);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesPos)]
    public async Task<IActionResult> CompletePos(PosViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        model.Customers = await LoadActiveCustomersAsync(cancellationToken);
        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, model.WarehouseId);
        model.VariantOptions = variants;
        model.VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken);
        model.VariantPickerUsesLiveSearch = usesLiveSearch;

        if (!ModelState.IsValid)
        {
            return View(nameof(Pos), model);
        }

        var lineInputs = model.Lines
            .Select(l => new SalesInvoiceLineInput(l.ProductVariantId, l.Quantity, l.LineDiscountType, l.LineDiscountValue, l.UnitPrice, l.UnitOfMeasureId))
            .ToList();
        var paymentInputs = model.Payments
            .Where(p => p.Amount > 0m)
            .Select(p => new PaymentMethodAllocationInput(
                p.PaymentMethod,
                p.Amount,
                p.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                    ? null
                    : p.ReferenceNumber))
            .ToList();

        var result = await _sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                model.CustomerId,
                model.SaleType,
                model.InvoiceDate,
                model.DiscountType,
                model.DiscountValue,
                lineInputs,
                paymentInputs,
                model.Notes,
                model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_PosCompleted"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = result.Value });
        }

        AddSalesErrors(result.Errors);
        return View(nameof(Pos), model);
    }

    // --- Sales Invoices ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> Invoices(SalesInvoiceSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? SalesDefaults.DefaultPageSize : model.PageSize;

        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var result = await _sales.SearchInvoicesAsync(
            new SalesInvoiceSearchCriteria(model.InvoiceNumber, model.CustomerName, model.FromDate, model.ToDate, model.Status, pageNumber, pageSize, model.WarehouseId),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddSalesErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> CreateInvoice(CancellationToken cancellationToken)
    {
        var warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var defaultWarehouseId = warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? warehouses.FirstOrDefault()?.Id;
        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, defaultWarehouseId);
        return View(new SalesInvoiceFormViewModel
        {
            Warehouses = warehouses,
            WarehouseId = defaultWarehouseId,
            Customers = await LoadActiveCustomersAsync(cancellationToken),
            VariantOptions = variants,
            VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken),
            VariantPickerUsesLiveSearch = usesLiveSearch
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> CreateInvoice(SalesInvoiceFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        model.Customers = await LoadActiveCustomersAsync(cancellationToken);
        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, model.WarehouseId);
        model.VariantOptions = variants;
        model.VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken);
        model.VariantPickerUsesLiveSearch = usesLiveSearch;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var lineInputs = model.Lines
            .Select(l => new SalesInvoiceLineInput(l.ProductVariantId, l.Quantity, l.LineDiscountType, l.LineDiscountValue, l.UnitPrice, l.UnitOfMeasureId))
            .ToList();

        var initialPayments = (model.InitialPayments ?? [])
            .Where(p => p.Amount > 0m)
            .Select(p => new PaymentMethodAllocationInput(
                p.PaymentMethod,
                p.Amount,
                p.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                    ? null
                    : p.ReferenceNumber))
            .ToList();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // If Amount Paid > 0 is entered during creation, complete invoice + stock + real SalesPayment atomically.
        if (initialPayments.Count > 0)
        {
            var completeResult = await _sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    model.CustomerId,
                    model.SaleType,
                    model.InvoiceDate,
                    model.DiscountType,
                    model.DiscountValue,
                    lineInputs,
                    initialPayments,
                    model.Notes,
                    model.WarehouseId),
                GetCurrentUserId(),
                cancellationToken);

            if (completeResult.Outcome == SalesOutcome.Succeeded)
            {
                TempData["Success"] = _localizer["Sales_Success_InvoiceApproved"].Value;
                return RedirectToAction(nameof(InvoiceDetails), new { id = completeResult.Value });
            }

            AddSalesErrors(completeResult.Errors);
            return View(model);
        }

        var result = await _sales.CreateInvoiceDraftAsync(
            new CreateSalesInvoiceDraftInput(
                model.CustomerId,
                model.SaleType,
                model.InvoiceDate,
                model.DiscountType,
                model.DiscountValue,
                lineInputs,
                model.Notes,
                model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_InvoiceCreated"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = result.Value });
        }

        AddSalesErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> EditInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.GetInvoiceAsync(id, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Invoices));
        }

        var inv = result.Value;
        if (inv.Status != SalesInvoiceStatus.Draft)
        {
            TempData["Error"] = _localizer["Sales_Status_Approved"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id });
        }

        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, inv.WarehouseId);
        return View(new SalesInvoiceFormViewModel
        {
            Id = inv.Id,
            InvoiceNumber = inv.InvoiceNumber,
            WarehouseId = inv.WarehouseId,
            Warehouses = await LoadActiveWarehousesAsync(cancellationToken),
            CustomerId = inv.CustomerId,
            SaleType = inv.SaleType,
            InvoiceDate = inv.InvoiceDate,
            DiscountType = inv.DiscountType,
            DiscountValue = inv.DiscountValue,
            Notes = inv.Notes,
            Lines = inv.Lines.Select(l => new SalesInvoiceLineFormItem
            {
                ProductVariantId = l.ProductVariantId,
                UnitOfMeasureId = l.UnitOfMeasureId,
                Sku = l.SkuSnapshot,
                ProductName = l.ProductNameSnapshot,
                UnitPrice = l.UnitPrice,
                Quantity = l.Quantity,
                LineDiscountType = l.LineDiscountType,
                LineDiscountValue = l.LineDiscountValue
            }).ToList(),
            Customers = await LoadActiveCustomersAsync(cancellationToken),
            VariantOptions = variants,
            VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken),
            VariantPickerUsesLiveSearch = usesLiveSearch
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> EditInvoice(SalesInvoiceFormViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        model.Customers = await LoadActiveCustomersAsync(cancellationToken);
        var (variants, usesLiveSearch) = await LoadActiveVariantOptionsAsync(cancellationToken, model.WarehouseId);
        model.VariantOptions = variants;
        model.VariantUnitsByVariantId = await LoadVariantUnitsMapAsync(variants.Select(v => v.ProductVariantId), cancellationToken);
        model.VariantPickerUsesLiveSearch = usesLiveSearch;

        if (!model.Id.HasValue)
        {
            return RedirectToAction(nameof(Invoices));
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var lineInputs = model.Lines
            .Select(l => new SalesInvoiceLineInput(l.ProductVariantId, l.Quantity, l.LineDiscountType, l.LineDiscountValue, l.UnitPrice, l.UnitOfMeasureId))
            .ToList();

        var result = await _sales.UpdateInvoiceDraftAsync(
            new UpdateSalesInvoiceDraftInput(
                model.Id.Value,
                model.CustomerId,
                model.SaleType,
                model.InvoiceDate,
                model.DiscountType,
                model.DiscountValue,
                lineInputs,
                model.Notes,
                model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_InvoiceUpdated"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = model.Id.Value });
        }

        AddSalesErrors(result.Errors);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> InvoiceDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.GetInvoiceAsync(id, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Invoices));
        }

        return View(new SalesInvoiceDetailsViewModel { Invoice = result.Value });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> ApproveInvoice(ApproveSalesInvoiceViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var id = model.Id;

        var initialPayments = (model.InitialPayments ?? [])
            .Where(p => p.Amount > 0m)
            .Select(p => new PaymentMethodAllocationInput(
                p.PaymentMethod,
                p.Amount,
                p.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                    ? null
                    : p.ReferenceNumber))
            .ToList();

        var result = await _sales.ApproveInvoiceDraftAsync(
            new ApproveSalesInvoiceInput(id, initialPayments, model.PaymentNotes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_InvoiceApproved"].Value;
        }
        else
        {
            if (result.Errors?.Any(e => e.Code == DefaultWarehouseMissingCode) == true)
            {
                TempData[DefaultWarehouseMissingCode] = true;
            }

            TempData["Error"] = ResolveErrorMessage(result.Errors);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesInvoices)]
    public async Task<IActionResult> CancelInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.CancelInvoiceDraftAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_InvoiceCancelled"].Value;
        }
        else
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id });
    }

    // --- Customer Payments ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesPayments)]
    public async Task<IActionResult> Payments(SalesPaymentSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? SalesDefaults.DefaultPageSize : model.PageSize;

        model.Customers = await LoadAllCustomersForFilterAsync(cancellationToken);

        var result = await _sales.SearchPaymentsAsync(
            new SalesPaymentSearchCriteria(
                model.SalesInvoiceId,
                model.CustomerId,
                model.Status,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddSalesErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesPayments)]
    public async Task<IActionResult> CreatePayment(
        Guid? customerId,
        Guid? salesInvoiceId,
        CancellationToken cancellationToken)
    {
        var model = new CreateSalesPaymentViewModel
        {
            CustomerId = customerId,
            SalesInvoiceId = salesInvoiceId
        };

        await PopulateCreatePaymentModelAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesPayments)]
    public async Task<IActionResult> CreatePayment(
        CreateSalesPaymentViewModel model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var methodLines = model.MethodLines
            .Where(m => m.Amount > 0m)
            .Select(m => new PaymentMethodAllocationInput(
                m.PaymentMethod,
                m.Amount,
                m.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                    ? null
                    : m.ReferenceNumber))
            .ToList();

        if (methodLines.Count == 0)
        {
            ModelState.AddModelError(
                nameof(model.MethodLines),
                _localizer["Sales_Error_PaymentMethodsRequired"].Value);
        }

        if (!ModelState.IsValid || !model.SalesInvoiceId.HasValue)
        {
            await PopulateCreatePaymentModelAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _sales.RecordPaymentAsync(
            new RecordSalesPaymentInput(
                model.SalesInvoiceId.Value,
                model.PaymentDate,
                methodLines,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_PaymentRecorded"].Value;
            return RedirectToAction(nameof(InvoiceDetails), new { id = model.SalesInvoiceId.Value });
        }

        AddSalesErrors(result.Errors);
        await PopulateCreatePaymentModelAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesPayments)]
    public async Task<IActionResult> VoidPayment(
        VoidSalesPaymentViewModel model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            TempData["Error"] = _localizer["Sales_Error_VoidReasonRequired"].Value;
            return model.ReturnInvoiceId.HasValue
                ? RedirectToAction(nameof(InvoiceDetails), new { id = model.ReturnInvoiceId.Value })
                : RedirectToAction(nameof(Payments));
        }

        var result = await _sales.VoidPaymentAsync(
            new VoidSalesPaymentInput(model.PaymentId, model.Reason),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_PaymentVoided"].Value;
        }
        else
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
        }

        return model.ReturnInvoiceId.HasValue
            ? RedirectToAction(nameof(InvoiceDetails), new { id = model.ReturnInvoiceId.Value })
            : RedirectToAction(nameof(Payments));
    }

    // --- Customer Statement ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesCustomers)]
    public async Task<IActionResult> CustomerStatement(
        Guid id,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken cancellationToken)
    {
        var model = new CustomerStatementViewModel
        {
            CustomerId = id,
            FromDate = fromDate,
            ToDate = toDate
        };

        var result = await _sales.GetCustomerStatementAsync(
            new CustomerStatementCriteria(id, fromDate, toDate),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded && result.Value is not null)
        {
            model.Statement = result.Value;
        }
        else if (result.Outcome == SalesOutcome.NotFound)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Customers));
        }
        else
        {
            AddSalesErrors(result.Errors);
        }

        return View(model);
    }

    // --- Sales Returns & Exchanges ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> Returns(SalesReturnSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? SalesDefaults.DefaultPageSize : model.PageSize;

        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        model.Customers = await LoadAllCustomersForFilterAsync(cancellationToken);

        var result = await _sales.SearchReturnsAsync(
            new SalesReturnSearchCriteria(
                model.SalesInvoiceId,
                model.CustomerId,
                model.Status,
                model.ReturnType,
                model.FromDate,
                model.ToDate,
                pageNumber,
                pageSize,
                model.WarehouseId),
            cancellationToken);

        if (result.Outcome == SalesOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddSalesErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> ReturnDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sales.GetReturnAsync(id, cancellationToken);
        if (result.Outcome != SalesOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = ResolveErrorMessage(result.Errors);
            return RedirectToAction(nameof(Returns));
        }

        return View(new SalesReturnDetailsViewModel { SalesReturn = result.Value });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> CreateReturn(Guid? salesInvoiceId, CancellationToken cancellationToken)
    {
        var model = new CreateSalesReturnViewModel
        {
            SalesInvoiceId = salesInvoiceId
        };

        await PopulateCreateReturnModelAsync(model, preserveSubmittedLines: false, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.SalesReturns)]
    public async Task<IActionResult> CreateReturn(CreateSalesReturnViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var returnLines = model.Lines
            .Where(l => l.Quantity > 0m)
            .Select(l => new SalesReturnLineInput(l.SalesInvoiceLineId, l.Quantity, l.Notes))
            .ToList();

        if (returnLines.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Lines), _localizer["Sales_Error_ReturnLinesRequired"].Value);
        }

        var isExchange = model.ReturnType == SalesReturnType.Exchange;
        // Clear ModelState errors for blank/unused ReplacementPayments rows so cashiers are not blocked.
        for (var i = 0; i < (model.ReplacementPayments?.Count ?? 0); i++)
        {
            if (!isExchange || model.ReplacementPayments![i].Amount <= 0m)
            {
                var prefix = $"{nameof(model.ReplacementPayments)}[{i}]";
                foreach (var key in ModelState.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    ModelState.Remove(key);
                }
            }
        }

        IReadOnlyList<SalesInvoiceLineInput>? replacementLines = null;
        IReadOnlyList<PaymentMethodAllocationInput>? replacementPayments = null;

        if (isExchange)
        {
            replacementLines = model.ReplacementLines
                .Where(l => l.ProductVariantId != Guid.Empty && l.Quantity > 0m)
                .Select(l => new SalesInvoiceLineInput(
                    l.ProductVariantId,
                    l.Quantity,
                    l.LineDiscountType,
                    l.LineDiscountValue,
                    l.UnitPrice,
                    l.UnitOfMeasureId))
                .ToList();

            if (replacementLines.Count == 0)
            {
                ModelState.AddModelError(nameof(model.ReplacementLines), _localizer["Sales_Error_ReplacementLinesRequired"].Value);
            }

            replacementPayments = (model.ReplacementPayments ?? [])
                .Where(p => p.Amount > 0m)
                .Select(p => new PaymentMethodAllocationInput(
                    p.PaymentMethod,
                    p.Amount,
                    p.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                        ? null
                        : p.ReferenceNumber))
                .ToList();
        }

        if (!ModelState.IsValid || !model.SalesInvoiceId.HasValue || model.SalesInvoiceId.Value == Guid.Empty)
        {
            await PopulateCreateReturnModelAsync(model, preserveSubmittedLines: true, cancellationToken);
            return View(model);
        }

        var input = new CreateSalesReturnInput(
            model.SalesInvoiceId.Value,
            model.ReturnDate,
            model.ReturnType,
            model.Reason,
            returnLines,
            model.CashRefundAmount,
            model.CustomerCreditAmount,
            model.BalanceReductionAmount,
            replacementLines,
            isExchange ? model.ReplacementDiscountType : ClothingStoreERP.Domain.Purchasing.DiscountType.None,
            isExchange ? model.ReplacementDiscountValue : 0m,
            replacementPayments,
            model.Notes,
            model.WarehouseId);

        var result = await _sales.CreateAndApproveReturnAsync(input, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == SalesOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Sales_Success_ReturnApproved"].Value;
            return RedirectToAction(nameof(ReturnDetails), new { id = result.Value });
        }

        AddSalesErrors(result.Errors);
        await PopulateCreateReturnModelAsync(model, preserveSubmittedLines: true, cancellationToken);
        return View(model);
    }

    // --- Helpers ---

    private async Task<IReadOnlyList<CustomerResult>> LoadActiveCustomersAsync(CancellationToken cancellationToken)
    {
        var result = await _sales.SearchCustomersAsync(
            new CustomerSearchCriteria(IsActive: true, PageNumber: 1, PageSize: SalesDefaults.MaxPageSize),
            cancellationToken);
        return result.Outcome == SalesOutcome.Succeeded && result.Value is not null
            ? result.Value.Items
            : [];
    }

    private async Task<(IReadOnlyList<SalesVariantOptionViewModel> Options, bool UsesLiveSearch)> LoadActiveVariantOptionsAsync(
        CancellationToken cancellationToken,
        Guid? warehouseId = null)
    {
        var catalogResult = await _catalog.SearchAsync(
            new CatalogSearchCriteria(null, null, null, null, null, null, null, null, IncludeInactive: false),
            cancellationToken);

        if (catalogResult.Outcome != CatalogOutcome.Succeeded || catalogResult.Value is null)
        {
            return ([], false);
        }

        var activeVariants = catalogResult.Value
            .SelectMany(p => p.Variants
                .Where(v => v.IsActive)
                .Select(v => new { ProductName = p.Name, Variant = v }))
            .ToList();

        // Safeguard: never silently truncate or bloat the page for large catalogs (>500 active variants).
        if (activeVariants.Count > MaxPreloadedVariants)
        {
            return ([], true);
        }

        var stockMap = await BuildStockByVariantMapAsync(warehouseId, cancellationToken);

        var options = activeVariants
            .Select(x => new SalesVariantOptionViewModel(
                x.Variant.Id,
                x.ProductName,
                x.Variant.Sku,
                x.Variant.Barcode,
                x.Variant.Size,
                x.Variant.Color,
                x.Variant.SellingPrice,
                stockMap.GetValueOrDefault(x.Variant.Id, 0m)))
            .OrderBy(o => o.ProductName)
            .ThenBy(o => o.Sku)
            .ToList();

        return (options, false);
    }

    private async Task<Dictionary<Guid, decimal>> BuildStockByVariantMapAsync(Guid? warehouseId, CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, decimal>();
        const int maxPages = 5;
        for (var page = 1; page <= maxPages; page++)
        {
            var result = await _inventory.SearchBalancesAsync(
                new StockBalanceSearchCriteria(PageNumber: page, PageSize: InventoryDefaults.MaxPageSize, WarehouseId: warehouseId),
                cancellationToken);
            if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
            {
                break;
            }

            foreach (var item in result.Value.Items)
            {
                map[item.ProductVariantId] = item.QuantityOnHand;
            }

            if (page * InventoryDefaults.MaxPageSize >= result.Value.TotalCount)
            {
                break;
            }
        }

        return map;
    }

    private async Task<IReadOnlyList<CustomerResult>> LoadAllCustomersForFilterAsync(CancellationToken cancellationToken)
    {
        var result = await _sales.SearchCustomersAsync(
            new CustomerSearchCriteria(IsActive: null, PageNumber: 1, PageSize: SalesDefaults.MaxPageSize),
            cancellationToken);
        return result.Outcome == SalesOutcome.Succeeded && result.Value is not null
            ? result.Value.Items
            : [];
    }

    private async Task PopulateCreatePaymentModelAsync(
        CreateSalesPaymentViewModel model,
        CancellationToken cancellationToken)
    {
        model.Customers = await LoadActiveCustomersAsync(cancellationToken);

        if (model.SalesInvoiceId.HasValue && model.SalesInvoiceId.Value != Guid.Empty)
        {
            var invResult = await _sales.GetInvoiceAsync(model.SalesInvoiceId.Value, cancellationToken);
            if (invResult.Outcome == SalesOutcome.Succeeded && invResult.Value is not null)
            {
                model.SelectedInvoice = invResult.Value;
                if (!model.CustomerId.HasValue && invResult.Value.CustomerId.HasValue)
                {
                    model.CustomerId = invResult.Value.CustomerId;
                }
            }
        }

        if (model.CustomerId.HasValue && model.CustomerId.Value != Guid.Empty)
        {
            var custResult = await _sales.GetCustomerAsync(model.CustomerId.Value, cancellationToken);
            if (custResult.Outcome == SalesOutcome.Succeeded && custResult.Value is not null)
            {
                model.SelectedCustomer = custResult.Value;

                // Paginate through all approved invoices matching customer name so substring matches never crowd out unpaid invoices.
                var eligible = new List<SalesInvoiceSummaryResult>();
                var truncated = false;
                const int maxPages = 50;
                for (var page = 1; page <= maxPages; page++)
                {
                    var invSearch = await _sales.SearchInvoicesAsync(
                        new SalesInvoiceSearchCriteria(
                            CustomerName: custResult.Value.Name,
                            Status: SalesInvoiceStatus.Approved,
                            PageNumber: page,
                            PageSize: SalesDefaults.MaxPageSize),
                        cancellationToken);

                    if (invSearch.Outcome != SalesOutcome.Succeeded || invSearch.Value is null || invSearch.Value.Items.Count == 0)
                    {
                        break;
                    }

                    eligible.AddRange(invSearch.Value.Items.Where(i => i.CustomerId == model.CustomerId.Value && i.RemainingBalance > 0m));

                    if (page * SalesDefaults.MaxPageSize >= invSearch.Value.TotalCount)
                    {
                        break;
                    }

                    if (page == maxPages)
                    {
                        truncated = true;
                    }
                }

                model.InvoiceListTruncated = truncated;
                model.EligibleInvoices = eligible;
            }
        }

        if (model.MethodLines.Count == 0)
        {
            model.MethodLines.Add(new SalesPaymentMethodLineFormItem { PaymentMethod = SalesPaymentMethod.Cash });
        }
    }

    private async Task<IReadOnlyList<WarehouseSummaryResult>> LoadActiveWarehousesAsync(CancellationToken cancellationToken)
    {
        var result = await _inventory.ListWarehousesAsync(cancellationToken);
        return result.Outcome == InventoryOutcome.Succeeded && result.Value is not null
            ? result.Value.Where(w => w.IsActive).ToList()
            : [];
    }

    private async Task PopulateCreateReturnModelAsync(
        CreateSalesReturnViewModel model,
        bool preserveSubmittedLines,
        CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (model.SalesInvoiceId.HasValue && model.SalesInvoiceId.Value != Guid.Empty)
        {
            var invResult = await _sales.GetInvoiceAsync(model.SalesInvoiceId.Value, cancellationToken);
            if (invResult.Outcome == SalesOutcome.Succeeded && invResult.Value is not null)
            {
                var inv = invResult.Value;
                model.Invoice = inv;
                if (!model.WarehouseId.HasValue || model.WarehouseId.Value == Guid.Empty)
                {
                    model.WarehouseId = inv.WarehouseId;
                }

                if (inv.CustomerId.HasValue)
                {
                    var custResult = await _sales.GetCustomerAsync(inv.CustomerId.Value, cancellationToken);
                    if (custResult.Outcome == SalesOutcome.Succeeded && custResult.Value is not null)
                    {
                        model.Customer = custResult.Value;
                    }
                }

                var submittedByLineId = preserveSubmittedLines
                    ? model.Lines
                        .GroupBy(l => l.SalesInvoiceLineId)
                        .ToDictionary(g => g.Key, g => g.First())
                    : [];

                model.Lines = inv.Lines
                    .Select(l =>
                    {
                        submittedByLineId.TryGetValue(l.Id, out var prev);
                        return new SalesReturnLineFormItem
                        {
                            SalesInvoiceLineId = l.Id,
                            Sku = l.SkuSnapshot,
                            ProductName = l.ProductNameSnapshot,
                            UnitNameSnapshot = l.UnitNameSnapshot,
                            OriginalQuantity = l.Quantity,
                            AlreadyReturnedQuantity = l.AlreadyReturnedQuantity,
                            ReturnableQuantity = l.ReturnableQuantity,
                            EffectiveNetLineTotal = l.EffectiveNetLineTotal,
                            Quantity = prev?.Quantity ?? 0m,
                            Notes = prev?.Notes
                        };
                    })
                    .ToList();
                return;
            }
        }

        // No specific invoice selected yet: load up to MaxPageSize approved invoices.
        var search = await _sales.SearchInvoicesAsync(
            new SalesInvoiceSearchCriteria(
                Status: SalesInvoiceStatus.Approved,
                PageNumber: 1,
                PageSize: SalesDefaults.MaxPageSize),
            cancellationToken);

        if (search.Outcome == SalesOutcome.Succeeded && search.Value is not null)
        {
            model.InvoiceListTruncated = search.Value.TotalCount > SalesDefaults.MaxPageSize;
            model.EligibleInvoices = search.Value.Items;
        }
    }

    private string GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private void AddSalesErrors(IReadOnlyList<SalesError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            return;
        }

        foreach (var error in errors)
        {
            if (error.Code == DefaultWarehouseMissingCode)
            {
                ViewData[DefaultWarehouseMissingCode] = true;
            }

            var localized = _localizer[$"Sales_Error_{error.Code}"];
            var message = localized.ResourceNotFound
                ? (error.Message ?? error.Code)
                : localized.Value;
            ModelState.AddModelError(error.Field ?? string.Empty, message);
        }
    }

    private string ResolveErrorMessage(IReadOnlyList<SalesError>? errors)
    {
        var first = errors?.FirstOrDefault();
        if (first is null)
        {
            return _localizer["Sales_Title"].Value;
        }

        var localized = _localizer[$"Sales_Error_{first.Code}"];
        return localized.ResourceNotFound ? (first.Message ?? first.Code) : localized.Value;
    }

    private async Task<Dictionary<Guid, IReadOnlyList<VariantUnitOptionResult>>> LoadVariantUnitsMapAsync(
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, IReadOnlyList<VariantUnitOptionResult>>();
        foreach (var variantId in variantIds.Distinct())
        {
            var res = await _catalog.ListVariantUnitsAsync(variantId, includeInactive: false, cancellationToken);
            if (res.Outcome == CatalogOutcome.Succeeded && res.Value is { Count: > 0 })
            {
                map[variantId] = res.Value.Select(u => new VariantUnitOptionResult(
                    u.UnitOfMeasureId, u.UnitName, u.UnitSymbol, u.AllowFractions,
                    u.ConversionFactor, u.SellingPrice, u.Barcode,
                    u.IsBaseUnit, u.IsDefaultSalesUnit, u.IsDefaultPurchaseUnit)).ToList();
            }
        }
        return map;
    }
}
