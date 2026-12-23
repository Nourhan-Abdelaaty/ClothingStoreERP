using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.UnitTests.Dashboard;

public sealed class DashboardCalculationsTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    [Theory]
    [InlineData(DashboardPeriodPreset.Today, "2026-12-22", "2026-12-22")]
    [InlineData(DashboardPeriodPreset.Last7Days, "2026-12-16", "2026-12-22")]
    [InlineData(DashboardPeriodPreset.Last30Days, "2026-11-23", "2026-12-22")]
    [InlineData(DashboardPeriodPreset.ThisMonth, "2026-12-01", "2026-12-22")]
    [InlineData(DashboardPeriodPreset.ThisYear, "2026-01-01", "2026-12-22")]
    public void ResolveDateRange_PresetResolvesExpectedBounds(
        DashboardPeriodPreset preset,
        string expectedFrom,
        string expectedTo)
    {
        var range = DashboardCalculations.ResolveDateRange(preset, Today, null, null);

        Assert.Equal(DateOnly.Parse(expectedFrom), range.FromDate);
        Assert.Equal(DateOnly.Parse(expectedTo), range.ToDate);
        Assert.Equal(preset, range.EffectivePreset);
    }

    [Fact]
    public void ResolveDateRange_NullPresetDefaultsToThisMonth()
    {
        var range = DashboardCalculations.ResolveDateRange(null, Today, null, null);

        Assert.Equal(new DateOnly(2026, 12, 1), range.FromDate);
        Assert.Equal(Today, range.ToDate);
        Assert.Equal(DashboardPeriodPreset.ThisMonth, range.EffectivePreset);
    }

    [Fact]
    public void ResolveDateRange_ReversedCustomDatesAreSwapped()
    {
        var range = DashboardCalculations.ResolveDateRange(
            DashboardPeriodPreset.Custom,
            Today,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 5));

        Assert.Equal(new DateOnly(2026, 12, 5), range.FromDate);
        Assert.Equal(new DateOnly(2026, 12, 20), range.ToDate);
        Assert.Equal(DashboardPeriodPreset.Custom, range.EffectivePreset);
    }

    [Fact]
    public void ResolveDateRange_ExcessiveCustomRangeIsClampedToMaxDays()
    {
        var range = DashboardCalculations.ResolveDateRange(
            DashboardPeriodPreset.Custom,
            Today,
            new DateOnly(2020, 1, 1),
            Today);

        Assert.Equal(Today.AddDays(-DashboardDefaults.MaxCustomRangeDays), range.FromDate);
        Assert.Equal(Today, range.ToDate);
    }

    [Fact]
    public void CalculateAverageOrderValue_HandlesZeroAndRounding()
    {
        Assert.Equal(0m, DashboardCalculations.CalculateAverageOrderValue(1000m, 0));
        Assert.Equal(0m, DashboardCalculations.CalculateAverageOrderValue(0m, 0));
        Assert.Equal(333.33m, DashboardCalculations.CalculateAverageOrderValue(1000m, 3));
        Assert.Equal(250.50m, DashboardCalculations.CalculateAverageOrderValue(501m, 2));
    }

    [Fact]
    public void CalculatePaymentMethodBreakdown_OrdersDescendingAndSumsToHundredPercent()
    {
        var result = DashboardCalculations.CalculatePaymentMethodBreakdown([
            (SalesPaymentMethod.VodafoneCash, 100m),
            (SalesPaymentMethod.Cash, 200m),
            (SalesPaymentMethod.BankTransfer, 100m),
            (SalesPaymentMethod.CustomerCredit, 0m)
        ]);

        Assert.Equal(3, result.Count);
        Assert.Equal(SalesPaymentMethod.Cash, result[0].Method);
        Assert.Equal(50.0m, result[0].Percentage);
        Assert.Equal(100.0m, result.Sum(x => x.Percentage));
    }

    [Fact]
    public void CalculatePaymentMethodBreakdown_EmptyOrZeroReturnsEmpty()
    {
        Assert.Empty(DashboardCalculations.CalculatePaymentMethodBreakdown([]));
        Assert.Empty(DashboardCalculations.CalculatePaymentMethodBreakdown([
            (SalesPaymentMethod.Cash, 0m)
        ]));
    }

    [Fact]
    public void BuildTrendSeries_DailyRangeSubtractsReturnsAndZeroFillsGaps()
    {
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 5);

        var series = DashboardCalculations.BuildTrendSeries(
            from,
            to,
            [(new DateOnly(2026, 12, 1), 1000m), (new DateOnly(2026, 12, 3), 500m)],
            [(new DateOnly(2026, 12, 3), 700m)],
            [(new DateOnly(2026, 12, 2), 400m)],
            [(new DateOnly(2026, 12, 2), 100m)]);

        Assert.Equal(DashboardTrendGranularity.Daily, series.Granularity);
        Assert.Equal(5, series.Buckets.Count);
        Assert.Equal(1000m, series.Buckets[0].NetSales);
        Assert.Equal(0m, series.Buckets[0].NetPurchases);
        Assert.Equal(300m, series.Buckets[1].NetPurchases);
        Assert.Equal(-200m, series.Buckets[2].NetSales);
        Assert.Equal(0m, series.Buckets[3].NetSales);
    }

    [Fact]
    public void BuildTrendSeries_UsesWeeklyForMediumRangeAndMonthlyForLongRange()
    {
        var weekly = DashboardCalculations.BuildTrendSeries(
            new DateOnly(2026, 10, 1),
            new DateOnly(2026, 11, 30),
            [], [], [], []);
        Assert.Equal(DashboardTrendGranularity.Weekly, weekly.Granularity);
        Assert.True(weekly.Buckets.Count >= 8);

        var monthly = DashboardCalculations.BuildTrendSeries(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 22),
            [], [], [], []);
        Assert.Equal(DashboardTrendGranularity.Monthly, monthly.Granularity);
        Assert.Equal(12, monthly.Buckets.Count);
    }

    [Fact]
    public async Task DashboardUseCases_NormalizesReversedRangeBeforeCallingStore()
    {
        var store = new RecordingDashboardStore();
        var useCases = new DashboardUseCases(store);

        var result = await useCases.GetSummaryAsync(
            new DashboardCriteria(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 1)));

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastCriteria);
        Assert.Equal(new DateOnly(2026, 12, 1), store.LastCriteria.FromDate);
        Assert.Equal(new DateOnly(2026, 12, 20), store.LastCriteria.ToDate);
    }

    [Fact]
    public void SummarizeSalesPayments_ExcludesNonZeroCustomerCreditFromCashCollectionsAndBreakdown()
    {
        var (cashCollections, customerCreditApplied, breakdown) =
            DashboardCalculations.SummarizeSalesPayments([
                (SalesPaymentMethod.Cash, 200m),
                (SalesPaymentMethod.BankTransfer, 150m),
                (SalesPaymentMethod.VodafoneCash, 50m),
                (SalesPaymentMethod.CustomerCredit, 300m)
            ]);

        Assert.Equal(400.00m, cashCollections);
        Assert.Equal(300.00m, customerCreditApplied);
        Assert.Equal(3, breakdown.Count);
        Assert.DoesNotContain(breakdown, item => item.Method == SalesPaymentMethod.CustomerCredit);
        Assert.Equal(SalesPaymentMethod.Cash, breakdown[0].Method);
        Assert.Equal(50.0m, breakdown[0].Percentage);
        Assert.Equal(100.0m, breakdown.Sum(item => item.Percentage));
    }

    [Fact]
    public void SummarizeSalesPayments_OnlyCustomerCredit_ReturnsZeroCashAndEmptyBreakdown()
    {
        var (cashCollections, customerCreditApplied, breakdown) =
            DashboardCalculations.SummarizeSalesPayments([
                (SalesPaymentMethod.CustomerCredit, 275.50m)
            ]);

        Assert.Equal(0m, cashCollections);
        Assert.Equal(275.50m, customerCreditApplied);
        Assert.Empty(breakdown);
    }

    [Fact]
    public void SummarizeSupplierCreditMovements_SeparatesSettlementsAndRefunds()
    {
        var (settlements, refunds) = DashboardCalculations.SummarizeSupplierCreditMovements([
            (SupplierCreditEntryType.InvoiceSettlement, 420.25m),
            (SupplierCreditEntryType.InvoiceSettlement, 79.75m),
            (SupplierCreditEntryType.RefundPayout, 150.00m),
            (SupplierCreditEntryType.ReturnOverpaymentCredit, 900.00m)
        ]);

        Assert.Equal(500.00m, settlements);
        Assert.Equal(150.00m, refunds);
    }

    [Fact]
    public void DashboardSalesSummary_NetCashMovement_SubtractsCashRefunds()
    {
        var summary = new DashboardSalesSummary(
            1000m, 200m, 800m, 2, 1, 400m, 1000m, 0m, 950.50m, 49.50m, 125.25m);

        Assert.Equal(825.25m, summary.NetCashMovement);
    }

    [Fact]
    public void ResolveIncomeStatementSnapshot_SuccessWithValues_ReturnsAvailable()
    {
        var statement = CreateIncomeStatement(adjustedGrossProfit: 4900m, operatingExpenses: 1200m, netIncome: 3700m);

        var (isCancelled, isAvailable, grossProfit, operatingExpenses, netIncome) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(AccountingResult<IncomeStatementResult>.Success(statement));

        Assert.False(isCancelled);
        Assert.True(isAvailable);
        Assert.Equal(4900m, grossProfit);
        Assert.Equal(1200m, operatingExpenses);
        Assert.Equal(3700m, netIncome);
    }

    [Fact]
    public void ResolveIncomeStatementSnapshot_LegitimateZeroProfit_RemainsAvailable()
    {
        var statement = CreateIncomeStatement(adjustedGrossProfit: 0m, operatingExpenses: 0m, netIncome: 0m);

        var (isCancelled, isAvailable, grossProfit, operatingExpenses, netIncome) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(AccountingResult<IncomeStatementResult>.Success(statement));

        Assert.False(isCancelled);
        Assert.True(isAvailable);
        Assert.Equal(0m, grossProfit);
        Assert.Equal(0m, operatingExpenses);
        Assert.Equal(0m, netIncome);
    }

    [Fact]
    public void ResolveIncomeStatementSnapshot_Failure_ReturnsUnavailable()
    {
        var (isCancelled, isAvailable, grossProfit, operatingExpenses, netIncome) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(
                AccountingResult<IncomeStatementResult>.Failure("AccountingPersistenceFailure"));

        Assert.False(isCancelled);
        Assert.False(isAvailable);
        Assert.Equal(0m, grossProfit);
        Assert.Equal(0m, operatingExpenses);
        Assert.Equal(0m, netIncome);
    }

    [Fact]
    public void ResolveIncomeStatementSnapshot_Cancelled_PropagatesCancellation()
    {
        var (isCancelled, isAvailable, _, _, _) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(
                AccountingResult<IncomeStatementResult>.Cancelled());

        Assert.True(isCancelled);
        Assert.False(isAvailable);
    }

    [Fact]
    public void ResolveIncomeStatementSnapshot_SuccessWithNullValue_ReturnsUnavailable()
    {
        var nullResult = new AccountingResult<IncomeStatementResult>(AccountingOutcome.Succeeded, Value: null);

        var (isCancelled, isAvailable, _, _, _) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(nullResult);

        Assert.False(isCancelled);
        Assert.False(isAvailable);
    }

    private static IncomeStatementResult CreateIncomeStatement(
        decimal adjustedGrossProfit,
        decimal operatingExpenses,
        decimal netIncome) =>
        new(
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 22),
            false,
            [], 0m, 0m, 0m, 0m, 0m,
            [], 0m, 0m, 0m, adjustedGrossProfit,
            [], 0m, 0m, 0m, 0m, adjustedGrossProfit,
            [], operatingExpenses, netIncome,
            FinancialReportPeriodWarningDto.None);

    private sealed class RecordingDashboardStore : IDashboardStore
    {
        public DashboardCriteria? LastCriteria { get; private set; }

        public Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
            DashboardCriteria criteria,
            CancellationToken cancellationToken)
        {
            LastCriteria = criteria;
            var empty = new DashboardSummaryResult(
                criteria.FromDate,
                criteria.ToDate,
                DashboardDefaults.CurrencyCode,
                new DashboardSalesSummary(0m, 0m, 0m, 0, 0, 0m, 0m, 0m, 0m),
                new DashboardPurchasingSummary(0m, 0m, 0m, 0, 0, 0m),
                new DashboardBalancesSummary(0m, 0, 0m, 0m, 0, 0m),
                new DashboardInventorySummary(0m, 0m, 0, 0, 0, 0, 0),
                new DashboardPendingActions(0, 0, 0, 0, 0, 0, 0),
                new DashboardTrendSeries(DashboardTrendGranularity.Daily, []),
                [],
                new DashboardFinancialSnapshot(false, false, false, false, false, 0m, 0m, 0m, 0m),
                [],
                []);
            return Task.FromResult(DashboardResult<DashboardSummaryResult>.Success(empty));
        }
    }
}
