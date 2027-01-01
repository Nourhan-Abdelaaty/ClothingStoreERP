using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Dashboard;

/// <summary>
/// Pure, persistence-independent calculations for the NourERP Dashboard.
/// All monetary outputs are rounded to 2 decimal places using AwayFromZero to match MoneyValidation.
/// </summary>
public static class DashboardCalculations
{
    public static DashboardDateRange ResolveDateRange(
        DashboardPeriodPreset? preset,
        DateOnly today,
        DateOnly? customFrom,
        DateOnly? customTo)
    {
        if (preset == DashboardPeriodPreset.Custom || (preset is null && (customFrom.HasValue || customTo.HasValue)))
        {
            var from = customFrom ?? new DateOnly(today.Year, today.Month, 1);
            var to = customTo ?? today;

            if (from > to)
            {
                (from, to) = (to, from);
            }

            if (to.DayNumber - from.DayNumber > DashboardDefaults.MaxCustomRangeDays)
            {
                from = to.AddDays(-DashboardDefaults.MaxCustomRangeDays);
            }

            return new DashboardDateRange(from, to, DashboardPeriodPreset.Custom);
        }

        var selected = preset ?? DashboardPeriodPreset.ThisMonth;
        return selected switch
        {
            DashboardPeriodPreset.Today => new DashboardDateRange(today, today, DashboardPeriodPreset.Today),
            DashboardPeriodPreset.Last7Days => new DashboardDateRange(today.AddDays(-6), today, DashboardPeriodPreset.Last7Days),
            DashboardPeriodPreset.Last30Days => new DashboardDateRange(today.AddDays(-29), today, DashboardPeriodPreset.Last30Days),
            DashboardPeriodPreset.ThisYear => new DashboardDateRange(new DateOnly(today.Year, 1, 1), today, DashboardPeriodPreset.ThisYear),
            _ => new DashboardDateRange(new DateOnly(today.Year, today.Month, 1), today, DashboardPeriodPreset.ThisMonth)
        };
    }

    public static decimal CalculateAverageOrderValue(decimal netSales, int invoiceCount)
    {
        if (invoiceCount <= 0)
        {
            return 0m;
        }

        return MoneyValidation.Round2(netSales / invoiceCount);
    }

    public static IReadOnlyList<DashboardPaymentMethodItem> CalculatePaymentMethodBreakdown(
        IReadOnlyList<(SalesPaymentMethod Method, decimal Amount)> totals)
    {
        ArgumentNullException.ThrowIfNull(totals);

        var grouped = totals
            .Where(t => t.Amount > 0m)
            .GroupBy(t => t.Method)
            .Select(g => (Method: g.Key, Amount: MoneyValidation.Round2(g.Sum(x => x.Amount))))
            .Where(x => x.Amount > 0m)
            .OrderByDescending(x => x.Amount)
            .ThenBy(x => x.Method)
            .ToList();

        var grandTotal = grouped.Sum(x => x.Amount);
        if (grandTotal <= 0m)
        {
            return [];
        }

        var items = new List<DashboardPaymentMethodItem>(grouped.Count);
        decimal runningPercentage = 0m;

        for (var i = 0; i < grouped.Count; i++)
        {
            var (method, amount) = grouped[i];
            decimal percentage;
            if (i == grouped.Count - 1)
            {
                percentage = Math.Clamp(Math.Round(100m - runningPercentage, 1, MidpointRounding.AwayFromZero), 0m, 100m);
            }
            else
            {
                percentage = Math.Round(amount * 100m / grandTotal, 1, MidpointRounding.AwayFromZero);
                runningPercentage += percentage;
            }

            items.Add(new DashboardPaymentMethodItem(method, amount, percentage));
        }

        return items;
    }

    public static (
        decimal CashCollections,
        decimal CustomerCreditApplied,
        IReadOnlyList<DashboardPaymentMethodItem> CashMethodBreakdown)
        SummarizeSalesPayments(IReadOnlyList<(SalesPaymentMethod Method, decimal Amount)> totals)
    {
        ArgumentNullException.ThrowIfNull(totals);

        var cashRows = totals
            .Where(t => t.Method != SalesPaymentMethod.CustomerCredit && t.Amount > 0m)
            .ToList();

        var cashCollections = MoneyValidation.Round2(cashRows.Sum(t => t.Amount));
        var customerCreditApplied = MoneyValidation.Round2(
            totals
                .Where(t => t.Method == SalesPaymentMethod.CustomerCredit && t.Amount > 0m)
                .Sum(t => t.Amount));

        return (cashCollections, customerCreditApplied, CalculatePaymentMethodBreakdown(cashRows));
    }

    public static (decimal SupplierCreditSettlements, decimal SupplierRefunds)
        SummarizeSupplierCreditMovements(IReadOnlyList<(SupplierCreditEntryType EntryType, decimal Amount)> totals)
    {
        ArgumentNullException.ThrowIfNull(totals);

        var settlements = MoneyValidation.Round2(
            totals
                .Where(t => t.EntryType == SupplierCreditEntryType.InvoiceSettlement && t.Amount > 0m)
                .Sum(t => t.Amount));

        var refunds = MoneyValidation.Round2(
            totals
                .Where(t => t.EntryType == SupplierCreditEntryType.RefundPayout && t.Amount > 0m)
                .Sum(t => t.Amount)
            - totals
                .Where(t => t.EntryType == SupplierCreditEntryType.RefundVoidReversal && t.Amount > 0m)
                .Sum(t => t.Amount));

        return (settlements, Math.Max(0m, refunds));
    }

