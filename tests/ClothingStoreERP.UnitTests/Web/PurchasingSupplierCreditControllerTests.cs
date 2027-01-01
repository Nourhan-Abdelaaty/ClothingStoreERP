using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Web;

public sealed class PurchasingSupplierCreditControllerTests
{
    private static IStringLocalizer<SharedResource> CreateLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<SharedResource>>();
    }

    private static PurchasingController CreateController(IPurchasingUseCases purchasing)
    {
        var catalog = Proxy.Create<ICatalogUseCases>((_, _) => throw new NotSupportedException());
        var inventory = Proxy.Create<ClothingStoreERP.Application.Inventory.IInventoryUseCases>((_, _) =>
            Task.FromResult(ClothingStoreERP.Application.Inventory.InventoryResult<IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult>>.Success([])));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "admin-1"),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                "Test"))
        };

        return new PurchasingController(purchasing, catalog, inventory, CreateLocalizer())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };
    }

    [Fact]
    public async Task SupplierDetails_SupportsMoreThan100OpenInvoices_WithoutTruncation()
    {
        var supplierId = Guid.NewGuid();
        var openInvoices = Enumerable.Range(1, 115)
            .Select(i => new PurchaseInvoiceSummaryResult(
                Guid.NewGuid(),
                $"PINV-{i:0000}",
                null,
                supplierId,
                "Delta Fabrics",
                new DateOnly(2026, 2, 1),
                PurchaseInvoiceStatus.Approved,
                100m,
                0m,
                0m,
                100m,
                0m,
                InvoicePaymentState.Unpaid,
                "EGP",
                1,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow))
            .ToList();

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Delta Fabrics", "0100", null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierPayableSummaryAsync) => Task.FromResult(PurchasingResult<SupplierPayableSummaryResult>.Success(
                new SupplierPayableSummaryResult(11500m, 115, openInvoices))),
            nameof(IPurchasingUseCases.SearchPaymentsAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierPaymentResult>>.Success(
                new PagedResult<SupplierPaymentResult>([], 1, 25, 0))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(250m)),
            nameof(IPurchasingUseCases.SearchSupplierCreditEntriesAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(
                new PagedResult<SupplierCreditEntryResult>([], 1, 25, 0))),
            nameof(IPurchasingUseCases.SearchSupplierRefundsAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierRefundResult>>.Success(
                new PagedResult<SupplierRefundResult>([], 1, 25, 0))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);
        var result = await controller.SupplierDetails(supplierId);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierDetailsViewModel>(view.Model);
        Assert.Equal(11500m, model.UnpaidPayableBalance);
        Assert.Equal(115, model.OpenInvoiceCount);
        Assert.Equal(115, model.OpenInvoices.Count);
        Assert.Equal(250m, model.SupplierCreditBalance);
    }

    [Fact]
    public async Task SupplierDetails_RequestsLatestFivePreviewRows_ForPaymentsCreditLedgerAndRefunds()
    {
        var supplierId = Guid.NewGuid();
        SupplierPaymentSearchCriteria? capturedPaymentCriteria = null;
        SupplierCreditEntrySearchCriteria? capturedCreditCriteria = null;
        SupplierRefundSearchCriteria? capturedRefundCriteria = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Delta Fabrics", "0100", null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierPayableSummaryAsync) => Task.FromResult(PurchasingResult<SupplierPayableSummaryResult>.Success(
                new SupplierPayableSummaryResult(0m, 0, []))),
            nameof(IPurchasingUseCases.SearchPaymentsAsync) => CapturePayment((SupplierPaymentSearchCriteria)args![0]!),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(0m)),
            nameof(IPurchasingUseCases.SearchSupplierCreditEntriesAsync) => CaptureCredit((SupplierCreditEntrySearchCriteria)args![0]!),
            nameof(IPurchasingUseCases.SearchSupplierRefundsAsync) => CaptureRefund((SupplierRefundSearchCriteria)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> CapturePayment(SupplierPaymentSearchCriteria criteria)
        {
            capturedPaymentCriteria = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<SupplierPaymentResult>>.Success(
                new PagedResult<SupplierPaymentResult>([], criteria.PageNumber, criteria.PageSize, 55)));
        }

        Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> CaptureCredit(SupplierCreditEntrySearchCriteria criteria)
        {
            capturedCreditCriteria = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(
                new PagedResult<SupplierCreditEntryResult>([], criteria.PageNumber, criteria.PageSize, 60)));
        }

        Task<PurchasingResult<PagedResult<SupplierRefundResult>>> CaptureRefund(SupplierRefundSearchCriteria criteria)
        {
            capturedRefundCriteria = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<SupplierRefundResult>>.Success(
                new PagedResult<SupplierRefundResult>([], criteria.PageNumber, criteria.PageSize, 40)));
        }

        var controller = CreateController(purchasing);
        var result = await controller.SupplierDetails(supplierId);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierDetailsViewModel>(view.Model);

        Assert.NotNull(capturedPaymentCriteria);
        Assert.Equal(supplierId, capturedPaymentCriteria!.SupplierId);
        Assert.Equal(1, capturedPaymentCriteria.PageNumber);
        Assert.Equal(5, capturedPaymentCriteria.PageSize);

        Assert.NotNull(capturedCreditCriteria);
        Assert.Equal(supplierId, capturedCreditCriteria!.SupplierId);
        Assert.Equal(1, capturedCreditCriteria.PageNumber);
        Assert.Equal(5, capturedCreditCriteria.PageSize);

        Assert.NotNull(capturedRefundCriteria);
        Assert.Equal(supplierId, capturedRefundCriteria!.SupplierId);
        Assert.Equal(1, capturedRefundCriteria.PageNumber);
        Assert.Equal(5, capturedRefundCriteria.PageSize);

        Assert.Equal(55, model.Payments.TotalCount);
        Assert.Equal(60, model.CreditEntries.TotalCount);
        Assert.Equal(40, model.Refunds.TotalCount);
    }

    [Fact]
    public async Task SupplierCreditLedger_PassesFiltersAndPagination_ToUseCase()
    {
        var supplierId = Guid.NewGuid();
        SupplierCreditEntrySearchCriteria? captured = null;
        var fromDate = new DateOnly(2026, 1, 1);
        var toDate = new DateOnly(2026, 12, 31);

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Delta Fabrics", "0100", null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(320m)),
            nameof(IPurchasingUseCases.SearchSupplierCreditEntriesAsync) => Capture((SupplierCreditEntrySearchCriteria)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> Capture(SupplierCreditEntrySearchCriteria criteria)
        {
            captured = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(
                new PagedResult<SupplierCreditEntryResult>([], criteria.PageNumber, criteria.PageSize, 12)));
        }

        var controller = CreateController(purchasing);
        var result = await controller.SupplierCreditLedger(new SupplierCreditLedgerSearchViewModel
        {
            SupplierId = supplierId,
            EntryType = SupplierCreditEntryType.InvoiceSettlement,
            Direction = SupplierCreditDirection.Debit,
            FromDate = fromDate,
            ToDate = toDate,
            PageNumber = 2,
            PageSize = 10
        });

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierCreditLedgerSearchViewModel>(view.Model);

        Assert.NotNull(captured);
        Assert.Equal(supplierId, captured!.SupplierId);
        Assert.Equal(SupplierCreditEntryType.InvoiceSettlement, captured.EntryType);
        Assert.Equal(SupplierCreditDirection.Debit, captured.Direction);
        Assert.Equal(fromDate, captured.FromDate);
        Assert.Equal(toDate, captured.ToDate);
        Assert.Equal(2, captured.PageNumber);
        Assert.Equal(10, captured.PageSize);
        Assert.Equal(320m, model.SupplierCreditBalance);
        Assert.Equal(12, model.Results.TotalCount);
    }

    [Fact]
    public async Task SupplierRefunds_PassesFiltersAndPagination_ToUseCase()
    {
        var supplierId = Guid.NewGuid();
        SupplierRefundSearchCriteria? captured = null;
        var fromDate = new DateOnly(2026, 2, 1);
        var toDate = new DateOnly(2026, 3, 1);

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.SearchSuppliersAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierResult>>.Success(
                new PagedResult<SupplierResult>([], 1, 100, 0))),
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Delta Fabrics", "0100", null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(150m)),
            nameof(IPurchasingUseCases.SearchSupplierRefundsAsync) => Capture((SupplierRefundSearchCriteria)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<PagedResult<SupplierRefundResult>>> Capture(SupplierRefundSearchCriteria criteria)
        {
            captured = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<SupplierRefundResult>>.Success(
                new PagedResult<SupplierRefundResult>([], criteria.PageNumber, criteria.PageSize, 9)));
        }

        var controller = CreateController(purchasing);
        var result = await controller.SupplierRefunds(new SupplierRefundSearchViewModel
        {
            SupplierId = supplierId,
            PaymentMethod = PaymentMethod.BankTransfer,
            FromDate = fromDate,
            ToDate = toDate,
            PageNumber = 2,
            PageSize = 5
        });

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierRefundSearchViewModel>(view.Model);

        Assert.NotNull(captured);
        Assert.Equal(supplierId, captured!.SupplierId);
        Assert.Equal(PaymentMethod.BankTransfer, captured.PaymentMethod);
        Assert.Equal(fromDate, captured.FromDate);
        Assert.Equal(toDate, captured.ToDate);
        Assert.Equal(2, captured.PageNumber);
        Assert.Equal(5, captured.PageSize);
        Assert.Equal(150m, model.SelectedSupplierCreditBalance);
        Assert.Equal(9, model.Results.TotalCount);
    }

    [Fact]
    public async Task SearchSupplierCreditEntriesUseCase_ValidatesSupplierIdPaginationAndFilters()
    {
        var store = Proxy.Create<IPurchasingStore>((_, _) => throw new NotSupportedException("Store should not be called."));
        var useCases = new PurchasingUseCases(store, TimeProvider.System);

        var emptySupplier = await useCases.SearchSupplierCreditEntriesAsync(new SupplierCreditEntrySearchCriteria(Guid.Empty, 1, 25));
        Assert.Equal(PurchasingOutcome.NotFound, emptySupplier.Outcome);

        var badPage = await useCases.SearchSupplierCreditEntriesAsync(new SupplierCreditEntrySearchCriteria(Guid.NewGuid(), 0, 25));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badPage.Outcome);
        Assert.Contains(badPage.Errors!, e => e.Code == "InvalidPageNumber");

        var badSize = await useCases.SearchSupplierCreditEntriesAsync(new SupplierCreditEntrySearchCriteria(Guid.NewGuid(), 1, PurchasingDefaults.MaxPageSize + 1));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badSize.Outcome);
        Assert.Contains(badSize.Errors!, e => e.Code == "InvalidPageSize");

        var badRange = await useCases.SearchSupplierCreditEntriesAsync(
            new SupplierCreditEntrySearchCriteria(Guid.NewGuid(), 1, 25, FromDate: new DateOnly(2026, 5, 2), ToDate: new DateOnly(2026, 5, 1)));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badRange.Outcome);
        Assert.Contains(badRange.Errors!, e => e.Code == "InvalidDateRange");

        var badEntryType = await useCases.SearchSupplierCreditEntriesAsync(
            new SupplierCreditEntrySearchCriteria(Guid.NewGuid(), 1, 25, EntryType: (SupplierCreditEntryType)999));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badEntryType.Outcome);
        Assert.Contains(badEntryType.Errors!, e => e.Code == "InvalidCreditEntryType");

        var badDirection = await useCases.SearchSupplierCreditEntriesAsync(
            new SupplierCreditEntrySearchCriteria(Guid.NewGuid(), 1, 25, Direction: (SupplierCreditDirection)999));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badDirection.Outcome);
        Assert.Contains(badDirection.Errors!, e => e.Code == "InvalidCreditDirection");
    }

    [Fact]
    public async Task SearchSupplierRefundsUseCase_ValidatesPaymentMethod()
    {
        var store = Proxy.Create<IPurchasingStore>((_, _) => throw new NotSupportedException("Store should not be called."));
        var useCases = new PurchasingUseCases(store, TimeProvider.System);

        var badMethod = await useCases.SearchSupplierRefundsAsync(
            new SupplierRefundSearchCriteria(Guid.NewGuid(), null, null, 1, 25, PaymentMethod: (PaymentMethod)999));
        Assert.Equal(PurchasingOutcome.ValidationFailed, badMethod.Outcome);
        Assert.Contains(badMethod.Errors!, e => e.Code == "InvalidPaymentMethod");
    }

    [Fact]
    public async Task SettleSupplierCredit_Post_WhitelistsReturnTo_AndRedirectsCleanly()
    {
        var supplierId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        SettleSupplierCreditInput? captured = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.SettleSupplierCreditAsync) => CaptureSettle((SettleSupplierCreditInput)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<Guid>> CaptureSettle(SettleSupplierCreditInput input)
        {
            captured = input;
            return Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));
        }

        var controller = CreateController(purchasing);
        var result = await controller.SettleSupplierCredit(new SettleSupplierCreditFormViewModel
        {
            SupplierId = supplierId,
            PurchaseInvoiceId = invoiceId,
            Amount = 150m,
            SettlementDate = new DateOnly(2026, 3, 1),
            ReturnTo = "https://evil.example/steal"
        });

        Assert.NotNull(captured);
        Assert.Equal(invoiceId, captured!.PurchaseInvoiceId);
        Assert.Equal(supplierId, captured.ExpectedSupplierId);
        Assert.Equal(150m, captured.Amount);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchasingController.SupplierDetails), redirect.ActionName);
        Assert.Equal(supplierId, redirect.RouteValues!["id"]);
    }

    [Fact]
    public async Task SettleSupplierCredit_Post_CrossSupplierMismatch_ReturnsViewWithLocalizedError()
    {
        var supplierA = Guid.NewGuid();
        var invoiceFromSupplierB = Guid.NewGuid();

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.SettleSupplierCreditAsync) => Task.FromResult(
                PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceSupplierMismatch", "PurchaseInvoiceId"))),
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(
                PurchasingResult<SupplierResult>.Success(new SupplierResult(supplierA, "Supplier A", null, null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(
                PurchasingResult<decimal>.Success(300m)),
            nameof(IPurchasingUseCases.GetSupplierPayableSummaryAsync) => Task.FromResult(
                PurchasingResult<SupplierPayableSummaryResult>.Success(new SupplierPayableSummaryResult(0m, 0, []))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);
        var result = await controller.SettleSupplierCredit(new SettleSupplierCreditFormViewModel
        {
            SupplierId = supplierA,
            PurchaseInvoiceId = invoiceFromSupplierB,
            Amount = 100m,
            SettlementDate = new DateOnly(2026, 3, 1)
        });

        var view = Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        var err = Assert.Single(controller.ModelState["PurchaseInvoiceId"]!.Errors);
        Assert.Contains("does not belong", err.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        var model = Assert.IsType<SettleSupplierCreditFormViewModel>(view.Model);
        Assert.Equal(300m, model.AvailableCredit);
    }

    [Fact]
    public async Task InvoiceDetails_And_ReturnDetails_PopulateSupplierCreditBalance()
    {
        var supplierId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var returnId = Guid.NewGuid();

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetInvoiceAsync) => Task.FromResult(
                PurchasingResult<PurchaseInvoiceDetailResult>.Success(new PurchaseInvoiceDetailResult(
                    invoiceId, "PINV-0001", null, supplierId, "Supplier A", true,
                    new DateOnly(2026, 2, 1), PurchaseInvoiceStatus.Approved,
                    DiscountType.None, 0m, 100m, 0m, 100m, 0m, 0m, 100m, 100m, 0m,
                    InvoicePaymentState.Unpaid, "EGP", null, DateTimeOffset.UtcNow, "admin-1",
                    null, null, null, null, null, null, [], [], [], 0m, null, null))),
            nameof(IPurchasingUseCases.GetReturnAsync) => Task.FromResult(
                PurchasingResult<PurchaseReturnDetailResult>.Success(new PurchaseReturnDetailResult(
                    returnId, "PRET-0001", invoiceId, "PINV-0001", supplierId, "Supplier A",
                    new DateOnly(2026, 2, 2), PurchaseReturnStatus.Approved, "Defective", null,
                    50m, DateTimeOffset.UtcNow, "admin-1", null, null, null, null, null, null, []))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(
                PurchasingResult<decimal>.Success(42.50m)),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);

        var invView = Assert.IsType<ViewResult>(await controller.InvoiceDetails(invoiceId, CancellationToken.None));
        Assert.Equal(42.50m, Assert.IsType<PurchaseInvoiceDetailsViewModel>(invView.Model).SupplierCreditBalance);

        var retView = Assert.IsType<ViewResult>(await controller.ReturnDetails(returnId, CancellationToken.None));
        Assert.Equal(42.50m, Assert.IsType<PurchaseReturnDetailsViewModel>(retView.Model).SupplierCreditBalance);
    }

    [Fact]
    public async Task SettleSupplierCreditUseCase_RejectsEmptyExpectedSupplierId()
    {
        var store = Proxy.Create<IPurchasingStore>((_, _) => throw new NotSupportedException("Store should not be called."));
        var useCases = new PurchasingUseCases(store, TimeProvider.System);

        var result = await useCases.SettleSupplierCreditAsync(
            new SettleSupplierCreditInput(Guid.NewGuid(), 50m, new DateOnly(2026, 3, 1), null, ExpectedSupplierId: Guid.Empty),
            "admin-1");

        Assert.Equal(PurchasingOutcome.ValidationFailed, result.Outcome);
        Assert.Contains(result.Errors!, e => e.Code == "SupplierIdRequired");
    }

    [Fact]
    public async Task RecordSupplierRefund_Post_ClearsReferenceNumber_WhenPaymentMethodIsCash()
    {
        var supplierId = Guid.NewGuid();
        var returnId = Guid.NewGuid();
        RecordSupplierRefundInput? captured = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.RecordSupplierRefundAsync) => CaptureRefund((RecordSupplierRefundInput)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<Guid>> CaptureRefund(RecordSupplierRefundInput input)
        {
            captured = input;
            return Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));
        }

        var controller = CreateController(purchasing);
        var result = await controller.RecordSupplierRefund(new RecordSupplierRefundFormViewModel
        {
            SupplierId = supplierId,
            PurchaseReturnId = returnId,
            Amount = 75m,
            RefundDate = new DateOnly(2026, 3, 2),
            PaymentMethod = PaymentMethod.Cash,
            ReferenceNumber = "STALE-REF-123",
            ReturnTo = "return"
        });

        Assert.NotNull(captured);
        Assert.Null(captured!.ReferenceNumber);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchasingController.ReturnDetails), redirect.ActionName);
        Assert.Equal(returnId, redirect.RouteValues!["id"]);
    }

    [Fact]
    public async Task RecordSupplierRefund_Get_FiltersReturnsBySupplierId_NotPurchaseInvoiceId()
    {
        var supplierId = Guid.NewGuid();
        var returnId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        PurchaseReturnSearchCriteria? capturedCriteria = null;

        var expectedReturn = new PurchaseReturnSummaryResult(
            returnId,
            "PRET-0001",
            invoiceId,
            "PINV-0001",
            supplierId,
            "Supplier A",
            new DateOnly(2026, 3, 1),
            PurchaseReturnStatus.Approved,
            "Damaged",
            200m,
            1,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Supplier A", "0100", null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(900m)),
            nameof(IPurchasingUseCases.SearchReturnsAsync) => CaptureSearch((PurchaseReturnSearchCriteria)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> CaptureSearch(PurchaseReturnSearchCriteria criteria)
        {
            capturedCriteria = criteria;
            return Task.FromResult(PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Success(
                new PagedResult<PurchaseReturnSummaryResult>([expectedReturn], 1, PurchasingDefaults.MaxPageSize, 1)));
        }

        var controller = CreateController(purchasing);
        var result = await controller.RecordSupplierRefund(supplierId);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<RecordSupplierRefundFormViewModel>(view.Model);
        Assert.NotNull(capturedCriteria);
        Assert.Null(capturedCriteria!.PurchaseInvoiceId);
        Assert.Equal(supplierId, capturedCriteria.SupplierId);
        Assert.Equal(PurchaseReturnStatus.Approved, capturedCriteria.Status);
        var item = Assert.Single(model.EligibleReturns);
        Assert.Equal(returnId, item.Id);
    }

    [Fact]
    public async Task CreateReturn_Post_DraftWithRefund_ReturnsValidationError()
    {
        var invoiceId = Guid.NewGuid();
        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetInvoiceAsync) => Task.FromResult(
                PurchasingResult<PurchaseInvoiceDetailResult>.Success(new PurchaseInvoiceDetailResult(
                    invoiceId, "PINV-0001", null, Guid.NewGuid(), "Supplier A", true,
                    new DateOnly(2026, 2, 1), PurchaseInvoiceStatus.Approved,
                    DiscountType.FixedAmount, 50m, 500m, 50m, 450m, 0m, 450m, 0m, 450m, 0m,
                    InvoicePaymentState.Paid, "EGP", null, DateTimeOffset.UtcNow, "admin-1",
                    null, null, null, null, null, null, [], [], [], 0m, null, null))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(0m)),
            nameof(IPurchasingUseCases.GetReturnableInvoiceLinesAsync) => Task.FromResult(PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Success([])),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);
        var result = await controller.CreateReturn(new PurchaseReturnFormViewModel
        {
            PurchaseInvoiceId = invoiceId,
            Reason = "Damaged",
            SubmitAction = "draft",
            RefundAmount = 100m,
            RefundPaymentMethod = PaymentMethod.Cash,
            Lines = []
        }, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(PurchaseReturnFormViewModel.RefundAmount)));
    }

    [Fact]
    public async Task CreateReturn_Post_ApproveWithRefund_CallsAtomicUseCaseAndClearsCashReference()
    {
        var invoiceId = Guid.NewGuid();
        var createdReturnId = Guid.NewGuid();
        ImmediateSupplierRefundInput? capturedRefund = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.CreateAndApprovePurchaseReturnAsync) => Capture(args!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<Guid>> Capture(object?[] args)
        {
            capturedRefund = (ImmediateSupplierRefundInput?)args[1];
            return Task.FromResult(PurchasingResult<Guid>.Success(createdReturnId));
        }

        var controller = CreateController(purchasing);
        var result = await controller.CreateReturn(new PurchaseReturnFormViewModel
        {
            PurchaseInvoiceId = invoiceId,
            ReturnDate = new DateOnly(2026, 3, 2),
            Reason = "Damaged",
            SubmitAction = "approve",
            RefundAmount = 150m,
            RefundPaymentMethod = PaymentMethod.Cash,
            RefundReferenceNumber = "STALE",
            Lines = [new PurchaseReturnLineFormViewModel { PurchaseInvoiceLineId = Guid.NewGuid(), ReturnQuantity = 2m }]
        }, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchasingController.ReturnDetails), redirect.ActionName);
        Assert.Equal(createdReturnId, redirect.RouteValues!["id"]);
        Assert.NotNull(capturedRefund);
        Assert.Equal(150m, capturedRefund!.Amount);
        Assert.Null(capturedRefund.ReferenceNumber);
    }

    [Fact]
    public async Task ApproveReturn_Post_WithRefundAmount_CallsApprovePurchaseReturnWithRefund()
    {
        var returnId = Guid.NewGuid();
        ImmediateSupplierRefundInput? capturedRefund = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.ApprovePurchaseReturnWithRefundAsync) => Capture(args!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult> Capture(object?[] args)
        {
            capturedRefund = (ImmediateSupplierRefundInput?)args[1];
            return Task.FromResult(PurchasingResult.Success());
        }

        var controller = CreateController(purchasing);
        var result = await controller.ApproveReturn(returnId, refundAmount: 80m, refundPaymentMethod: PaymentMethod.BankTransfer, refundReferenceNumber: "REF-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchasingController.ReturnDetails), redirect.ActionName);
        Assert.NotNull(capturedRefund);
        Assert.Equal(80m, capturedRefund!.Amount);
        Assert.Equal(PaymentMethod.BankTransfer, capturedRefund.PaymentMethod);
        Assert.Equal("REF-1", capturedRefund.ReferenceNumber);
    }

    [Fact]
    public void NewPostActions_CarryValidateAntiForgeryToken_AndInheritAdminOnly()
    {
        var type = typeof(PurchasingController);
        var authorize = type.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);

        foreach (var methodName in new[] { nameof(PurchasingController.SettleSupplierCredit), nameof(PurchasingController.RecordSupplierRefund) })
        {
            var post = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Single(m => m.Name == methodName && m.GetCustomAttribute<HttpPostAttribute>() is not null);
            Assert.NotNull(post.GetCustomAttribute<ClothingStoreERP.Web.Authentication.HasScreenPermissionAttribute>());
            Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
    }

    [Fact]
    public void SupplierCreditNoteLocalizer_TranslatesSystemNotesInArabic_AndPreservesCustomOrEnglish()
    {
        var originalCulture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("ar-EG");
            var localizer = CreateLocalizer();

            Assert.Equal(
                "صرف استرداد رقم SREF-20261231-EF64B0F4",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Refund payout SREF-20261231-EF64B0F4",
                    isArabic: true));
            Assert.Equal(
                "رصيد دائن من مرتجع المشتريات PRET-20261231-0EE2A28F",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Credit from purchase return PRET-20261231-0EE2A28F",
                    isArabic: true));
            Assert.Equal(
                "استرداد لمرتجع المشتريات PRET-20270101-F6373720",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Refund for purchase return PRET-20270101-F6373720",
                    isArabic: true));
            Assert.Equal(
                "رصيد افتتاحي بتاريخ 2026-12-01",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Opening balance on 2026-12-01",
                    isArabic: true));
            Assert.Equal(
                "Custom Arabic note",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Custom Arabic note",
                    isArabic: true));
            Assert.Equal(
                "-",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    null,
                    isArabic: true));
            Assert.Equal(
                "Refund payout SREF-20261231-EF64B0F4",
                ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(
                    localizer,
                    "Refund payout SREF-20261231-EF64B0F4",
                    isArabic: false));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _data = new();
        public IDictionary<string, object?> LoadTempData(HttpContext context) => new Dictionary<string, object?>(_data);
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _data = new(values);
    }

    public class Proxy : DispatchProxy
    {
        private Func<MethodInfo?, object?[]?, object?>? _handler;

        public static T Create<T>(Func<MethodInfo?, object?[]?, object?> handler) where T : class
        {
            var proxy = DispatchProxy.Create<T, Proxy>();
            ((Proxy)(object)proxy)._handler = handler;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            _handler?.Invoke(targetMethod, args);
    }
}
