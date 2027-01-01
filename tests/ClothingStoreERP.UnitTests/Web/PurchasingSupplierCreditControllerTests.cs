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
        Assert.Equal(10, model.OpenInvoices.Count);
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

        foreach (var methodName in new[] { nameof(PurchasingController.SettleSupplierCredit), nameof(PurchasingController.RecordSupplierRefund), nameof(PurchasingController.VoidRefund) })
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

    [Fact]
    public async Task SupplierRefunds_LoadsMoreThan100SuppliersAcrossPages()
    {
        var pagesRequested = new List<int>();
        var totalSuppliers = 125;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.SearchSuppliersAsync) => HandleSearchSuppliers((SupplierSearchCriteria)args![0]!),
            nameof(IPurchasingUseCases.SearchSupplierRefundsAsync) => Task.FromResult(
                PurchasingResult<PagedResult<SupplierRefundResult>>.Success(new PagedResult<SupplierRefundResult>([], 1, 25, 0))),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<PagedResult<SupplierResult>>> HandleSearchSuppliers(SupplierSearchCriteria criteria)
        {
            pagesRequested.Add(criteria.PageNumber);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;
            var count = Math.Max(0, Math.Min(criteria.PageSize, totalSuppliers - skip));
            var items = Enumerable.Range(skip + 1, count)
                .Select(i => new SupplierResult(Guid.NewGuid(), $"Supplier {i}", null, null, null, null, true, DateTimeOffset.UtcNow, "admin", null, null))
                .ToList();
            return Task.FromResult(PurchasingResult<PagedResult<SupplierResult>>.Success(
                new PagedResult<SupplierResult>(items, criteria.PageNumber, criteria.PageSize, totalSuppliers)));
        }

        var controller = CreateController(purchasing);
        var result = await controller.SupplierRefunds(new SupplierRefundSearchViewModel());

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierRefundSearchViewModel>(view.Model);
        Assert.Equal([1, 2], pagesRequested);
        Assert.Equal(totalSuppliers, model.Suppliers.Count);
    }

    [Fact]
    public async Task ReturnableStock_ForwardsWarehouseIdAndReturnsUoMFields()
    {
        var invoiceId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        Guid? capturedWarehouseId = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetReturnableInvoiceLinesAsync) => HandleGetReturnable(args!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> HandleGetReturnable(object?[] args)
        {
            capturedWarehouseId = args.Length == 3 ? (Guid?)args[1] : null;
            IReadOnlyList<ReturnableInvoiceLineResult> lines =
            [
                new ReturnableInvoiceLineResult(
                    lineId, Guid.NewGuid(), "Shirt", Guid.NewGuid(), "SH-1",
                    2m, 0m, 2m, 1.5m, 120m, 0m, 0m,
                    Guid.NewGuid(), "Carton", 12m, 18m)
            ];
            return Task.FromResult(PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Success(lines));
        }

        var controller = CreateController(purchasing);
        var result = await controller.ReturnableStock(invoiceId, warehouseId, CancellationToken.None);

        Assert.Equal(warehouseId, capturedWarehouseId);
        var json = Assert.IsType<JsonResult>(result);
        var serialized = System.Text.Json.JsonSerializer.Serialize(json.Value);
        Assert.Contains("\"availableStockQuantity\":1.5", serialized);
        Assert.Contains("\"availableStockBaseQuantity\":18", serialized);
        Assert.Contains("\"conversionFactor\":12", serialized);
        Assert.Contains("\"unitName\":\"Carton\"", serialized);
    }

    [Fact]
    public async Task VoidRefund_ValidatesAndRedirectsToSupplierDetails()
    {
        var supplierId = Guid.NewGuid();
        var refundId = Guid.NewGuid();
        VoidSupplierRefundInput? captured = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.VoidSupplierRefundAsync) => HandleVoid((VoidSupplierRefundInput)args![0]!),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult> HandleVoid(VoidSupplierRefundInput input)
        {
            captured = input;
            return Task.FromResult(PurchasingResult.Success());
        }

        var controller = CreateController(purchasing);
        var result = await controller.VoidRefund(new VoidSupplierRefundFormViewModel
        {
            RefundId = refundId,
            ReturnSupplierId = supplierId,
            ReturnTo = "supplier",
            Reason = "Mistake"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PurchasingController.SupplierDetails), redirect.ActionName);
        Assert.Equal(supplierId, redirect.RouteValues?["id"]);
        Assert.NotNull(captured);
        Assert.Equal(refundId, captured!.RefundId);
        Assert.Equal("Mistake", captured.Reason);
    }

    [Fact]
    public async Task SupplierDetails_PaginatesOpenInvoicesAt10PerPage()
    {
        var supplierId = Guid.NewGuid();
        var openInvoices = Enumerable.Range(1, 15)
            .Select(i => new PurchaseInvoiceSummaryResult(
                Guid.NewGuid(), $"PINV-{i:00}", null, supplierId, "Supplier A",
                new DateOnly(2026, 12, 1), PurchaseInvoiceStatus.Approved,
                100m, 0m, 0m, 100m, 0m, InvoicePaymentState.Unpaid, "EGP", 1,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow))
            .ToList();

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierAsync) => Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(supplierId, "Supplier A", null, null, null, null, true, DateTimeOffset.UtcNow, "admin", null, null))),
            nameof(IPurchasingUseCases.GetSupplierPayableSummaryAsync) => Task.FromResult(PurchasingResult<SupplierPayableSummaryResult>.Success(
                new SupplierPayableSummaryResult(1500m, 15, openInvoices))),
            nameof(IPurchasingUseCases.SearchPaymentsAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierPaymentResult>>.Success(
                new PagedResult<SupplierPaymentResult>([], 1, 5, 0))),
            nameof(IPurchasingUseCases.GetSupplierCreditBalanceAsync) => Task.FromResult(PurchasingResult<decimal>.Success(0m)),
            nameof(IPurchasingUseCases.SearchSupplierCreditEntriesAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(
                new PagedResult<SupplierCreditEntryResult>([], 1, 5, 0))),
            nameof(IPurchasingUseCases.SearchSupplierRefundsAsync) => Task.FromResult(PurchasingResult<PagedResult<SupplierRefundResult>>.Success(
                new PagedResult<SupplierRefundResult>([], 1, 5, 0))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);
        var result = await controller.SupplierDetails(supplierId, openInvoicesPage: 2);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SupplierDetailsViewModel>(view.Model);
        Assert.Equal(15, model.OpenInvoiceCount);
        Assert.Equal(1500m, model.UnpaidPayableBalance);
        Assert.Equal(2, model.OpenInvoicesPageNumber);
        Assert.Equal(5, model.OpenInvoices.Count);
        Assert.Equal("PINV-11", model.OpenInvoices[0].InvoiceNumber);
    }

    [Fact]
    public async Task CreateReturn_DoesNotDropNegativeQuantity_AndForwardsRefundDate()
    {
        var invoiceId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var expectedRefundDate = new DateOnly(2026, 12, 20);
        CreatePurchaseReturnInput? capturedReturn = null;
        ImmediateSupplierRefundInput? capturedRefund = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) => m?.Name switch
        {
            nameof(IPurchasingUseCases.CreateAndApprovePurchaseReturnAsync) => Handle((CreatePurchaseReturnInput)args![0]!, (ImmediateSupplierRefundInput?)args[1]),
            _ => throw new NotSupportedException(m?.Name)
        });

        Task<PurchasingResult<Guid>> Handle(CreatePurchaseReturnInput input, ImmediateSupplierRefundInput? refund)
        {
            capturedReturn = input;
            capturedRefund = refund;
            return Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));
        }

        var controller = CreateController(purchasing);
        await controller.CreateReturn(new PurchaseReturnFormViewModel
        {
            PurchaseInvoiceId = invoiceId,
            ReturnDate = new DateOnly(2026, 12, 15),
            RefundDate = expectedRefundDate,
            RefundAmount = 50m,
            RefundPaymentMethod = PaymentMethod.Cash,
            Reason = "Damaged",
            SubmitAction = "approve",
            Lines = [new PurchaseReturnLineFormViewModel { PurchaseInvoiceLineId = lineId, ReturnQuantity = -2m }]
        }, CancellationToken.None);

        Assert.NotNull(capturedReturn);
        Assert.Single(capturedReturn!.Lines);
        Assert.Equal(-2m, capturedReturn.Lines[0].ReturnQuantity);
        Assert.NotNull(capturedRefund);
        Assert.Equal(expectedRefundDate, capturedRefund!.RefundDate);
    }

    [Theory]
    [InlineData("SupplierCreditLedger")]
    [InlineData("SupplierRefunds")]
    [InlineData("SupplierStatement")]
    public void SidebarNavigation_HighlightsSuppliersForCreditAndRefundPages(string action)
    {
        var identity = new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "Admin")],
            "TestAuth");
        var principal = new System.Security.Claims.ClaimsPrincipal(identity);

        var groups = ClothingStoreERP.Web.Navigation.SidebarNavigation.Build(principal, "Purchasing", action);
        var purchasingGroup = groups.Single(g => g.Key == "purchasing");
        var suppliersItem = purchasingGroup.Items.Single(i => i.Controller == "Purchasing" && i.Action == "Suppliers");

        Assert.True(purchasingGroup.IsCurrent);
        Assert.True(suppliersItem.IsActive);
    }

    [Fact]
    public void SidebarNavigation_HighlightsPaymentsForPaymentReceiptPage()
    {
        var identity = new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "Admin")],
            "TestAuth");
        var principal = new System.Security.Claims.ClaimsPrincipal(identity);

        var groups = ClothingStoreERP.Web.Navigation.SidebarNavigation.Build(principal, "Purchasing", "PaymentReceipt");
        var purchasingGroup = groups.Single(g => g.Key == "purchasing");
        var paymentsItem = purchasingGroup.Items.Single(i => i.Controller == "Purchasing" && i.Action == "Payments");

        Assert.True(purchasingGroup.IsCurrent);
        Assert.True(paymentsItem.IsActive);
    }

    [Fact]
    public void BuildSupplierStatement_ReconcilesInvoicesPaymentsReturnsSettlementsRefundsAndVoids()
    {
        var supplierId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        // Invoice 1: 1000.00 (Dec 1)
        var inv1Id = Guid.NewGuid();
        var inv1Line = PurchaseInvoiceLine.Create(inv1Id, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 10m, 10m, 0m, 100m);
        var inv1 = PurchaseInvoice.CreateDraft(inv1Id, "PINV-001", supplierId, new DateOnly(2026, 12, 1), DiscountType.None, 0m, t0, "u1", [inv1Line]);
        inv1.Approve(t0, "u1");

        // Active Payment: 800.00 (Dec 2) -> Payable = 200.00
        var payActive = SupplierPayment.Create(Guid.NewGuid(), "PAY-001", inv1Id, supplierId, 800m, new DateOnly(2026, 12, 2), PaymentMethod.Cash, t0.AddDays(1), "u1");

        // Voided Payment: 150.00 (Dec 3) -> MUST have zero impact
        var payVoid = SupplierPayment.Create(Guid.NewGuid(), "PAY-002", inv1Id, supplierId, 150m, new DateOnly(2026, 12, 3), PaymentMethod.Cash, t0.AddDays(2), "u1");
        payVoid.Void("Wrong entry", t0.AddDays(2), "u1");

        // Return against Inv1: 500.00 (Dec 4) -> 200 reduces payable to 0, 300 creates SupplierCredit!
        var retId = Guid.NewGuid();
        var retLine = PurchaseReturnLine.Create(retId, inv1Line.Id, inv1Line.ProductId, inv1Line.ProductVariantId, "SKU-1", 5m, 100m);
        var ret = PurchaseReturn.CreateDraft(retId, "PRET-001", inv1Id, supplierId, new DateOnly(2026, 12, 4), "Defect", t0.AddDays(3), "u1", [retLine]);
        ret.Approve(t0.AddDays(3), "u1");
        var creditFromRet = SupplierCreditEntry.CreateReturnCredit(supplierId, 300m, retId, t0.AddDays(3), "u1", "Overpayment credit");

        // Invoice 2: 400.00 (Dec 5) -> Payable = 400, Credit = 300, Net = +100
        var inv2Id = Guid.NewGuid();
        var inv2Line = PurchaseInvoiceLine.Create(inv2Id, Guid.NewGuid(), Guid.NewGuid(), "SKU-2", 4m, 4m, 0m, 100m);
        var inv2 = PurchaseInvoice.CreateDraft(inv2Id, "PINV-002", supplierId, new DateOnly(2026, 12, 5), DiscountType.None, 0m, t0.AddDays(4), "u1", [inv2Line]);
        inv2.Approve(t0.AddDays(4), "u1");

        // Internal Credit Settlement: 200.00 against Inv2 (Dec 6) -> Payable = 200, Credit = 100, Net = +100 (unchanged!)
        var settlement = SupplierCreditEntry.CreateInvoiceSettlement(supplierId, 200m, inv2Id, t0.AddDays(5), "u1", "Settled");

        // Active Cash Refund: 50.00 (Dec 7) -> Credit = 50, Net = +150
        var refundActive = SupplierRefund.Create(Guid.NewGuid(), "SREF-001", supplierId, 50m, new DateOnly(2026, 12, 7), PaymentMethod.Cash, t0.AddDays(6), "u1");
        var refundPayoutEntry = SupplierCreditEntry.CreateRefundPayout(supplierId, 50m, refundActive.Id, t0.AddDays(6), "u1");

        // Voided Cash Refund: 30.00 (Dec 8) -> MUST have zero net impact
        var refundVoid = SupplierRefund.Create(Guid.NewGuid(), "SREF-002", supplierId, 30m, new DateOnly(2026, 12, 8), PaymentMethod.Cash, t0.AddDays(7), "u1");
        var refundVoidPayout = SupplierCreditEntry.CreateRefundPayout(supplierId, 30m, refundVoid.Id, t0.AddDays(7), "u1");
        refundVoid.Void("Bank bounce", t0.AddDays(7), "u1");
        var refundVoidReversal = SupplierCreditEntry.CreateRefundVoidReversal(supplierId, 30m, refundVoid.Id, t0.AddDays(7).AddMinutes(1), "u1");

        var full = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.BuildSupplierStatement(
            supplierId,
            "ACME Textiles",
            new SupplierStatementCriteria(supplierId),
            [inv1, inv2],
            [payActive, payVoid],
            [ret],
            [refundActive, refundVoid],
            [creditFromRet, settlement, refundPayoutEntry, refundVoidPayout, refundVoidReversal]);

        // Unpaid payable = 200 (Inv2 after 200 settlement); Credit = 300 - 200 - 50 - 30 + 30 = 50; Net = 150!
        Assert.Equal(200m, full.UnpaidPayableBalance);
        Assert.Equal(50m, full.SupplierCreditBalance);
        Assert.Equal(150m, full.NetBalance);
        Assert.Equal(full.NetBalance, full.ClosingBalance);
        Assert.Equal(full.OpeningBalance + full.TotalPeriodCredit - full.TotalPeriodDebit, full.ClosingBalance);

        // Verify voided rows stay visible with zero balance impact
        var voidPayRow = Assert.Single(full.Rows, r => r.DocumentNumber == "PAY-002");
        Assert.True(voidPayRow.IsVoided);
        Assert.Equal(200m, voidPayRow.RunningBalance);

        var returnRow = Assert.Single(full.Rows, r => r.DocumentNumber == "PRET-001");
        Assert.Equal(-300m, returnRow.RunningBalance);

        var settlementRow = Assert.Single(full.Rows, r => r.EntryType == SupplierStatementEntryType.CreditSettlement);
        Assert.Equal(0m, settlementRow.Debit);
        Assert.Equal(0m, settlementRow.Credit);
        Assert.Equal(200m, settlementRow.ReferenceAmount);
        Assert.Equal(100m, settlementRow.RunningBalance);

        var voidRefundRow = Assert.Single(full.Rows, r => r.DocumentNumber == "SREF-002");
        Assert.True(voidRefundRow.IsVoided);
        Assert.Equal(150m, voidRefundRow.RunningBalance);

        // Date-windowed statement preserves OpeningBalance and ClosingBalance identity
        var windowed = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.BuildSupplierStatement(
            supplierId,
            "ACME Textiles",
            new SupplierStatementCriteria(supplierId, FromDate: new DateOnly(2026, 12, 4), ToDate: new DateOnly(2026, 12, 6)),
            [inv1, inv2],
            [payActive, payVoid],
            [ret],
            [refundActive, refundVoid],
            [creditFromRet, settlement, refundPayoutEntry, refundVoidPayout, refundVoidReversal]);

        Assert.Equal(200m, windowed.OpeningBalance);
        Assert.Equal(400m, windowed.TotalPeriodCredit);
        Assert.Equal(500m, windowed.TotalPeriodDebit);
        Assert.Equal(100m, windowed.ClosingBalance);
        Assert.Equal(windowed.OpeningBalance + windowed.TotalPeriodCredit - windowed.TotalPeriodDebit, windowed.ClosingBalance);
        Assert.Equal(150m, windowed.NetBalance);
    }

    [Fact]
    public void PurchasingExcelService_BuildsValidXlsxWorkbooksWithRtlAndNumericCells()
    {
        var service = new ClothingStoreERP.Web.Services.PurchasingExcelService();
        var localizer = CreateLocalizer();
        var supplierId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var payment = new SupplierPaymentResult(
            Guid.NewGuid(), "PAY-1", Guid.NewGuid(), "PINV-100", supplierId, "المورد & <الاختبار>",
            400m, "EGP", new DateOnly(2026, 12, 11), PaymentMethod.Cash,
            SupplierPaymentStatus.Active, null, null, now, "u1", null, null, null);

        var invoice = new PurchaseInvoiceDetailResult(
            Guid.NewGuid(), "PINV-100", "SUP-1", supplierId, "المورد & <الاختبار>", true,
            new DateOnly(2026, 12, 10), PurchaseInvoiceStatus.Approved,
            DiscountType.FixedAmount, 100m, 1000m, 100m, 900m, 0m, 400m, 900m, 500m, 0m,
            InvoicePaymentState.PartiallyPaid, "EGP", "ملاحظة اختبار",
            now, "u1", null, null, now, "u1", null, null,
            [new PurchaseInvoiceLineResult(
                Guid.NewGuid(), Guid.NewGuid(), "قميص قطن", Guid.NewGuid(), "SKU-1", "SKU-1",
                10m, 10m, 0m, 100m, 1000m, null, 0m, 10m)],
            [payment],
            []);

        var ret = new PurchaseReturnDetailResult(
            Guid.NewGuid(), "PRET-1", invoice.Id, "PINV-100", supplierId, "المورد",
            new DateOnly(2026, 12, 12), PurchaseReturnStatus.Approved, "Defective", null, 90m,
            now, "u1", null, null, now, "u1", null, null,
            [new PurchaseReturnLineResult(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "قميص", Guid.NewGuid(), "SKU-1", "SKU-1",
                1m, 100m, 90m, null, GrossReturnAmount: 100m, ProratedDiscountAmount: 10m)],
            GrossTotalReturnAmount: 100m,
            TotalProratedDiscountAmount: 10m);

        var statement = new SupplierStatementResult(
            supplierId, "المورد", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31),
            0m, 400m, 900m, 500m, 500m, 0m, 500m,
            [new SupplierStatementRow(new DateOnly(2026, 12, 10), now, "PINV-100", SupplierStatementEntryType.PurchaseInvoice, "Approved", false, 0m, 900m, 900m, null, "Note", invoice.Id)],
            []);

        var cases = new (byte[] Bytes, int ExpectedSheets)[]
        {
            (service.BuildInvoiceWorkbook(invoice, localizer, rightToLeft: true), 3),
            (service.BuildReturnWorkbook(ret, localizer, rightToLeft: true), 2),
            (service.BuildPaymentReceiptWorkbook(payment, localizer, rightToLeft: true), 1),
            (service.BuildSupplierStatementWorkbook(statement, localizer, rightToLeft: true), 1)
        };

        foreach (var (bytes, expectedSheets) in cases)
        {
            Assert.NotEmpty(bytes);
            using var ms = new MemoryStream(bytes);
            using var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
            Assert.NotNull(zip.GetEntry("xl/styles.xml"));
            for (var i = 1; i <= expectedSheets; i++)
            {
                var sheetEntry = zip.GetEntry($"xl/worksheets/sheet{i}.xml");
                Assert.NotNull(sheetEntry);
                using var reader = new StreamReader(sheetEntry!.Open());
                var xml = reader.ReadToEnd();
                Assert.Contains("rightToLeft=\"1\"", xml);
                Assert.DoesNotContain("Catalog_Unit", xml);
                // Ensure valid XML parsing (catches escaping bugs like '&' / '<').
                System.Xml.Linq.XDocument.Parse(xml);
            }
        }
    }

    [Fact]
    public async Task SupplierStatement_Exports_And_PaymentReceipt_ReturnExpectedResults()
    {
        var supplierId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var returnId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var payment = new SupplierPaymentResult(
            paymentId, "PAY-10", invoiceId, "PINV-10", supplierId, "ACME",
            250m, "EGP", new DateOnly(2026, 12, 10), PaymentMethod.Cash,
            SupplierPaymentStatus.Active, null, null, now, "u1", null, null, null);

        var invoice = new PurchaseInvoiceDetailResult(
            invoiceId, "PINV-10", null, supplierId, "ACME", true,
            new DateOnly(2026, 12, 10), PurchaseInvoiceStatus.Approved,
            DiscountType.None, 0m, 500m, 0m, 500m, 0m, 250m, 500m, 250m, 0m,
            InvoicePaymentState.PartiallyPaid, "EGP", null,
            now, "u1", null, null, now, "u1", null, null, [], [payment], []);

        var ret = new PurchaseReturnDetailResult(
            returnId, "PRET-10", invoiceId, "PINV-10", supplierId, "ACME",
            new DateOnly(2026, 12, 11), PurchaseReturnStatus.Approved, "Reason", null, 100m,
            now, "u1", null, null, now, "u1", null, null, []);

        var statement = new SupplierStatementResult(
            supplierId, "ACME", null, null, 0m, 250m, 500m, 250m, 250m, 0m, 250m, [], []);

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name switch
        {
            nameof(IPurchasingUseCases.GetSupplierStatementAsync) => Task.FromResult(PurchasingResult<SupplierStatementResult>.Success(statement)),
            nameof(IPurchasingUseCases.GetInvoiceAsync) => Task.FromResult(PurchasingResult<PurchaseInvoiceDetailResult>.Success(invoice)),
            nameof(IPurchasingUseCases.GetReturnAsync) => Task.FromResult(PurchasingResult<PurchaseReturnDetailResult>.Success(ret)),
            nameof(IPurchasingUseCases.GetPaymentAsync) => Task.FromResult(PurchasingResult<SupplierPaymentResult>.Success(payment)),
            _ => throw new NotSupportedException(m?.Name)
        });

        var controller = CreateController(purchasing);

        var stmtView = Assert.IsType<ViewResult>(await controller.SupplierStatement(supplierId));
        Assert.Same(statement, Assert.IsType<SupplierStatementViewModel>(stmtView.Model).Statement);

        var receiptView = Assert.IsType<ViewResult>(await controller.PaymentReceipt(paymentId));
        Assert.Same(payment, Assert.IsType<SupplierPaymentReceiptViewModel>(receiptView.Model).Payment);

        var stmtFile = Assert.IsType<FileContentResult>(await controller.ExportSupplierStatementExcel(supplierId));
        Assert.Equal(ClothingStoreERP.Web.Services.PurchasingExcelService.ContentType, stmtFile.ContentType);
        Assert.EndsWith(".xlsx", stmtFile.FileDownloadName);

        var invFile = Assert.IsType<FileContentResult>(await controller.ExportInvoiceExcel(invoiceId));
        Assert.Equal("purchase-invoice-PINV-10.xlsx", invFile.FileDownloadName);

        var retFile = Assert.IsType<FileContentResult>(await controller.ExportReturnExcel(returnId));
        Assert.Equal("purchase-return-PRET-10.xlsx", retFile.FileDownloadName);

        var payFile = Assert.IsType<FileContentResult>(await controller.ExportPaymentExcel(paymentId));
        Assert.Equal("supplier-payment-PAY-10.xlsx", payFile.FileDownloadName);
    }

    [Fact]
    public async Task VoidRefund_ValidModel_RedirectsToSupplierDetailsOrRefunds_AndSetsSuccess()
    {
        var refundId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        VoidSupplierRefundInput? captured = null;

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) =>
        {
            if (m?.Name == nameof(IPurchasingUseCases.VoidSupplierRefundAsync))
            {
                captured = (VoidSupplierRefundInput)args![0]!;
                return Task.FromResult(PurchasingResult.Success());
            }

            throw new NotSupportedException(m?.Name);
        });

        var controller = CreateController(purchasing);

        var toSupplier = Assert.IsType<RedirectToActionResult>(await controller.VoidRefund(new VoidSupplierRefundFormViewModel
        {
            RefundId = refundId,
            ReturnSupplierId = supplierId,
            ReturnTo = "supplier",
            Reason = "Duplicate entry"
        }));
        Assert.Equal(nameof(PurchasingController.SupplierDetails), toSupplier.ActionName);
        Assert.Equal(supplierId, toSupplier.RouteValues!["id"]);
        Assert.NotNull(captured);
        Assert.Equal(refundId, captured!.RefundId);
        Assert.Equal("Duplicate entry", captured.Reason);
        Assert.True(controller.TempData.ContainsKey("Success"));

        var toRefunds = Assert.IsType<RedirectToActionResult>(await controller.VoidRefund(new VoidSupplierRefundFormViewModel
        {
            RefundId = refundId,
            ReturnSupplierId = supplierId,
            ReturnTo = null,
            Reason = "Correction"
        }));
        Assert.Equal(nameof(PurchasingController.SupplierRefunds), toRefunds.ActionName);
        Assert.Equal(supplierId, toRefunds.RouteValues!["SupplierId"]);
    }

    [Fact]
    public async Task VoidRefund_WhenUserLacksSuppliersPermission_RedirectsToPayments()
    {
        var refundId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) => m?.Name == nameof(IPurchasingUseCases.VoidSupplierRefundAsync)
            ? Task.FromResult(PurchasingResult.Success())
            : throw new NotSupportedException(m?.Name));
        var catalog = Proxy.Create<ICatalogUseCases>((_, _) => throw new NotSupportedException());
        var inventory = Proxy.Create<IInventoryUseCases>((_, _) => throw new NotSupportedException());
        var permissions = Proxy.Create<ClothingStoreERP.Application.Authentication.IScreenPermissionService>((m, _) =>
            m?.Name == nameof(ClothingStoreERP.Application.Authentication.IScreenPermissionService.GetAllowedScreensAsync)
                ? Task.FromResult<IReadOnlySet<string>>(new HashSet<string>([ClothingStoreERP.Application.Authentication.ScreenPermissions.PurchasingPayments]))
                : throw new NotSupportedException(m?.Name));

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "pay-user-1"),
                    new Claim(ClaimTypes.Role, "Cashier")
                ],
                "Test"))
        };

        var controller = new PurchasingController(purchasing, catalog, inventory, CreateLocalizer(), screenPermissions: permissions)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };

        var redirect = Assert.IsType<RedirectToActionResult>(await controller.VoidRefund(new VoidSupplierRefundFormViewModel
        {
            RefundId = refundId,
            ReturnSupplierId = supplierId,
            ReturnTo = "supplier",
            Reason = "Mistake"
        }));
        Assert.Equal(nameof(PurchasingController.Payments), redirect.ActionName);
        Assert.Equal(supplierId, redirect.RouteValues!["SupplierId"]);
    }

    [Fact]
    public async Task VoidRefund_InvalidModelAndConflicts_SetLocalizedErrors()
    {
        var localizer = CreateLocalizer();
        var callCount = 0;
        var nextError = "RefundAlreadyVoided";
        var purchasing = Proxy.Create<IPurchasingUseCases>((m, _) =>
        {
            if (m?.Name == nameof(IPurchasingUseCases.VoidSupplierRefundAsync))
            {
                callCount++;
                return Task.FromResult(PurchasingResult.Conflict(nextError));
            }

            throw new NotSupportedException(m?.Name);
        });

        var controller = CreateController(purchasing);
        controller.ModelState.AddModelError("Reason", "Required");
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(await controller.VoidRefund(new VoidSupplierRefundFormViewModel
        {
            RefundId = Guid.NewGuid(),
            Reason = ""
        }));
        Assert.Equal(nameof(PurchasingController.SupplierRefunds), invalidRedirect.ActionName);
        Assert.Equal(0, callCount);
        Assert.Equal(localizer["Purchasing_Error_VoidReasonRequired"].Value, controller.TempData["Error"]);

        controller.ModelState.Clear();
        await controller.VoidRefund(new VoidSupplierRefundFormViewModel { RefundId = Guid.NewGuid(), Reason = "x" });
        Assert.Equal(localizer["Purchasing_Error_RefundAlreadyVoided"].Value, controller.TempData["Error"]);

        nextError = "OriginalJournalEntryNotFound";
        await controller.VoidRefund(new VoidSupplierRefundFormViewModel { RefundId = Guid.NewGuid(), Reason = "x" });
        Assert.Equal(localizer["Purchasing_Error_OriginalJournalEntryNotFound"].Value, controller.TempData["Error"]);

        nextError = "PurchasingPersistenceFailure";
        await controller.VoidRefund(new VoidSupplierRefundFormViewModel { RefundId = Guid.NewGuid(), Reason = "x" });
        Assert.Equal(localizer["Purchasing_Error_PersistenceFailure"].Value, controller.TempData["Error"]);
    }

    [Fact]
    public void SupplierCreditNoteLocalizer_LocalizesVoidedPrefixInArabic_AndPreservesEnglish()
    {
        var localizer = CreateLocalizer();

        Assert.Equal("Voided: Entered twice", ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(localizer, "Voided: Entered twice", isArabic: false));

        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("ar-EG");
            var ar = ClothingStoreERP.Web.Localization.SupplierCreditNoteLocalizer.Localize(localizer, "Voided: خطأ في المبلغ", isArabic: true);
            Assert.Equal("ملغي: خطأ في المبلغ", ar);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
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
