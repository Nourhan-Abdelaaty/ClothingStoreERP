using System.Globalization;
using System.Security.Claims;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryAccountingIntegrationTests
{
    private static readonly Guid WarehouseId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProductId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid VariantA = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid VariantB = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid VariantC = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly DateTimeOffset Timestamp = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
    private const string ActorUserId = "admin-test-user";

    // --- Task 9.1c: Stocktake Session Lock & Concurrency Helpers ---

    [Fact]
    public void LockResourceNames_FollowApprovedFormat()
    {
        var sessionId = Guid.Parse("12345678-9abc-def0-1234-56789abcdef0");
        var warehouseId = Guid.Parse("fedcba98-7654-3210-fedc-ba9876543210");
        var variantId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

        Assert.Equal(
            "ClothingStoreERP:Inventory:Stocktake:123456789abcdef0123456789abcdef0",
            InventoryStore.BuildStocktakeSessionLockResource(sessionId));
        Assert.Equal(
            "ClothingStoreERP:Inventory:Balance:fedcba9876543210fedcba9876543210:00112233445566778899aabbccddeeff",
            InventoryStore.BuildVariantBalanceLockResource(warehouseId, variantId));
    }

    [Fact]
    public void OrderVariantLockIds_DeduplicatesAndSortsAscending()
    {
        var ordered = InventoryStore.OrderVariantLockIds([VariantC, VariantA, VariantB, VariantA, VariantC]);

        Assert.Equal([VariantB, VariantC, VariantA], ordered);
    }

    [Theory]
    [InlineData(0, InventoryOutcome.Succeeded, null)]
    [InlineData(1, InventoryOutcome.Succeeded, null)]
    [InlineData(-1, InventoryOutcome.Conflict, "LockTimeout")]
    [InlineData(-2, InventoryOutcome.Cancelled, null)]
    [InlineData(-3, InventoryOutcome.Conflict, "ConcurrencyConflict")]
    [InlineData(-999, InventoryOutcome.Failure, "LockFailed")]
    [InlineData(null, InventoryOutcome.Failure, "LockFailed")]
    public void MapAppLockResult_MapsAllSqlReturnCodes(
        object? rawResult,
        InventoryOutcome expectedOutcome,
        string? expectedCode)
    {
        var result = InventoryStore.MapAppLockResult(rawResult);

        Assert.Equal(expectedOutcome, result.Outcome);
        if (expectedCode is not null)
        {
            Assert.Contains(result.Errors!, e => e.Code == expectedCode);
        }
    }

    [Fact]
    public void StocktakeSession_HasNoRowVersion_ConfirmingSessionLockIsRequired()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=NoDb_MetadataOnly;Integrated Security=True;TrustServerCertificate=True;")
            .Options;

        using var db = new ApplicationDbContext(options);
        var entityType = db.Model.FindEntityType(typeof(StocktakeSession));
        Assert.NotNull(entityType);
        Assert.Null(entityType.FindProperty("RowVersion"));

        var balanceType = db.Model.FindEntityType(typeof(StockBalance));
        Assert.NotNull(balanceType);
        var rowVersion = balanceType.FindProperty("RowVersion");
        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
    }

    [Fact]
    public void InventoryStore_RequiresPostingEngine()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=NoDb_MetadataOnly;Integrated Security=True;TrustServerCertificate=True;")
            .Options;

        using var db = new ApplicationDbContext(options);
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryStore(db, null!, NullLogger<InventoryStore>.Instance));
    }

    [Fact]
    public void StocktakeSession_LockMethods_AcquireSessionLockBeforeStatusValidationInSourceOrder()
    {
        var path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "src", "ClothingStoreERP.Infrastructure", "Inventory", "InventoryStore.cs"));
        var source = File.ReadAllText(path);

        foreach (var methodSignature in new[]
        {
            "public async Task<InventoryResult> SaveStocktakeCountsAsync(",
            "public async Task<InventoryResult> RefreshStocktakeSnapshotsAsync(",
            "public async Task<InventoryResult> ExecuteStocktakePostingAsync(",
            "public async Task<InventoryResult> CancelStocktakeAsync("
        })
        {
            var start = source.IndexOf(methodSignature, StringComparison.Ordinal);
            Assert.True(start >= 0, $"Method not found: {methodSignature}");

            var bodySlice = source.Substring(start, Math.Min(2600, source.Length - start));
            var txIndex = bodySlice.IndexOf("TryBeginTransactionAsync(", StringComparison.Ordinal);
            var sessionLockIndex = bodySlice.IndexOf("AcquireStocktakeSessionLockAsync(", StringComparison.Ordinal);
            var statusCheckIndex = bodySlice.IndexOf("session.Status != StocktakeStatus.Draft", StringComparison.Ordinal);

            Assert.True(txIndex > 0, $"{methodSignature} must open an explicit transaction.");
            Assert.True(sessionLockIndex > txIndex, $"{methodSignature} must acquire session lock inside the transaction.");
            Assert.True(statusCheckIndex > sessionLockIndex, $"{methodSignature} must recheck session status AFTER acquiring session lock.");

            var variantLockIndex = bodySlice.IndexOf("AcquireVariantLocksAsync(", StringComparison.Ordinal);
            if (variantLockIndex >= 0)
            {
                Assert.True(variantLockIndex > sessionLockIndex, $"{methodSignature} must acquire variant locks AFTER session lock.");
            }
        }
    }

    // --- Approved V1 Zero-Cost Inventory Policy (superseding DEC-09-02 Option B) ---

    [Theory]
    [InlineData(true, 0.00, null, null)]
    [InlineData(true, -0.01, InventoryOutcome.ValidationFailed, "InvalidTotalValue")]
    [InlineData(true, 0.01, null, null)]
    [InlineData(true, 250.00, null, null)]
    [InlineData(false, 0.00, null, null)]
    [InlineData(false, -1.00, InventoryOutcome.ValidationFailed, "InvalidTotalValue")]
    [InlineData(false, 10.00, null, null)]
    public void ValidatePositiveTotalValueWhenActive_AllowsZeroAndRejectsNegative(
        bool isActive,
        double totalValueDouble,
        InventoryOutcome? expectedOutcome,
        string? expectedCode)
    {
        var totalValue = (decimal)totalValueDouble;
        var result = InventoryStore.ValidatePositiveTotalValueWhenActive(isActive, totalValue, "TotalValue", "SKU-TEST");

        if (expectedOutcome is null)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Equal(expectedOutcome, result.Outcome);
            var error = Assert.Single(result.Errors!);
            Assert.Equal(expectedCode, error.Code);
            Assert.Equal("TotalValue", error.Field);
            Assert.Equal("SKU-TEST", error.Sku);
        }
    }

    [Fact]
    public void Domain_BaseNonNegativeInvariants_RemainUnchangedForFlagOffCompatibility()
    {
        var balance = StockBalance.Create(WarehouseId, ProductId, VariantA, Timestamp);
        var zeroCostIncrease = balance.ApplyIncreaseWithValue(5m, 0m, Timestamp);
        Assert.Equal(5m, zeroCostIncrease.BalanceAfter);
        Assert.Equal(0m, zeroCostIncrease.TotalCost);
        Assert.Throws<ArgumentOutOfRangeException>(() => balance.ApplyIncreaseWithValue(1m, -1m, Timestamp));

        var sessionId = Guid.NewGuid();
        var session = StocktakeSession.CreateDraft(
            sessionId, WarehouseId, "ST-ZERO-001", Timestamp, ActorUserId,
            [StocktakeLine.Create(sessionId, ProductId, VariantA, 0m)]);
        // Zero-variance line with zero stock and zero/null value remains valid.
        session.RecordLineCount(VariantA, 0m, 0m, notes: "Still zero", totalValue: null);
        Assert.Equal(0m, session.Lines.Single().VarianceQuantity);
        session.RecordLineCount(VariantA, 0m, 3m, notes: "Flag-off zero cost surplus", totalValue: 0m);
        Assert.Equal(0m, session.Lines.Single().TotalValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => session.RecordLineCount(VariantA, 0m, 3m, totalValue: -0.01m));
    }

    [Fact]
    public async Task InventoryUseCases_ValidatesRequiredNonNegativeScaleAndMaxValueWithoutReadingFlag()
    {
        var store = new RecordingInventoryStore();
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(Timestamp));

        // Zero TotalValue passes Application validation (authoritative active-flag check runs in Infrastructure).
        var obZero = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(VariantA, 5m, TotalValue: 0m)]),
            ActorUserId);
        Assert.Equal(InventoryOutcome.Succeeded, obZero.Outcome);

        var obNegative = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(VariantA, 5m, TotalValue: -5m)]),
            ActorUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, obNegative.Outcome);
        Assert.Contains(obNegative.Errors!, e => e.Code == "InvalidTotalValue");

        var adjMissing = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(VariantA, StockMovementDirection.Increase, 2m, "Found", TotalValue: null),
            ActorUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, adjMissing.Outcome);
        Assert.Contains(adjMissing.Errors!, e => e.Code == "CostBasisRequired");

        var adjOverMax = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(VariantA, StockMovementDirection.Increase, 2m, "Found", TotalValue: MoneyValidation.MaxValue + 0.01m),
            ActorUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, adjOverMax.Outcome);
        Assert.Contains(adjOverMax.Errors!, e => e.Code == "InvalidTotalValue");

        var adjBadScale = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(VariantA, StockMovementDirection.Increase, 2m, "Found", TotalValue: 10.123m),
            ActorUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, adjBadScale.Outcome);
        Assert.Contains(adjBadScale.Errors!, e => e.Code == "InvalidTotalValue");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-EG")]
    public async Task InventoryController_LocalizesTotalValueMustBePositive_WithAndWithoutSku(string cultureName)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            var localizer = new SharedResourceLocalizer();

            var store = new RecordingInventoryStore
            {
                ManualAdjustmentResult = InventoryResult<Guid>.Validation(
                    new InventoryError("TotalValueMustBePositive", "TotalValue", "fallback", Sku: "SKU-42"))
            };
            var controller = CreateController(store, localizer);
            var result = await controller.Adjust(new ManualAdjustmentViewModel
            {
                ProductVariantId = VariantA,
                Direction = StockMovementDirection.Increase,
                Quantity = 1m,
                TotalValue = 0m,
                Reason = "Test"
            }, CancellationToken.None);

            Assert.IsType<ViewResult>(result);
            var skuMessage = controller.ModelState["TotalValue"]!.Errors.Single().ErrorMessage;
            Assert.Contains("SKU-42", skuMessage);
            Assert.NotEqual("fallback", skuMessage);

            var expectedNoSku = SharedResource.Inventory_Error_TotalValueMustBePositive;
            Assert.False(string.IsNullOrWhiteSpace(expectedNoSku));

            var noSkuStore = new RecordingInventoryStore
            {
                ManualAdjustmentResult = InventoryResult<Guid>.Validation(
                    new InventoryError("TotalValueMustBePositive", "TotalValue", "fallback", Sku: null))
            };
            var noSkuController = CreateController(noSkuStore, localizer);
            var noSkuResult = await noSkuController.Adjust(new ManualAdjustmentViewModel
            {
                ProductVariantId = VariantA,
                Direction = StockMovementDirection.Increase,
                Quantity = 1m,
                TotalValue = 0m,
                Reason = "Test"
            }, CancellationToken.None);

            Assert.IsType<ViewResult>(noSkuResult);
            Assert.Equal(expectedNoSku, noSkuController.ModelState["TotalValue"]!.Errors.Single().ErrorMessage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    // --- Task 9.1b: Opening Balance Date Scenarios (DEC-09-01 Option A + Option 1) ---

    [Fact]
    public void ValidateInventoryOpeningBalanceOwnership_AllowsOpeningBalanceWithDefaultOrConfiguredCutover()
    {
        var defaultSettings = AccountingSettings.CreateDefault(Timestamp, ActorUserId);
        Assert.Equal(new DateOnly(Timestamp.Year, 1, 1), defaultSettings.CutoverDate);
        Assert.Null(InventoryStore.ValidateInventoryOpeningBalanceOwnership(new DateOnly(2026, 6, 15), defaultSettings));

        var settings = AccountingSettings.CreateDefault(Timestamp, ActorUserId);
        settings.SetCutoverDate(new DateOnly(2026, 6, 15), Timestamp, ActorUserId);

        // Always-on unified integration: allowed on any date once CutoverDate is configured
        // (Inventory Opening Balance owns both Inventory Ledger and GL Dr INVENTORY / Cr OPENING_BALANCE_EQUITY).
        Assert.Null(InventoryStore.ValidateInventoryOpeningBalanceOwnership(new DateOnly(2026, 6, 14), settings));
        Assert.Null(InventoryStore.ValidateInventoryOpeningBalanceOwnership(new DateOnly(2026, 6, 15), settings));
        Assert.Null(InventoryStore.ValidateInventoryOpeningBalanceOwnership(new DateOnly(2026, 6, 16), settings));
    }

    // --- Posting Engine Validation & Failure Mapping ---

    [Fact]
    public void InventoryPostingBuilder_PayloadsPassAccountingPostingEngineValidation()
    {
        var manualInc = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 2m, 12m, "Gain", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(12m, 50m, 100.00m, 600.00m));
        var manualShortage = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Decrease, 1m, 11m, "Short", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(11m, 50m, 50.00m, 550.00m),
            adjustmentCategory: AdjustmentCategory.Shortage);
        var manualWriteOff = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Decrease, 1m, 10m, "Damaged", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(10m, 50m, 50.00m, 500.00m),
            adjustmentCategory: AdjustmentCategory.WriteOff);

        var sessionId = Guid.NewGuid();
        var session = StocktakeSession.CreateDraft(
            sessionId, WarehouseId, "ST-VAL-001", Timestamp, ActorUserId,
            [StocktakeLine.Create(sessionId, ProductId, VariantA, 10m)]);
        var surplus = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 2m, 12m, sessionId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(12m, 50m, 100.00m, 600.00m));
        var shortage = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantB, "SKU-B",
            StockMovementDirection.Decrease, 1m, 9m, sessionId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(9m, 40m, 40.00m, 360.00m));

        var allRequests = new List<JournalPostingRequest>
        {
            InventoryPostingBuilder.BuildManualAdjustmentRequest(manualInc, Timestamp, ActorUserId)!,
            InventoryPostingBuilder.BuildManualAdjustmentRequest(manualShortage, Timestamp, ActorUserId)!,
            InventoryPostingBuilder.BuildManualAdjustmentRequest(manualWriteOff, Timestamp, ActorUserId)!
        };
        allRequests.AddRange(InventoryPostingBuilder.BuildStocktakeRequests(session, [surplus, shortage], Timestamp, ActorUserId));

        Assert.Equal(5, allRequests.Count);
        foreach (var request in allRequests)
        {
            Assert.Null(AccountingPostingEngine.ValidatePostingRequest(request));
        }
    }

    [Theory]
    [InlineData(PostingOutcome.Cancelled, InventoryOutcome.Cancelled)]
    [InlineData(PostingOutcome.ValidationFailed, InventoryOutcome.ValidationFailed)]
    [InlineData(PostingOutcome.NotFound, InventoryOutcome.NotFound)]
    [InlineData(PostingOutcome.PeriodClosed, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.BeforeCutoverDate, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.DuplicatePosting, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.AccountMappingMissing, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.AccountInactiveOrNonPostable, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.AlreadyReversed, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.Conflict, InventoryOutcome.Conflict)]
    [InlineData(PostingOutcome.Failure, InventoryOutcome.Failure)]
    public void MapPostingFailure_PreservesOutcomeAndErrorCodes(
        PostingOutcome postingOutcome,
        InventoryOutcome expectedInventoryOutcome)
    {
        var postingResult = postingOutcome == PostingOutcome.Cancelled
            ? PostingResult.Cancelled()
            : PostingResult.Failure(postingOutcome, "TestCode", "TestField", "Test message");

        var mapped = InventoryStore.MapPostingFailure(postingResult);

        Assert.Equal(expectedInventoryOutcome, mapped.Outcome);
        if (postingOutcome != PostingOutcome.Cancelled)
        {
            var error = Assert.Single(mapped.Errors!);
            Assert.Equal("TestCode", error.Code);
            Assert.Equal("TestField", error.Field);
        }
    }

    private static InventoryController CreateController(IInventoryStore store, IStringLocalizer<SharedResource> localizer)
    {
        var controller = new InventoryController(
            new InventoryUseCases(store, new FixedTimeProvider(Timestamp)),
            new StubCatalogUseCases(),
            localizer);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, ActorUserId), new Claim(ClaimTypes.Role, "Admin")],
                "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return controller;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SharedResourceLocalizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name]
        {
            get
            {
                var prop = typeof(SharedResource).GetProperty(name);
                var value = prop?.GetValue(null) as string;
                return new LocalizedString(name, value ?? name, resourceNotFound: value is null);
            }
        }

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Format(this[name].Value, arguments), this[name].ResourceNotFound);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private Dictionary<string, object?> _data = [];
        public IDictionary<string, object?> LoadTempData(HttpContext context) => _data;
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values) => _data = new(values);
    }

    private sealed class RecordingInventoryStore : IInventoryStore
    {
        public InventoryResult<Guid>? ManualAdjustmentResult { get; set; }

        public Task<InventoryResult<Guid>> ExecuteManualAdjustmentAsync(ManualAdjustmentInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) =>
            Task.FromResult(ManualAdjustmentResult ?? InventoryResult<Guid>.Success(Guid.NewGuid()));

        public Task<InventoryResult<Guid>> ExecuteOpeningBalanceBatchAsync(CreateOpeningBalanceBatchInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<Guid>.Success(Guid.NewGuid()));

        public Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<WarehouseOptionResult?>.Success(null));

        public Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(StockBalanceSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<PagedResult<VariantStockResult>>.Success(new PagedResult<VariantStockResult>([], 1, 25, 0)));
        public Task<InventoryResult<ProductStockResult>> GetProductStockAsync(Guid productId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(Guid variantId, CancellationToken cancellationToken, Guid? warehouseId = null) =>
            Task.FromResult(InventoryResult<VariantStockResult>.Success(new VariantStockResult(VariantA, ProductId, "Prod", "Cat", null, "SKU-42", null, null, null, true, true, 0m, Timestamp)));
        public Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(int pageNumber, int pageSize, CancellationToken cancellationToken, Guid? warehouseId = null) => throw new NotImplementedException();
        public Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(Guid batchId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(StocktakeStatus? status, int pageNumber, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(CreateStocktakeInput input, string startedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SaveStocktakeCountsAsync(SaveStocktakeCountsInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> RefreshStocktakeSnapshotsAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> ExecuteStocktakePostingAsync(Guid sessionId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> CancelStocktakeAsync(Guid sessionId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(CancellationToken cancellationToken) => Task.FromResult(InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Success([]));
        public Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(string? includeUserId, CancellationToken cancellationToken) => Task.FromResult(InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Success([]));
        public Task<InventoryResult<Guid>> CreateWarehouseAsync(CreateWarehouseInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> UpdateWarehouseAsync(UpdateWarehouseInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SetWarehouseActiveAsync(Guid warehouseId, bool isActive, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SetDefaultWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(StockTransferStatus? status, Guid? warehouseId, int pageNumber, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(Guid transferId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> CreateStockTransferDraftAsync(CreateStockTransferInput input, string createdByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> ExecuteStockTransferPostingAsync(Guid transferId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> CancelStockTransferAsync(Guid transferId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
    }

    private sealed class StubCatalogUseCases : ICatalogUseCases
    {
        public Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success([]));
        public Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success([]));
        public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Success([]));
        public Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success([]));
        public Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));
    }
}