    public static (
        bool IsCancelled,
        bool IsAvailable,
        decimal GrossProfit,
        decimal OperatingExpenses,
        decimal NetIncome)
        ResolveIncomeStatementSnapshot(AccountingResult<IncomeStatementResult> result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Outcome == AccountingOutcome.Cancelled)
        {
            return (true, false, 0m, 0m, 0m);
        }

        if (!result.Succeeded || result.Value is null)
        {
            return (false, false, 0m, 0m, 0m);
        }

        return (
            false,
            true,
            result.Value.AdjustedGrossProfit,
            result.Value.TotalOperatingExpenses,
            result.Value.NetIncome);
    }

    public static DashboardTrendSeries BuildTrendSeries(
        DateOnly fromDate,
        DateOnly toDate,
        IReadOnlyList<(DateOnly Date, decimal Amount)> salesInvoices,
        IReadOnlyList<(DateOnly Date, decimal Amount)> salesReturns,
        IReadOnlyList<(DateOnly Date, decimal Amount)> purchaseInvoices,
        IReadOnlyList<(DateOnly Date, decimal Amount)> purchaseReturns)
    {
        ArgumentNullException.ThrowIfNull(salesInvoices);
        ArgumentNullException.ThrowIfNull(salesReturns);
        ArgumentNullException.ThrowIfNull(purchaseInvoices);
        ArgumentNullException.ThrowIfNull(purchaseReturns);

        if (fromDate > toDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        var totalDays = toDate.DayNumber - fromDate.DayNumber + 1;
        var granularity = totalDays <= 31
            ? DashboardTrendGranularity.Daily
            : totalDays <= 92
                ? DashboardTrendGranularity.Weekly
                : DashboardTrendGranularity.Monthly;

        var buckets = BuildEmptyBuckets(fromDate, toDate, granularity);
        var netSalesByBucket = new decimal[buckets.Count];
        var netPurchasesByBucket = new decimal[buckets.Count];

        Accumulate(buckets, netSalesByBucket, salesInvoices, sign: 1m);
        Accumulate(buckets, netSalesByBucket, salesReturns, sign: -1m);
        Accumulate(buckets, netPurchasesByBucket, purchaseInvoices, sign: 1m);
        Accumulate(buckets, netPurchasesByBucket, purchaseReturns, sign: -1m);

        var result = new List<DashboardTrendBucket>(buckets.Count);
        for (var i = 0; i < buckets.Count; i++)
        {
            result.Add(new DashboardTrendBucket(
                buckets[i].Start,
                buckets[i].End,
                MoneyValidation.Round2(netSalesByBucket[i]),
                MoneyValidation.Round2(netPurchasesByBucket[i])));
        }

        return new DashboardTrendSeries(granularity, result);
    }

    private static List<(DateOnly Start, DateOnly End)> BuildEmptyBuckets(
        DateOnly fromDate,
        DateOnly toDate,
        DashboardTrendGranularity granularity)
    {
        var buckets = new List<(DateOnly Start, DateOnly End)>();

        if (granularity == DashboardTrendGranularity.Daily)
        {
            for (var d = fromDate; d <= toDate; d = d.AddDays(1))
            {
                buckets.Add((d, d));
            }
        }
        else if (granularity == DashboardTrendGranularity.Weekly)
        {
            var start = fromDate;
            while (start <= toDate)
            {
                var end = start.AddDays(6);
                if (end > toDate)
                {
                    end = toDate;
                }

                buckets.Add((start, end));
                start = end.AddDays(1);
            }
        }
        else
        {
            var cursor = new DateOnly(fromDate.Year, fromDate.Month, 1);
            while (cursor <= toDate)
            {
                var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
                var bucketStart = cursor < fromDate ? fromDate : cursor;
                var bucketEnd = monthEnd > toDate ? toDate : monthEnd;
                buckets.Add((bucketStart, bucketEnd));
                cursor = cursor.AddMonths(1);
            }
        }

        return buckets;
    }

    private static void Accumulate(
        IReadOnlyList<(DateOnly Start, DateOnly End)> buckets,
        decimal[] target,
        IReadOnlyList<(DateOnly Date, decimal Amount)> entries,
        decimal sign)
    {
        foreach (var (date, amount) in entries)
        {
            var index = FindBucketIndex(buckets, date);
            if (index >= 0)
            {
                target[index] += amount * sign;
            }
        }
    }

    private static int FindBucketIndex(IReadOnlyList<(DateOnly Start, DateOnly End)> buckets, DateOnly date)
    {
        var low = 0;
        var high = buckets.Count - 1;

        while (low <= high)
        {
            var mid = low + ((high - low) / 2);
            var bucket = buckets[mid];
            if (date < bucket.Start)
            {
                high = mid - 1;
            }
            else if (date > bucket.End)
            {
                low = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return -1;
    }
}
