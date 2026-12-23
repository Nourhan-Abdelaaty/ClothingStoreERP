using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class AccountingWebTests
{
    private static readonly DateTimeOffset BaseUtc = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 22);
    private const string AdminId = "admin-user-1";

    private static (AccountingController Controller, FakeAccountingUseCases UseCases) CreateController()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        var useCases = new FakeAccountingUseCases();
        var sales = NoOpProxy.Create<ISalesUseCases>();
        var purchasing = NoOpProxy.Create<IPurchasingUseCases>();
        var inventory = NoOpProxy.Create<IInventoryUseCases>();
        var controller = new AccountingController(useCases, sales, purchasing, inventory, localizer);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, AdminId),
                    new Claim(ClaimTypes.Name, "admin"),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                "Test",
                ClaimTypes.Name,
                ClaimTypes.Role))
        };

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return (controller, useCases);
    }

    [Fact]
    public void AccountingControllerEnforcesAdminOnlyPolicyAndNoDirectPersistenceDependency()
    {
        var type = typeof(AccountingController);
        var authorize = type.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal("AdminOnly", authorize!.Policy);

        var ctor = Assert.Single(type.GetConstructors());
        var paramTypes = ctor.GetParameters().Select(p => p.ParameterType).ToArray();
        Assert.Equal(
            [
                typeof(IAccountingUseCases),
                typeof(ISalesUseCases),
                typeof(IPurchasingUseCases),
                typeof(IInventoryUseCases),
                typeof(IStringLocalizer<SharedResource>)
            ],
            paramTypes);

        // No Delete action for journal entries or accounting records.
        var deleteActions = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.Name.Contains("Delete", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.Empty(deleteActions);
    }

    [Fact]
    public void EveryStateChangingPostActionCarriesValidateAntiForgeryToken()
    {
        var postMethods = typeof(AccountingController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<HttpPostAttribute>() is not null)
            .ToList();

        Assert.NotEmpty(postMethods);
        Assert.All(postMethods, method =>
            Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()));
    }

    [Fact]
    public void AccountHierarchyBuilderOrdersParentBeforeChildrenAndHandlesOrphans()
    {
        var rootId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var grandChildId = Guid.NewGuid();
        var orphanId = Guid.NewGuid();

        var accounts = new[]
        {
            MakeAccount(grandChildId, "1110", "Cash", "النقدية", AccountType.Asset, NormalBalance.Debit, true, childId),
            MakeAccount(orphanId, "9999", "Orphan", "يتيم", AccountType.Expense, NormalBalance.Debit, true, Guid.NewGuid()),
            MakeAccount(rootId, "1000", "Assets", "الأصول", AccountType.Asset, NormalBalance.Debit, false, null),
            MakeAccount(childId, "1100", "Current Assets", "الأصول المتداولة", AccountType.Asset, NormalBalance.Debit, false, rootId)
        };

        var rows = AccountingController.BuildAccountHierarchyRows(accounts);
        Assert.Equal(["1000", "1100", "1110", "9999"], rows.Select(r => r.Account.Code).ToArray());
        Assert.Equal([0, 1, 2, 0], rows.Select(r => r.Depth).ToArray());
    }

    [Fact]
    public async Task CreateAccountRedirectsOnSuccessAndSurfacesConflictError()
    {
        var (controller, useCases) = CreateController();

        var ok = await controller.CreateAccount(new AccountFormViewModel
        {
            Code = "5400",
            NameEn = "Utilities",
            NameAr = "المرافق",
            AccountType = AccountType.Expense,
            NormalBalance = NormalBalance.Debit,
            IsPostable = true
        });
        var redirect = Assert.IsType<RedirectToActionResult>(ok);
        Assert.Equal(nameof(AccountingController.Accounts), redirect.ActionName);
        Assert.Equal(AdminId, useCases.LastUserId);

        useCases.NextCreateAccountResult = AccountingResult<Guid>.Conflict("DuplicateAccountCode", "Code");
        var conflict = await controller.CreateAccount(new AccountFormViewModel
        {
            Code = "5400",
            NameEn = "Utilities",
            NameAr = "المرافق",
            AccountType = AccountType.Expense,
            NormalBalance = NormalBalance.Debit,
            IsPostable = true
        });
        Assert.IsType<ViewResult>(conflict);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task ManualJournalDraftLifecycleEnforcesBalanceAndPostedImmutability()
    {
        var (controller, useCases) = CreateController();
        var cashId = Guid.NewGuid();
        var expId = Guid.NewGuid();

        // Create unbalanced draft -> returns View with ModelState error.
        useCases.NextCreateDraftResult = AccountingResult<Guid>.Validation(new AccountingError("UnbalancedJournalEntry"));
        var badCreate = await controller.CreateJournalEntry(new ManualJournalEntryFormViewModel
        {
            EntryDate = BaseDate,
            Description = "Unbalanced",
            Lines =
            [
                new() { AccountId = expId, Debit = 100m, Credit = 0m },
                new() { AccountId = cashId, Debit = 0m, Credit = 90m }
            ]
        });
        Assert.IsType<ViewResult>(badCreate);
        Assert.False(controller.ModelState.IsValid);

        // Posted entry cannot be opened in EditJournalEntry -> redirects to read-only details.
        var postedId = Guid.NewGuid();
        useCases.JournalById[postedId] = MakeJournalDetails(postedId, JournalEntryType.Manual, JournalEntryStatus.Posted);
        var editPosted = await controller.EditJournalEntry(postedId);
        var redirect = Assert.IsType<RedirectToActionResult>(editPosted);
        Assert.Equal(nameof(AccountingController.JournalEntryDetails), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);

        // Draft posting succeeds and redirects to details with success message.
        var draftId = Guid.NewGuid();
        useCases.NextPostDraftResult = AccountingResult<string>.Success("JE-2026-000001");
        var postResult = await controller.PostJournalEntry(draftId);
        var postRedirect = Assert.IsType<RedirectToActionResult>(postResult);
        Assert.Equal(nameof(AccountingController.JournalEntryDetails), postRedirect.ActionName);
        Assert.Contains("JE-2026-000001", controller.TempData["Success"]?.ToString());
    }

    [Fact]
    public async Task ReverseJournalEntryRequiresReasonAndRedirectsToNewReversalEntry()
    {
        var (controller, useCases) = CreateController();
        var originalId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();

        // Invalid ModelState (missing reason) redirects back with error.
        controller.ModelState.AddModelError("ReversalReason", "Required");
        var missingReason = await controller.ReverseJournalEntry(new ReverseJournalEntryViewModel
        {
            OriginalJournalEntryId = originalId,
            ReversalDate = BaseDate,
            ReversalReason = ""
        });
        var badRedirect = Assert.IsType<RedirectToActionResult>(missingReason);
        Assert.Equal(originalId, badRedirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Error"]);

        // Valid reversal redirects to the newly created reversal entry.
        controller.ModelState.Clear();
        useCases.NextReverseResult = AccountingResult<PostingResult>.Success(
            PostingResult.Success(reversalId, "JE-2026-000002"));
        var okReverse = await controller.ReverseJournalEntry(new ReverseJournalEntryViewModel
        {
            OriginalJournalEntryId = originalId,
            ReversalDate = BaseDate,
            ReversalReason = "Duplicate entry"
        });
        var okRedirect = Assert.IsType<RedirectToActionResult>(okReverse);
        Assert.Equal(nameof(AccountingController.JournalEntryDetails), okRedirect.ActionName);
        Assert.Equal(reversalId, okRedirect.RouteValues!["id"]);
        Assert.Equal("Duplicate entry", useCases.LastReverseInput!.ReversalReason);
    }

    [Fact]
    public void SourceDocumentLinkResolverHandlesPurchasingAndSalesDocuments()
    {
        var id = Guid.NewGuid();
        var purchaseInv = MakeJournalDetails(Guid.NewGuid(), JournalEntryType.Automatic, JournalEntryStatus.Posted,
            sourceModule: "Purchasing", sourceDocType: "PurchaseInvoice", sourceDocId: id, sourceDocNumber: "PINV-1");
        var link = AccountingController.ResolveSourceDocumentLink(purchaseInv);
        Assert.NotNull(link);
        Assert.Equal("Purchasing", link!.Controller);
        Assert.Equal("InvoiceDetails", link.Action);
        Assert.Equal(id, link.DocumentId);

        var salesRet = MakeJournalDetails(Guid.NewGuid(), JournalEntryType.Automatic, JournalEntryStatus.Posted,
            sourceModule: "Sales", sourceDocType: "SalesReturn", sourceDocId: id, sourceDocNumber: "SRET-1");
        var salesLink = AccountingController.ResolveSourceDocumentLink(salesRet);
        Assert.NotNull(salesLink);
        Assert.Equal("Sales", salesLink!.Controller);
        Assert.Equal("ReturnDetails", salesLink.Action);

        var manual = MakeJournalDetails(Guid.NewGuid(), JournalEntryType.Manual, JournalEntryStatus.Posted);
        Assert.Null(AccountingController.ResolveSourceDocumentLink(manual));
    }

    [Fact]
    public async Task AccountLedgerAndTrialBalanceApplyDateFiltersAndSurfaceInvalidRanges()
    {
        var (controller, useCases) = CreateController();
        var accountId = Guid.NewGuid();

        useCases.NextLedgerResult = AccountingResult<AccountLedgerResult>.Validation(new AccountingError("InvalidDateRange"));
        var ledgerView = await controller.AccountLedger(new AccountLedgerViewModel
        {
            AccountId = accountId,
            FromDate = new DateOnly(2026, 12, 31),
            ToDate = new DateOnly(2026, 1, 1)
        });
        Assert.IsType<ViewResult>(ledgerView);
        Assert.False(controller.ModelState.IsValid);

        controller.ModelState.Clear();
        useCases.NextTrialBalanceResult = AccountingResult<TrialBalanceResult>.Success(
            new TrialBalanceResult(new DateOnly(2026, 1, 1), BaseDate, 0m, 0m, 500m, 500m, 500m, 500m, true, []));
        var tbView = Assert.IsType<ViewResult>(await controller.TrialBalance(new TrialBalanceViewModel
        {
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = BaseDate,
            IncludeZeroBalances = true
        }));
        var tbModel = Assert.IsType<TrialBalanceViewModel>(tbView.Model);
        Assert.NotNull(tbModel.Result);
        Assert.True(tbModel.Result!.IsBalanced);
    }

    [Fact]
    public async Task PeriodCloseAndReopenRequireReasonAndPreserveFiscalYearRoute()
    {
        var (controller, useCases) = CreateController();
        var periodId = Guid.NewGuid();

        var closeResult = await controller.ClosePeriod(new ClosePeriodViewModel
        {
            PeriodId = periodId,
            FiscalYear = 2026
        });
        var closeRedirect = Assert.IsType<RedirectToActionResult>(closeResult);
        Assert.Equal(nameof(AccountingController.Periods), closeRedirect.ActionName);
        Assert.Equal(2026, closeRedirect.RouteValues!["fiscalYear"]);

        controller.ModelState.AddModelError("Reason", "Required");
        var badReopen = await controller.ReopenPeriod(new ReopenPeriodViewModel
        {
            PeriodId = periodId,
            FiscalYear = 2026,
            Reason = ""
        });
        Assert.IsType<RedirectToActionResult>(badReopen);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(useCases.LastReopenInput);

        controller.ModelState.Clear();
        var okReopen = await controller.ReopenPeriod(new ReopenPeriodViewModel
        {
            PeriodId = periodId,
            FiscalYear = 2026,
            Reason = "Late adjustment approved"
        });
        Assert.IsType<RedirectToActionResult>(okReopen);
        Assert.Equal("Late adjustment approved", useCases.LastReopenInput!.Reason);
    }

    [Fact]
    public async Task OpeningBalancesForwardsSubledgerReferencesAndValidationErrors()
    {
        var (controller, useCases) = CreateController();
        var supplierId = Guid.NewGuid();

        useCases.NextPostOpeningResult = AccountingResult<Guid>.Success(Guid.NewGuid());
        var result = await controller.PostOpeningBalances(new OpeningBalancesViewModel
        {
            PostCutoverDate = BaseDate,
            Description = "Cutover Opening Balances",
            Lines =
            [
                new()
                {
                    MappingKey = AccountingMappingKeys.AccountsPayable,
                    SubledgerType = OpeningBalanceSubledgerType.Supplier,
                    ReferenceEntityId = supplierId,
                    Debit = 0m,
                    Credit = 1000m
                },
                new()
                {
                    MappingKey = AccountingMappingKeys.OpeningBalanceEquity,
                    SubledgerType = OpeningBalanceSubledgerType.GeneralLedger,
                    Debit = 1000m,
                    Credit = 0m
                }
            ]
        });

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(useCases.LastOpeningInput);
        Assert.Equal(2, useCases.LastOpeningInput!.Lines.Count);
        Assert.Equal(supplierId, useCases.LastOpeningInput.Lines[0].ReferenceEntityId);
        Assert.Null(useCases.LastOpeningInput.Lines[0].AccountId);
    }

    [Fact]
    public void EveryAccountingEnumValueResolvesInArabicAndEnglish()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        using var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();

        foreach (var cultureName in new[] { "en-US", "ar-EG" })
        {
            var prev = CultureInfo.CurrentCulture;
            var prevUi = CultureInfo.CurrentUICulture;
            try
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                void Check<TEnum>(string prefix) where TEnum : struct, Enum
                {
                    foreach (var value in Enum.GetValues<TEnum>())
                    {
                        var key = $"{prefix}{value}";
                        var localized = localizer[key];
                        Assert.False(localized.ResourceNotFound, $"Missing {cultureName} resource key '{key}'");
                        Assert.False(string.IsNullOrWhiteSpace(localized.Value));
                    }
                }

                Check<AccountType>("Accounting_AccountType_");
                Check<NormalBalance>("Accounting_NormalBalance_");
                Check<AccountingPeriodStatus>("Accounting_PeriodStatus_");
                Check<PeriodAuditAction>("Accounting_PeriodAuditAction_");
                Check<JournalEntryType>("Accounting_EntryType_");
                Check<JournalEntryStatus>("Accounting_JournalStatus_");
                Check<DiscountPostingRole>("Accounting_DiscountRole_");
                Check<OpeningBalanceSubledgerType>("Accounting_Subledger_");
            }
            finally
            {
                CultureInfo.CurrentCulture = prev;
                CultureInfo.CurrentUICulture = prevUi;
            }
        }
    }

    [Fact]
    public async Task FinancialReportActionsReturnViewModelsWithDefaultsAndPeriodWarnings()
    {
        var (controller, fake) = CreateController();
        fake.NextPeriodsResult = AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Success(
        [
            new AccountingPeriodDto(
                Guid.NewGuid(),
                2026,
                12,
                Guid.NewGuid(),
                new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 31),
                AccountingPeriodStatus.Open,
                null,
                null,
                BaseUtc,
                AdminId,
                "Recheck")
        ]);

        var isResult = Assert.IsType<ViewResult>(await controller.IncomeStatement(new IncomeStatementViewModel()));
        var isModel = Assert.IsType<IncomeStatementViewModel>(isResult.Model);
        Assert.NotNull(isModel.Result);
        Assert.Equal(new DateOnly(isModel.ToDate.Year, 1, 1), isModel.FromDate);

        var bsResult = Assert.IsType<ViewResult>(await controller.BalanceSheet(new BalanceSheetViewModel()));
        var bsModel = Assert.IsType<BalanceSheetViewModel>(bsResult.Model);
        Assert.NotNull(bsModel.Result);

        var cfResult = Assert.IsType<ViewResult>(await controller.CashFlowStatement(new CashFlowStatementViewModel()));
        var cfModel = Assert.IsType<CashFlowStatementViewModel>(cfResult.Model);
        Assert.NotNull(cfModel.Result);

        var pdResult = Assert.IsType<ViewResult>(await controller.PurchaseDiscountReport(new PurchaseDiscountReportViewModel
        {
            FromDate = new DateOnly(2026, 12, 1),
            ToDate = new DateOnly(2026, 12, 31)
        }));
        var pdModel = Assert.IsType<PurchaseDiscountReportViewModel>(pdResult.Model);
        Assert.NotNull(pdModel.Result);
        Assert.True(pdModel.PeriodWarning.HasOpenPeriods);
        Assert.True(pdModel.PeriodWarning.HasReopenedPeriods);
        Assert.Contains("2026-12", pdModel.PeriodWarning.AffectedPeriodLabels);
    }

    [Fact]
    public void AccountingControllerRequiresAdminOnlyPolicyForFinancialReports()
    {
        var authorize = typeof(AccountingController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorize);
        Assert.Equal("AdminOnly", authorize.Policy);

        foreach (var actionName in new[] { "IncomeStatement", "BalanceSheet", "CashFlowStatement", "PurchaseDiscountReport" })
        {
            var method = typeof(AccountingController).GetMethod(actionName);
            Assert.NotNull(method);
            Assert.NotNull(method.GetCustomAttributes(typeof(HttpGetAttribute), inherit: false).FirstOrDefault());
        }
    }

    private static AccountDto MakeAccount(
        Guid id, string code, string nameEn, string nameAr,
        AccountType type, NormalBalance normalBalance, bool isPostable, Guid? parentId) =>
        new(id, code, nameEn, nameAr, parentId, type, normalBalance, isPostable,
            IsSystemAccount: false, IsActive: true, Description: null, HasPostedLines: false,
            BaseUtc, AdminId, null, null);

    private static JournalEntryDetailsDto MakeJournalDetails(
        Guid id, JournalEntryType entryType, JournalEntryStatus status,
        string? sourceModule = null, string? sourceDocType = null,
        Guid? sourceDocId = null, string? sourceDocNumber = null) =>
        new(id, status == JournalEntryStatus.Posted ? "JE-2026-000001" : null,
            BaseDate, 2026, Guid.NewGuid(), "EGP", entryType, status,
            "Sample Entry", null, 100m, 100m,
            sourceModule, sourceDocType, sourceDocId, sourceDocNumber,
            null, null, DiscountPostingRole.None, false, null, null, null,
            BaseUtc, AdminId, status == JournalEntryStatus.Posted ? BaseUtc : null,
            status == JournalEntryStatus.Posted ? AdminId : null, null, null, []);

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private readonly Dictionary<string, object?> _data = new();
        public IDictionary<string, object?> LoadTempData(HttpContext context) => new Dictionary<string, object?>(_data);
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values)
        {
            _data.Clear();
            foreach (var kv in values) _data[kv.Key] = kv.Value;
        }
    }

    private sealed class FakeAccountingUseCases : IAccountingUseCases
    {
        public string? LastUserId { get; private set; }
        public ReverseJournalEntryInput? LastReverseInput { get; private set; }
        public ReopenPeriodInput? LastReopenInput { get; private set; }
        public PostOpeningBalancesInput? LastOpeningInput { get; private set; }
        public Dictionary<Guid, JournalEntryDetailsDto> JournalById { get; } = new();

        public AccountingResult<Guid> NextCreateAccountResult { get; set; } = AccountingResult<Guid>.Success(Guid.NewGuid());
        public AccountingResult<Guid> NextCreateDraftResult { get; set; } = AccountingResult<Guid>.Success(Guid.NewGuid());
        public AccountingResult<string> NextPostDraftResult { get; set; } = AccountingResult<string>.Success("JE-2026-000001");
        public AccountingResult<PostingResult> NextReverseResult { get; set; } = AccountingResult<PostingResult>.Success(PostingResult.Success(Guid.NewGuid(), "JE-2026-000002"));
        public AccountingResult<AccountLedgerResult> NextLedgerResult { get; set; } = AccountingResult<AccountLedgerResult>.NotFound("AccountNotFound");
        public AccountingResult<TrialBalanceResult> NextTrialBalanceResult { get; set; } = AccountingResult<TrialBalanceResult>.Success(new TrialBalanceResult(BaseDate, BaseDate, 0m, 0m, 0m, 0m, 0m, 0m, true, []));
        public AccountingResult<Guid> NextPostOpeningResult { get; set; } = AccountingResult<Guid>.Success(Guid.NewGuid());
        public AccountingResult<IReadOnlyList<AccountingPeriodDto>> NextPeriodsResult { get; set; } =
            AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Success([]);

        public Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountDto>>.Success([]));

        public Task<AccountingResult<AccountDto>> GetAccountAsync(Guid accountId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<AccountDto>.NotFound("AccountNotFound"));

        public Task<AccountingResult<Guid>> CreateAccountAsync(CreateAccountInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastUserId = performedByUserId;
            return Task.FromResult(NextCreateAccountResult);
        }

        public Task<AccountingResult> UpdateAccountDetailsAsync(UpdateAccountDetailsInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult> ChangeAccountCodeAsync(ChangeAccountCodeInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult> ReclassifyAccountAsync(ReclassifyAccountInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult> DeactivateAccountAsync(Guid accountId, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult> ActivateAccountAsync(Guid accountId, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(int? fiscalYear = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextPeriodsResult);

        public Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(Guid periodId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Success([]));

        public Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(CreateFiscalYearPeriodsInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IReadOnlyList<Guid>>.Success([]));

        public Task<AccountingResult> ClosePeriodAsync(ClosePeriodInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult> ReopenPeriodAsync(ReopenPeriodInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastReopenInput = input;
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(JournalEntrySearchCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<PagedResult<JournalEntrySummaryDto>>.Success(new PagedResult<JournalEntrySummaryDto>([], 1, 25, 0)));

        public Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(Guid journalEntryId, CancellationToken cancellationToken = default) =>
            Task.FromResult(JournalById.TryGetValue(journalEntryId, out var entry)
                ? AccountingResult<JournalEntryDetailsDto>.Success(entry)
                : AccountingResult<JournalEntryDetailsDto>.NotFound("JournalEntryNotFound"));

        public Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(CreateManualJournalEntryInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextCreateDraftResult);

        public Task<AccountingResult> UpdateManualJournalEntryDraftAsync(UpdateManualJournalEntryInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(Guid journalEntryId, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextPostDraftResult);

        public Task<AccountingResult> CancelManualJournalEntryDraftAsync(Guid journalEntryId, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult<PostingResult>> ReverseJournalEntryAsync(ReverseJournalEntryInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastReverseInput = input;
            return Task.FromResult(NextReverseResult);
        }

        public Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<AccountingSettingsDto>.Success(
                new AccountingSettingsDto(BaseDate, 1, "EGP", false, false, false, BaseUtc, AdminId)));

        public Task<AccountingResult> SetCutoverDateAsync(SetCutoverDateInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Success([]));

        public Task<AccountingResult<Guid>> PostOpeningBalancesAsync(PostOpeningBalancesInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastOpeningInput = input;
            return Task.FromResult(NextPostOpeningResult);
        }

        public Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountMappingDto>>.Success([]));

        public Task<AccountingResult> RemapAccountAsync(RemapAccountInput input, string performedByUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult.Success());

        public Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(AccountLedgerCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextLedgerResult);

        public Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(TrialBalanceCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextTrialBalanceResult);

        public Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(PurchaseDiscountReportCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<PurchaseDiscountReportResult>.Success(new PurchaseDiscountReportResult(criteria.FromDate, criteria.ToDate, 0m, 0m, 0m)));

        public Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(IncomeStatementCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<IncomeStatementResult>.Success(new IncomeStatementResult(
                criteria.FromDate, criteria.ToDate, criteria.IncludeZeroBalances,
                [], 0m, 0m, 0m, 0m, 0m, [], 0m, 0m, 0m, 0m, [], 0m, 0m, 0m, 0m, 0m, [], 0m, 0m,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(BalanceSheetCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<BalanceSheetResult>.Success(new BalanceSheetResult(
                criteria.AsOfDate, criteria.AsOfDate, criteria.IncludeZeroBalances,
                [], 0m, [], 0m, 0m, [], 0m, [], 0m, 0m, [], 0m, 0m, false, 0m, 0m, 0m, 0m, 0m, true,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(CashFlowStatementCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<CashFlowStatementResult>.Success(new CashFlowStatementResult(
                criteria.FromDate, criteria.ToDate, 0m, 0m, 0m, [], 0m, [], 0m, [], 0m, [], 0m, false, [], 0m, 0m, 0m, 0m, 0m, true,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(DateOnly asOfDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<SubledgerReconciliationResult>.Success(new SubledgerReconciliationResult(asOfDate, [])));
    }

    private class NoOpProxy : DispatchProxy
    {
        public static T Create<T>() where T : class => DispatchProxy.Create<T, NoOpProxy>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(ISalesUseCases.SearchCustomersAsync))
            {
                return Task.FromResult(SalesResult<PagedResult<CustomerResult>>.Success(
                    new PagedResult<CustomerResult>([], 1, SalesDefaults.MaxPageSize, 0)));
            }

            if (targetMethod?.Name == nameof(IPurchasingUseCases.SearchSuppliersAsync))
            {
                return Task.FromResult(PurchasingResult<PagedResult<SupplierResult>>.Success(
                    new PagedResult<SupplierResult>([], 1, PurchasingDefaults.MaxPageSize, 0)));
            }

            if (targetMethod?.Name == nameof(IInventoryUseCases.GetDefaultWarehouseAsync))
            {
                return Task.FromResult(InventoryResult<WarehouseOptionResult?>.Success(null));
            }

            throw new NotSupportedException($"Unexpected call: {targetMethod?.Name}");
        }
    }
}
