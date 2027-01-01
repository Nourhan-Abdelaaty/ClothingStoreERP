using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Expenses;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Dashboard;

internal sealed class DashboardStore : IDashboardStore
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAccountingStore _accountingStore;
    private readonly ILogger<DashboardStore> _logger;

    public DashboardStore(
        ApplicationDbContext dbContext,
        IAccountingStore accountingStore,
        ILogger<DashboardStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(accountingStore);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _accountingStore = accountingStore;
        _logger = logger;
    }

    public async Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
        DashboardCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var fromDate = criteria.FromDate;
            var toDate = criteria.ToDate;

            // Sequential queries on the scoped DbContext (EF Core DbContext is not thread-safe).
            var (salesSummary, salesInvDaily, salesRetDaily, paymentMethods) =
                await LoadSalesMetricsAsync(fromDate, toDate, cancellationToken);

            var (purchasingSummary, purInvDaily, purRetDaily) =
                await LoadPurchasingMetricsAsync(fromDate, toDate, cancellationToken);

            var expensesSummary = await LoadExpensesSummaryAsync(fromDate, toDate, cancellationToken);

            var balancesSummary = await LoadBalancesAsync(cancellationToken);

            var (inventorySummary, outOfStockItems) =
                await LoadInventoryMetricsAsync(cancellationToken);

            var pendingActions = await LoadPendingActionsAsync(
                inventorySummary.OutOfStockActiveVariantCount,
                inventorySummary.UncostedPositiveStockCount,
                cancellationToken);

            var (financialSnapshot, isCancelled) = await LoadFinancialSnapshotAsync(fromDate, toDate, cancellationToken);
            if (isCancelled || financialSnapshot is null)
            {
                return DashboardResult<DashboardSummaryResult>.Cancelled();
            }

            var recentActivity = await LoadRecentActivityAsync(cancellationToken);

            var trend = DashboardCalculations.BuildTrendSeries(
                fromDate,
                toDate,
                salesInvDaily,
                salesRetDaily,
                purInvDaily,
                purRetDaily);

            var result = new DashboardSummaryResult(
                fromDate,
                toDate,
                DashboardDefaults.CurrencyCode,
                salesSummary,
                purchasingSummary,
                balancesSummary,
                inventorySummary,
                pendingActions,
                trend,
                paymentMethods,
                financialSnapshot,
                recentActivity,
                outOfStockItems,
                expensesSummary);

            return DashboardResult<DashboardSummaryResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return DashboardResult<DashboardSummaryResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to load NourERP Dashboard summary.");
            return DashboardResult<DashboardSummaryResult>.Failure("DashboardLoadFailure");
        }
    }

    private async Task<(
        DashboardSalesSummary Summary,
        List<(DateOnly Date, decimal Amount)> InvoicesByDate,
        List<(DateOnly Date, decimal Amount)> ReturnsByDate,
        IReadOnlyList<DashboardPaymentMethodItem> PaymentMethods)>
        LoadSalesMetricsAsync(DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken)
    {
        var invoiceBuckets = await _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Approved
                        && i.InvoiceDate >= fromDate
                        && i.InvoiceDate <= toDate)
            .GroupBy(i => new { i.InvoiceDate, i.SaleType })
            .Select(g => new
            {
                g.Key.InvoiceDate,
                g.Key.SaleType,
                Count = g.Count(),
                Total = g.Sum(x => x.FinalTotal)
            })
            .ToListAsync(cancellationToken);

        var returnBuckets = await _dbContext.SalesReturns
            .AsNoTracking()
            .Where(r => r.Status == SalesReturnStatus.Approved
                        && r.ReturnDate >= fromDate
                        && r.ReturnDate <= toDate)
            .GroupBy(r => r.ReturnDate)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(),
                Total = g.Sum(x => x.TotalReturnAmount),
                CashRefundTotal = g.Sum(x => x.CashRefundAmount)
            })
            .ToListAsync(cancellationToken);

        var methodTotalsRaw = await _dbContext.SalesPaymentMethodLines
            .AsNoTracking()
            .Join(
                _dbContext.SalesPayments.AsNoTracking()
                    .Where(p => p.Status == SalesPaymentStatus.Active
                                && p.PaymentDate >= fromDate
                                && p.PaymentDate <= toDate),
                l => l.SalesPaymentId,
                p => p.Id,
                (l, _) => new { l.PaymentMethod, l.Amount })
            .GroupBy(x => x.PaymentMethod)
            .Select(g => new { Method = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var grossApprovedSales = MoneyValidation.Round2(invoiceBuckets.Sum(x => x.Total));
        var approvedReturns = MoneyValidation.Round2(returnBuckets.Sum(x => x.Total));
        var cashRefunds = MoneyValidation.Round2(returnBuckets.Sum(x => x.CashRefundTotal));
        var netSales = MoneyValidation.Round2(grossApprovedSales - approvedReturns);
        var invoiceCount = invoiceBuckets.Sum(x => x.Count);
        var returnCount = returnBuckets.Sum(x => x.Count);
        var cashSales = MoneyValidation.Round2(invoiceBuckets.Where(x => x.SaleType == SaleType.Cash).Sum(x => x.Total));
        var creditSales = MoneyValidation.Round2(invoiceBuckets.Where(x => x.SaleType == SaleType.Credit).Sum(x => x.Total));

        var (cashCollections, customerCreditApplied, paymentMethods) =
            DashboardCalculations.SummarizeSalesPayments(
                methodTotalsRaw.Select(x => (x.Method, x.Total)).ToList());

        var invoicesByDate = invoiceBuckets
            .GroupBy(x => x.InvoiceDate)
            .Select(g => (g.Key, g.Sum(x => x.Total)))
            .ToList();

        var returnsByDate = returnBuckets
            .Select(x => (x.Key, x.Total))
            .ToList();

        var summary = new DashboardSalesSummary(
            grossApprovedSales,
            approvedReturns,
            netSales,
            invoiceCount,
            returnCount,
            // Match ReportsStore AOV (approved invoices net of discounts, pre-returns) so AOV never goes negative.
            DashboardCalculations.CalculateAverageOrderValue(grossApprovedSales, invoiceCount),
            cashSales,
            creditSales,
            cashCollections,
            customerCreditApplied,
            cashRefunds);

        return (summary, invoicesByDate, returnsByDate, paymentMethods);
    }

    private async Task<(
        DashboardPurchasingSummary Summary,
        List<(DateOnly Date, decimal Amount)> InvoicesByDate,
        List<(DateOnly Date, decimal Amount)> ReturnsByDate)>
        LoadPurchasingMetricsAsync(DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken)
    {
        var invoiceBuckets = await _dbContext.PurchaseInvoices
            .AsNoTracking()
            .Where(i => i.Status == PurchaseInvoiceStatus.Approved
                        && i.InvoiceDate >= fromDate
                        && i.InvoiceDate <= toDate)
            .GroupBy(i => i.InvoiceDate)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(),
                Total = g.Sum(x => x.FinalTotal)
            })
            .ToListAsync(cancellationToken);

        var returnBuckets = await _dbContext.PurchaseReturns
            .AsNoTracking()
            .Where(r => r.Status == PurchaseReturnStatus.Approved
                        && r.ReturnDate >= fromDate
                        && r.ReturnDate <= toDate)
            .GroupBy(r => r.ReturnDate)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(),
                Total = g.Sum(x => x.TotalReturnAmount)
            })
            .ToListAsync(cancellationToken);

        var paymentsOut = MoneyValidation.Round2(await _dbContext.SupplierPayments
            .AsNoTracking()
            .Where(p => p.Status == SupplierPaymentStatus.Active
                        && p.PaymentDate >= fromDate
                        && p.PaymentDate <= toDate)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m);

        // Match AccountingStore.GetSubledgerReconciliationAsync UTC day-boundary convention for credit ledgers.
        var fromStartUtc = new DateTimeOffset(fromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toEndExclusiveUtc = new DateTimeOffset(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var supplierCreditMovementsRaw = await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(c => (c.EntryType == SupplierCreditEntryType.InvoiceSettlement
                         || c.EntryType == SupplierCreditEntryType.RefundPayout
                         || c.EntryType == SupplierCreditEntryType.RefundVoidReversal)
                        && c.OccurredAtUtc >= fromStartUtc
                        && c.OccurredAtUtc < toEndExclusiveUtc)
            .GroupBy(c => c.EntryType)
            .Select(g => new { EntryType = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var (supplierCreditSettlements, supplierRefunds) =
            DashboardCalculations.SummarizeSupplierCreditMovements(
                supplierCreditMovementsRaw.Select(x => (x.EntryType, x.Total)).ToList());

        var grossPurchases = MoneyValidation.Round2(invoiceBuckets.Sum(x => x.Total));
        var approvedReturns = MoneyValidation.Round2(returnBuckets.Sum(x => x.Total));
        var netPurchases = MoneyValidation.Round2(grossPurchases - approvedReturns);
        var invoiceCount = invoiceBuckets.Sum(x => x.Count);
        var returnCount = returnBuckets.Sum(x => x.Count);

        var summary = new DashboardPurchasingSummary(
            grossPurchases,
            approvedReturns,
            netPurchases,
            invoiceCount,
            returnCount,
            paymentsOut,
            supplierCreditSettlements,
            supplierRefunds);

        var invoicesByDate = invoiceBuckets.Select(x => (x.Key, x.Total)).ToList();
        var returnsByDate = returnBuckets.Select(x => (x.Key, x.Total)).ToList();

        return (summary, invoicesByDate, returnsByDate);
    }

    private async Task<DashboardBalancesSummary> LoadBalancesAsync(CancellationToken cancellationToken)
    {
        // --- Accounts Receivable (matches AccountingStore.GetSubledgerReconciliationAsync verbatim) ---
        var arInvByCustomer = await _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Approved)
            .GroupBy(i => i.CustomerId)
            .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.FinalTotal) })
            .ToListAsync(cancellationToken);

        var arPayByCustomer = await _dbContext.SalesPayments
            .AsNoTracking()
            .Where(p => p.Status == SalesPaymentStatus.Active)
            .GroupBy(p => p.CustomerId)
            .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.TotalAmount) })
            .ToListAsync(cancellationToken);

        var arRetByCustomer = await _dbContext.SalesReturns
            .AsNoTracking()
            .Where(r => r.Status == SalesReturnStatus.Approved)
            .GroupBy(r => r.CustomerId)
            .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.BalanceReductionAmount) })
            .ToListAsync(cancellationToken);

        var exchangeCandidates = await _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Approved && i.ExchangeForReturnId.HasValue)
            .Select(i => new
            {
                i.Id,
                i.CustomerId,
                ExchangeForReturnId = i.ExchangeForReturnId!.Value,
                i.FinalTotal
            })
            .ToListAsync(cancellationToken);

        decimal totalExchangeOffset = 0m;
        var exchangeOffsetByCustomer = new Dictionary<Guid, decimal>();
        if (exchangeCandidates.Count > 0)
        {
            var returnIds = exchangeCandidates.Select(i => i.ExchangeForReturnId).Distinct().ToList();
            var approvedExchangeReturns = await _dbContext.SalesReturns
                .AsNoTracking()
                .Where(r => returnIds.Contains(r.Id)
                            && r.Status == SalesReturnStatus.Approved
                            && r.ReturnType == SalesReturnType.Exchange
                            && r.ExchangeSalesInvoiceId.HasValue)
                .Select(r => new
                {
                    r.Id,
                    ExchangeSalesInvoiceId = r.ExchangeSalesInvoiceId!.Value,
                    r.TotalReturnAmount
                })
                .ToListAsync(cancellationToken);

            var returnTupleList = approvedExchangeReturns
                .Select(r => (r.Id, r.ExchangeSalesInvoiceId, r.TotalReturnAmount))
                .ToList();

            totalExchangeOffset = AccountingStore.ComputeVerifiedExchangeOffsetTotal(
                exchangeCandidates.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                returnTupleList);

            foreach (var group in exchangeCandidates.Where(c => c.CustomerId.HasValue).GroupBy(c => c.CustomerId!.Value))
            {
                var customerOffset = AccountingStore.ComputeVerifiedExchangeOffsetTotal(
                    group.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                    returnTupleList);
                if (customerOffset != 0m)
                {
                    exchangeOffsetByCustomer[group.Key] = customerOffset;
                }
            }
        }

        // Include posted (unreversed) AR & AP Opening Balance lines so Dashboard matches GL & Reconciliation.
        var reversedObIds = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.Status == JournalEntryStatus.Posted && e.ReversalOfJournalEntryId.HasValue)
            .Select(e => e.ReversalOfJournalEntryId!.Value)
            .ToListAsync(cancellationToken);

        var arApMappingKeys = new[] { AccountingMappingKeys.AccountsReceivable, AccountingMappingKeys.AccountsPayable };
        var arApMappings = await _dbContext.AccountMappings
            .AsNoTracking()
            .Where(m => arApMappingKeys.Contains(m.MappingKey))
            .Select(m => new { m.MappingKey, m.AccountId })
            .ToListAsync(cancellationToken);

        var arAccountId = arApMappings.FirstOrDefault(m => string.Equals(m.MappingKey, AccountingMappingKeys.AccountsReceivable, StringComparison.OrdinalIgnoreCase))?.AccountId;
        var apAccountId = arApMappings.FirstOrDefault(m => string.Equals(m.MappingKey, AccountingMappingKeys.AccountsPayable, StringComparison.OrdinalIgnoreCase))?.AccountId;

        var arObLines = arAccountId.HasValue
            ? await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted
                                    && e.EntryType == JournalEntryType.OpeningBalance
                                    && !reversedObIds.Contains(e.Id)),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, _) => new { l.AccountId, l.CustomerId, l.Debit, l.Credit })
                .Where(l => l.AccountId == arAccountId.Value)
                .ToListAsync(cancellationToken)
            : [];

        var arOpeningTotal = arObLines.Sum(l => l.Debit - l.Credit);

        var customerReceivablesTotal = MoneyValidation.Round2(
            arOpeningTotal
            + arInvByCustomer.Sum(x => x.Total)
            - arPayByCustomer.Sum(x => x.Total)
            - arRetByCustomer.Sum(x => x.Total)
            - totalExchangeOffset);

        var customerBalances = new Dictionary<Guid, decimal>();
        foreach (var ob in arObLines.Where(l => l.CustomerId.HasValue))
        {
            customerBalances[ob.CustomerId!.Value] = customerBalances.GetValueOrDefault(ob.CustomerId.Value) + (ob.Debit - ob.Credit);
        }
        foreach (var row in arInvByCustomer.Where(x => x.CustomerId.HasValue))
        {
            customerBalances[row.CustomerId!.Value] = customerBalances.GetValueOrDefault(row.CustomerId.Value) + row.Total;
        }
        foreach (var row in arPayByCustomer.Where(x => x.CustomerId.HasValue))
        {
            customerBalances[row.CustomerId!.Value] = customerBalances.GetValueOrDefault(row.CustomerId.Value) - row.Total;
        }
        foreach (var row in arRetByCustomer.Where(x => x.CustomerId.HasValue))
        {
            customerBalances[row.CustomerId!.Value] = customerBalances.GetValueOrDefault(row.CustomerId.Value) - row.Total;
        }
        foreach (var kvp in exchangeOffsetByCustomer)
        {
            customerBalances[kvp.Key] = customerBalances.GetValueOrDefault(kvp.Key) - kvp.Value;
        }

        var customersWithBalance = customerBalances.Values.Count(b => MoneyValidation.Round2(b) > 0m);

        var customerCreditTotals = await _dbContext.CustomerCreditEntries
            .AsNoTracking()
            .GroupBy(e => e.Direction)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var customerCreditLiability = MoneyValidation.Round2(
            customerCreditTotals.Sum(x => x.Key == CustomerCreditDirection.Credit ? x.Total : -x.Total));

        // --- Accounts Payable (matches AccountingStore.GetSubledgerReconciliationAsync verbatim) ---
        var apInvBySupplier = await _dbContext.PurchaseInvoices
            .AsNoTracking()
            .Where(i => i.Status == PurchaseInvoiceStatus.Approved)
            .GroupBy(i => i.SupplierId)
            .Select(g => new { SupplierId = g.Key, Total = g.Sum(x => x.FinalTotal) })
            .ToListAsync(cancellationToken);

        var apPayBySupplier = await _dbContext.SupplierPayments
            .AsNoTracking()
            .Where(p => p.Status == SupplierPaymentStatus.Active)
            .GroupBy(p => p.SupplierId)
            .Select(g => new { SupplierId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var apRetBySupplier = await _dbContext.PurchaseReturns
            .AsNoTracking()
            .Where(r => r.Status == PurchaseReturnStatus.Approved)
            .GroupBy(r => r.SupplierId)
            .Select(g => new { SupplierId = g.Key, Total = g.Sum(x => x.TotalReturnAmount) })
            .ToListAsync(cancellationToken);

        var apCreditSettledBySupplier = await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(c => c.EntryType == SupplierCreditEntryType.InvoiceSettlement)
            .GroupBy(c => c.SupplierId)
            .Select(g => new { SupplierId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var apCreditIssuedBySupplier = await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(c => c.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit)
            .GroupBy(c => c.SupplierId)
            .Select(g => new { SupplierId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var apObLines = apAccountId.HasValue
            ? await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted
                                    && e.EntryType == JournalEntryType.OpeningBalance
                                    && !reversedObIds.Contains(e.Id)),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, _) => new { l.AccountId, l.SupplierId, l.Debit, l.Credit })
                .Where(l => l.AccountId == apAccountId.Value)
                .ToListAsync(cancellationToken)
            : [];

        var apOpeningTotal = apObLines.Sum(l => l.Credit - l.Debit);

        var supplierPayablesTotal = MoneyValidation.Round2(
            apOpeningTotal
            + apInvBySupplier.Sum(x => x.Total)
            - apPayBySupplier.Sum(x => x.Total)
            - apCreditSettledBySupplier.Sum(x => x.Total)
            - apRetBySupplier.Sum(x => x.Total)
            + apCreditIssuedBySupplier.Sum(x => x.Total));

        var supplierBalances = new Dictionary<Guid, decimal>();
        foreach (var ob in apObLines.Where(l => l.SupplierId.HasValue))
        {
            supplierBalances[ob.SupplierId!.Value] = supplierBalances.GetValueOrDefault(ob.SupplierId.Value) + (ob.Credit - ob.Debit);
        }
        foreach (var row in apInvBySupplier)
        {
            supplierBalances[row.SupplierId] = supplierBalances.GetValueOrDefault(row.SupplierId) + row.Total;
        }
        foreach (var row in apPayBySupplier)
        {
            supplierBalances[row.SupplierId] = supplierBalances.GetValueOrDefault(row.SupplierId) - row.Total;
        }
        foreach (var row in apCreditSettledBySupplier)
        {
            supplierBalances[row.SupplierId] = supplierBalances.GetValueOrDefault(row.SupplierId) - row.Total;
        }
        foreach (var row in apRetBySupplier)
        {
            supplierBalances[row.SupplierId] = supplierBalances.GetValueOrDefault(row.SupplierId) - row.Total;
        }
        foreach (var row in apCreditIssuedBySupplier)
        {
            supplierBalances[row.SupplierId] = supplierBalances.GetValueOrDefault(row.SupplierId) + row.Total;
        }

        var suppliersWithBalance = supplierBalances.Values.Count(b => MoneyValidation.Round2(b) > 0m);

        var supplierCreditTotals = await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .GroupBy(e => e.Direction)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var supplierCreditAdvances = MoneyValidation.Round2(
            supplierCreditTotals.Sum(x => x.Key == SupplierCreditDirection.Credit ? x.Total : -x.Total));

        return new DashboardBalancesSummary(
            customerReceivablesTotal,
            customersWithBalance,
            customerCreditLiability,
            supplierPayablesTotal,
            suppliersWithBalance,
            supplierCreditAdvances);
    }

    private async Task<(
        DashboardInventorySummary Summary,
        IReadOnlyList<DashboardOutOfStockItem> OutOfStockItems)>
        LoadInventoryMetricsAsync(CancellationToken cancellationToken)
    {
        var activeProductCount = await _dbContext.Products
            .AsNoTracking()
            .CountAsync(p => p.IsActive, cancellationToken);

        // Total carrying value matches AccountingStore.GetSubledgerReconciliationAsync (single-branch MWAC pool).
        var balanceTotals = await _dbContext.StockBalances
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalValue = g.Sum(b => b.RemainingValue),
                TotalUnits = g.Sum(b => b.QuantityOnHand),
                UncostedCount = g.Count(b => b.QuantityOnHand > 0m && b.RemainingValue <= 0m)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var totalValue = MoneyValidation.Round2(balanceTotals?.TotalValue ?? 0m);
        var totalUnits = balanceTotals?.TotalUnits ?? 0m;
        var uncostedCount = balanceTotals?.UncostedCount ?? 0;

        // Aggregate stock across all warehouses via correlated scalar subquery so EF Core translates
        // InStock / OutOfStock predicates reliably across all SQL Server plans.
        var variantStockQuery =
            from variant in _dbContext.ProductVariants.AsNoTracking()
            where variant.IsActive && variant.Product!.IsActive
            select new
            {
                ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                ProductVariantId = variant.Id,
                ProductName = variant.Product!.Name,
                variant.Sku,
                variant.Size,
                variant.Color,
                variant.SellingPrice,
                QuantityOnHand = _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.ProductVariantId == variant.Id)
                    .Sum(b => (decimal?)b.QuantityOnHand) ?? 0m
            };

        var activeVariantCount = await variantStockQuery.CountAsync(cancellationToken);
        var inStockCount = await variantStockQuery.CountAsync(x => x.QuantityOnHand > 0m, cancellationToken);
        var outOfStockCount = Math.Max(0, activeVariantCount - inStockCount);

        var outOfStockItems = await variantStockQuery
            .Where(x => x.QuantityOnHand <= 0m)
            .OrderBy(x => x.ProductName)
            .ThenBy(x => x.Sku)
            .Take(DashboardDefaults.OutOfStockWatchlistLimit)
            .Select(x => new DashboardOutOfStockItem(
                x.ProductId,
                x.ProductVariantId,
                x.ProductName,
                x.Sku,
                x.Size,
                x.Color,
                x.SellingPrice))
            .ToListAsync(cancellationToken);

        var summary = new DashboardInventorySummary(
            totalValue,
            totalUnits,
            activeProductCount,
            activeVariantCount,
            inStockCount,
            outOfStockCount,
            uncostedCount);

        return (summary, outOfStockItems);
    }

    private async Task<DashboardPendingActions> LoadPendingActionsAsync(
        int outOfStockActiveVariants,
        int uncostedPositiveStockVariants,
        CancellationToken cancellationToken)
    {
        var draftSalesInvoices = await _dbContext.SalesInvoices
            .AsNoTracking()
            .CountAsync(i => i.Status == SalesInvoiceStatus.Draft, cancellationToken);

        var draftPurchaseInvoices = await _dbContext.PurchaseInvoices
            .AsNoTracking()
            .CountAsync(i => i.Status == PurchaseInvoiceStatus.Draft, cancellationToken);

        var draftPurchaseReturns = await _dbContext.PurchaseReturns
            .AsNoTracking()
            .CountAsync(r => r.Status == PurchaseReturnStatus.Draft, cancellationToken);

        var draftStocktakes = await _dbContext.StocktakeSessions
            .AsNoTracking()
            .CountAsync(s => s.Status == StocktakeStatus.Draft, cancellationToken);

        var draftJournalEntries = await _dbContext.JournalEntries
            .AsNoTracking()
            .CountAsync(e => e.Status == JournalEntryStatus.Draft, cancellationToken);

        return new DashboardPendingActions(
            draftSalesInvoices,
            draftPurchaseInvoices,
            draftPurchaseReturns,
            draftStocktakes,
            draftJournalEntries,
            outOfStockActiveVariants,
            uncostedPositiveStockVariants);
    }

    private async Task<(DashboardFinancialSnapshot? Snapshot, bool IsCancelled)> LoadFinancialSnapshotAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.AccountingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

        var hasPosted = await _dbContext.JournalEntries
            .AsNoTracking()
            .AnyAsync(e => e.Status == JournalEntryStatus.Posted, cancellationToken);

        if (!hasPosted)
        {
            return (new DashboardFinancialSnapshot(
                HasPostedJournalEntries: false,
                IsCutoverDateSet: settings?.CutoverDate.HasValue == true,
                CashAndBankBalance: 0m,
                GrossProfit: 0m,
                OperatingExpenses: 0m,
                NetIncome: 0m,
                IsIncomeStatementAvailable: true), false);
        }

        // Reuse existing GL-only Income Statement calculation; never mask failures as zero figures.
        var incomeStatementResult = await _accountingStore.GetIncomeStatementAsync(
            new IncomeStatementCriteria(fromDate, toDate, IncludeZeroBalances: false),
            cancellationToken);

        var (isCancelled, isIncomeStatementAvailable, grossProfit, operatingExpenses, netIncome) =
            DashboardCalculations.ResolveIncomeStatementSnapshot(incomeStatementResult);

        if (isCancelled)
        {
            return (null, true);
        }

        if (!isIncomeStatementAvailable)
        {
            _logger.LogWarning(
                "Income statement snapshot unavailable for Dashboard period {FromDate} to {ToDate} (outcome: {Outcome}).",
                fromDate,
                toDate,
                incomeStatementResult.Outcome);
        }

        // Resolve Cash & Bank scope dynamically from AccountMappings (zero hardcoded GL codes).
        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .Select(a => new FinancialReportAccountInput(
                a.Id,
                a.Code,
                a.NameEn,
                a.NameAr,
                a.AccountType,
                a.NormalBalance,
                a.IsPostable,
                a.IsActive,
                a.ParentAccountId))
            .ToListAsync(cancellationToken);

        var cashKeys = new[]
        {
            AccountingMappingKeys.CashOnHand,
            AccountingMappingKeys.BankTransfer,
            AccountingMappingKeys.VodafoneCash
        };

        var cashMappings = await _dbContext.AccountMappings
            .AsNoTracking()
            .Where(m => cashKeys.Contains(m.MappingKey))
            .Select(m => new { m.MappingKey, m.AccountId })
            .ToListAsync(cancellationToken);

        Guid? ResolveCashMapping(string key) =>
            cashMappings.FirstOrDefault(m => string.Equals(m.MappingKey, key, StringComparison.OrdinalIgnoreCase))?.AccountId;

        var cashScopeIds = FinancialReportBuilder.GetSubtreeAccountIds(
            accounts,
            ResolveCashMapping(AccountingMappingKeys.CashOnHand),
            ResolveCashMapping(AccountingMappingKeys.BankTransfer),
            ResolveCashMapping(AccountingMappingKeys.VodafoneCash));

        decimal cashAndBankBalance = 0m;
        if (cashScopeIds.Count > 0)
        {
            cashAndBankBalance = MoneyValidation.Round2(await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => cashScopeIds.Contains(l.AccountId))
                .Join(
                    _dbContext.JournalEntries.AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted && e.EntryDate <= toDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, _) => l.Debit - l.Credit)
                .SumAsync(x => (decimal?)x, cancellationToken) ?? 0m);
        }

        return (new DashboardFinancialSnapshot(
            HasPostedJournalEntries: true,
            IsCutoverDateSet: settings?.CutoverDate.HasValue == true,
            CashAndBankBalance: cashAndBankBalance,
            GrossProfit: grossProfit,
            OperatingExpenses: operatingExpenses,
            NetIncome: netIncome,
            IsIncomeStatementAvailable: isIncomeStatementAvailable), false);
    }

    private async Task<DashboardExpensesSummary> LoadExpensesSummaryAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var periodExpenses = await _dbContext.Expenses
            .AsNoTracking()
            .Where(e => e.ExpenseDate >= fromDate && e.ExpenseDate <= toDate)
            .Select(e => new { e.Status, e.Amount })
            .ToListAsync(cancellationToken);

        var grossPeriodTotal = periodExpenses.Sum(e => e.Amount);
        var postedCount = periodExpenses.Count(e => e.Status == ExpenseStatus.Posted);
        var voidedCount = periodExpenses.Count(e => e.Status == ExpenseStatus.Voided);

        // Subtract void reversals whose GL reversal EntryDate falls within [fromDate, toDate]
        // so cross-month voids (ACC-OQ-04) match GL Income Statement exactly.
        var voidedWithReversal = await _dbContext.Expenses
            .AsNoTracking()
            .Where(e => e.Status == ExpenseStatus.Voided)
            .Select(e => new { e.Amount, e.ReversalJournalEntryId, e.VoidedAtUtc })
            .ToListAsync(cancellationToken);

        var reversalJeIds = voidedWithReversal
            .Where(e => e.ReversalJournalEntryId.HasValue)
            .Select(e => e.ReversalJournalEntryId!.Value)
            .Distinct()
            .ToList();

        var reversalDates = reversalJeIds.Count > 0
            ? await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(je => reversalJeIds.Contains(je.Id))
                .ToDictionaryAsync(je => je.Id, je => je.EntryDate, cancellationToken)
            : new Dictionary<Guid, DateOnly>();

        var reversalsInPeriod = voidedWithReversal
            .Where(e =>
            {
                DateOnly? revDate = e.ReversalJournalEntryId.HasValue && reversalDates.TryGetValue(e.ReversalJournalEntryId.Value, out var d)
                    ? d
                    : (e.VoidedAtUtc.HasValue ? DateOnly.FromDateTime(e.VoidedAtUtc.Value.UtcDateTime) : null);
                return revDate.HasValue && revDate.Value >= fromDate && revDate.Value <= toDate;
            })
            .Sum(e => e.Amount);

        return new DashboardExpensesSummary(
            MoneyValidation.Round2(grossPeriodTotal - reversalsInPeriod),
            postedCount,
            voidedCount);
    }

    private async Task<IReadOnlyList<DashboardRecentActivityItem>> LoadRecentActivityAsync(
        CancellationToken cancellationToken)
    {
        const int take = DashboardDefaults.RecentActivityLimit;
        var combined = new List<DashboardRecentActivityItem>(take * 8);

        var recentSalesInvoices = await (
            from inv in _dbContext.SalesInvoices.AsNoTracking()
            join cust in _dbContext.Customers.AsNoTracking() on inv.CustomerId equals cust.Id into custs
            from cust in custs.DefaultIfEmpty()
            orderby inv.CreatedAtUtc descending
            select new
            {
                inv.Id,
                inv.InvoiceNumber,
                PartyName = cust != null ? cust.Name : null,
                inv.InvoiceDate,
                inv.CreatedAtUtc,
                inv.FinalTotal,
                inv.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentSalesInvoices.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.SalesInvoice,
            x.Id,
            x.InvoiceNumber,
            x.PartyName,
            x.InvoiceDate,
            x.CreatedAtUtc,
            x.FinalTotal,
            x.Status.ToString())));

        var recentSalesReturns = await (
            from ret in _dbContext.SalesReturns.AsNoTracking()
            join cust in _dbContext.Customers.AsNoTracking() on ret.CustomerId equals cust.Id into custs
            from cust in custs.DefaultIfEmpty()
            orderby ret.CreatedAtUtc descending
            select new
            {
                ret.Id,
                ret.ReturnNumber,
                PartyName = cust != null ? cust.Name : null,
                ret.ReturnDate,
                ret.CreatedAtUtc,
                ret.TotalReturnAmount,
                ret.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentSalesReturns.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.SalesReturn,
            x.Id,
            x.ReturnNumber,
            x.PartyName,
            x.ReturnDate,
            x.CreatedAtUtc,
            x.TotalReturnAmount,
            x.Status.ToString())));

        var recentSalesPayments = await (
            from pay in _dbContext.SalesPayments.AsNoTracking()
            join cust in _dbContext.Customers.AsNoTracking() on pay.CustomerId equals cust.Id into custs
            from cust in custs.DefaultIfEmpty()
            orderby pay.CreatedAtUtc descending
            select new
            {
                pay.SalesInvoiceId,
                pay.PaymentNumber,
                PartyName = cust != null ? cust.Name : null,
                pay.PaymentDate,
                pay.CreatedAtUtc,
                pay.TotalAmount,
                pay.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentSalesPayments.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.SalesPayment,
            x.SalesInvoiceId,
            x.PaymentNumber,
            x.PartyName,
            x.PaymentDate,
            x.CreatedAtUtc,
            x.TotalAmount,
            x.Status.ToString())));

        var recentPurchaseInvoices = await (
            from inv in _dbContext.PurchaseInvoices.AsNoTracking()
            join sup in _dbContext.Suppliers.AsNoTracking() on inv.SupplierId equals sup.Id
            orderby inv.CreatedAtUtc descending
            select new
            {
                inv.Id,
                inv.InvoiceNumber,
                PartyName = sup.Name,
                inv.InvoiceDate,
                inv.CreatedAtUtc,
                inv.FinalTotal,
                inv.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentPurchaseInvoices.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.PurchaseInvoice,
            x.Id,
            x.InvoiceNumber,
            x.PartyName,
            x.InvoiceDate,
            x.CreatedAtUtc,
            x.FinalTotal,
            x.Status.ToString())));

        var recentPurchaseReturns = await (
            from ret in _dbContext.PurchaseReturns.AsNoTracking()
            join sup in _dbContext.Suppliers.AsNoTracking() on ret.SupplierId equals sup.Id
            orderby ret.CreatedAtUtc descending
            select new
            {
                ret.Id,
                ret.ReturnNumber,
                PartyName = sup.Name,
                ret.ReturnDate,
                ret.CreatedAtUtc,
                ret.TotalReturnAmount,
                ret.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentPurchaseReturns.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.PurchaseReturn,
            x.Id,
            x.ReturnNumber,
            x.PartyName,
            x.ReturnDate,
            x.CreatedAtUtc,
            x.TotalReturnAmount,
            x.Status.ToString())));

        var recentSupplierPayments = await (
            from pay in _dbContext.SupplierPayments.AsNoTracking()
            join sup in _dbContext.Suppliers.AsNoTracking() on pay.SupplierId equals sup.Id
            orderby pay.CreatedAtUtc descending
            select new
            {
                pay.PurchaseInvoiceId,
                pay.PaymentNumber,
                PartyName = sup.Name,
                pay.PaymentDate,
                pay.CreatedAtUtc,
                pay.Amount,
                pay.Status
            })
            .Take(take)
            .ToListAsync(cancellationToken);
        combined.AddRange(recentSupplierPayments.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.SupplierPayment,
            x.PurchaseInvoiceId,
            x.PaymentNumber,
            x.PartyName,
            x.PaymentDate,
            x.CreatedAtUtc,
            x.Amount,
            x.Status.ToString())));

        var recentManualJournals = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.EntryType == JournalEntryType.Manual || e.EntryType == JournalEntryType.OpeningBalance)
            .OrderByDescending(e => e.CreatedAtUtc)
            .Take(take)
            .Select(e => new
            {
                e.Id,
                e.EntryNumber,
                e.Description,
                e.EntryDate,
                e.CreatedAtUtc,
                e.TotalDebit,
                e.Status
            })
            .ToListAsync(cancellationToken);
        combined.AddRange(recentManualJournals.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.JournalEntry,
            x.Id,
            x.EntryNumber ?? "—",
            x.Description,
            x.EntryDate,
            x.CreatedAtUtc,
            x.TotalDebit,
            x.Status.ToString())));

        var recentExpenses = await _dbContext.Expenses
            .AsNoTracking()
            .OrderByDescending(e => e.CreatedAtUtc)
            .Take(take)
            .Select(e => new
            {
                e.Id,
                e.ExpenseNumber,
                PartyName = e.Payee ?? e.Description,
                e.ExpenseDate,
                e.CreatedAtUtc,
                e.Amount,
                e.Status
            })
            .ToListAsync(cancellationToken);
        combined.AddRange(recentExpenses.Select(x => new DashboardRecentActivityItem(
            DashboardRecentActivityType.Expense,
            x.Id,
            x.ExpenseNumber,
            x.PartyName,
            x.ExpenseDate,
            x.CreatedAtUtc,
            x.Amount,
            x.Status.ToString())));

        return combined
            .OrderByDescending(item => item.OccurredAtUtc)
            .Take(take)
            .ToList();
    }
}
