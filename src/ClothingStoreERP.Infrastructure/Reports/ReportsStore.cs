using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Reports;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Catalog;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClothingStoreERP.Infrastructure.Reports;

internal sealed class ReportsStore : IReportsStore
{
    private readonly ApplicationDbContext _dbContext;

    public ReportsStore(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<ReportsResult<SalesReportResult>> GetSalesReportAsync(
        SalesReportCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var fromDate = criteria.FromDate;
            var toDate = criteria.ToDate;
            var warehouseFilter = criteria.WarehouseId is { } wid && wid != Guid.Empty ? (Guid?)wid : null;

            var warehouses = await _dbContext.Warehouses
                .AsNoTracking()
                .OrderByDescending(w => w.IsDefault)
                .ThenBy(w => w.Code)
                .Select(w => new ReportsWarehouseOption(w.Id, w.Code, w.Name))
                .ToListAsync(cancellationToken);

            var approvedInvoicesQuery = _dbContext.SalesInvoices
                .AsNoTracking()
                .Where(i => i.Status == SalesInvoiceStatus.Approved
                            && i.InvoiceDate >= fromDate
                            && i.InvoiceDate <= toDate);
            if (warehouseFilter.HasValue)
            {
                approvedInvoicesQuery = approvedInvoicesQuery.Where(i => i.WarehouseId == warehouseFilter.Value);
            }

            // 1. Approved Sales Invoices Summary
            var invoiceStats = await approvedInvoicesQuery
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Count = g.Count(),
                    GrossSales = g.Sum(x => x.Subtotal),
                    Discounts = g.Sum(x => x.DiscountAmount),
                    NetInvoices = g.Sum(x => x.FinalTotal)
                })
                .FirstOrDefaultAsync(cancellationToken);

            var invoiceCount = invoiceStats?.Count ?? 0;
            var grossSales = MoneyValidation.Round2(invoiceStats?.GrossSales ?? 0m);
            var salesDiscounts = MoneyValidation.Round2(invoiceStats?.Discounts ?? 0m);
            var netInvoices = MoneyValidation.Round2(invoiceStats?.NetInvoices ?? 0m);

            var approvedReturnsQuery = _dbContext.SalesReturns
                .AsNoTracking()
                .Where(r => r.Status == SalesReturnStatus.Approved
                            && r.ReturnDate >= fromDate
                            && r.ReturnDate <= toDate);
            if (warehouseFilter.HasValue)
            {
                approvedReturnsQuery = approvedReturnsQuery.Where(r => r.WarehouseId == warehouseFilter.Value);
            }

            // 2. Approved Sales Returns Summary
            var returnStats = await approvedReturnsQuery
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Count = g.Count(),
                    TotalReturns = g.Sum(x => x.TotalReturnAmount)
                })
                .FirstOrDefaultAsync(cancellationToken);

            var returnCount = returnStats?.Count ?? 0;
            var salesReturns = MoneyValidation.Round2(returnStats?.TotalReturns ?? 0m);
            var netSales = MoneyValidation.Round2(netInvoices - salesReturns);
            var averageOrderValue = invoiceCount > 0
                ? MoneyValidation.Round2(netInvoices / invoiceCount)
                : 0m;

            var activePaymentsQuery = _dbContext.SalesPayments
                .AsNoTracking()
                .Where(p => p.Status == SalesPaymentStatus.Active
                            && p.PaymentDate >= fromDate
                            && p.PaymentDate <= toDate);
            if (warehouseFilter.HasValue)
            {
                var whInvoiceIds = _dbContext.SalesInvoices
                    .AsNoTracking()
                    .Where(i => i.WarehouseId == warehouseFilter.Value)
                    .Select(i => i.Id);
                activePaymentsQuery = activePaymentsQuery.Where(p => whInvoiceIds.Contains(p.SalesInvoiceId));
            }

            // 3. Payment Method Breakdown (Active Sales Payments)
            var paymentMethodRowsRaw = await _dbContext.SalesPaymentMethodLines
                .AsNoTracking()
                .Join(
                    activePaymentsQuery,
                    line => line.SalesPaymentId,
                    payment => payment.Id,
                    (line, _) => new { line.PaymentMethod, line.Amount, line.SalesPaymentId })
                .GroupBy(x => x.PaymentMethod)
                .Select(g => new
                {
                    Method = g.Key,
                    Count = g.Select(x => x.SalesPaymentId).Distinct().Count(),
                    Total = g.Sum(x => x.Amount)
                })
                .OrderByDescending(x => x.Total)
                .ToListAsync(cancellationToken);

            var paymentMethods = paymentMethodRowsRaw
                .Select(x => new SalesReportPaymentMethodRow(x.Method, x.Count, MoneyValidation.Round2(x.Total)))
                .ToList();

            var totalCollections = MoneyValidation.Round2(paymentMethods.Sum(p => p.TotalAmount));

            // 4. Top Products / Variants Sold (from Approved Sales Invoices)
            var productRowsRaw = await _dbContext.SalesInvoiceLines
                .AsNoTracking()
                .Join(
                    approvedInvoicesQuery,
                    line => line.SalesInvoiceId,
                    invoice => invoice.Id,
                    (line, _) => line)
                .GroupBy(l => new
                {
                    l.ProductId,
                    l.ProductVariantId,
                    l.ProductNameSnapshot,
                    l.SkuSnapshot
                })
                .Select(g => new
                {
                    g.Key.ProductId,
                    g.Key.ProductVariantId,
                    ProductName = g.Key.ProductNameSnapshot,
                    Sku = g.Key.SkuSnapshot,
                    Qty = g.Sum(x => x.BaseQuantity),
                    GrossRevenue = g.Sum(x => x.GrossLineTotal),
                    Discounts = g.Sum(x => x.LineDiscountAmount),
                    NetRevenue = g.Sum(x => x.NetLineTotal),
                    CogsTotal = g.Sum(x => x.CogsAmount ?? 0m)
                })
                .OrderByDescending(x => x.NetRevenue)
                .ToListAsync(cancellationToken);

            var grossCogs = productRowsRaw.Sum(x => x.CogsTotal);
            var reversedCogs = await _dbContext.SalesReturnLines
                .AsNoTracking()
                .Join(
                    approvedReturnsQuery,
                    line => line.SalesReturnId,
                    ret => ret.Id,
                    (line, _) => line.ReversedCogsAmount ?? 0m)
                .SumAsync(cancellationToken);

            var totalCogs = MoneyValidation.Round2(grossCogs - reversedCogs);
            var estimatedGrossProfit = MoneyValidation.Round2(netSales - totalCogs);

            var topProductRowsRaw = productRowsRaw.Take(criteria.TopProductsLimit).ToList();
            var topUnitNames = await LoadBaseUnitNamesAsync(topProductRowsRaw.Select(x => x.ProductVariantId), cancellationToken);

            var topProducts = topProductRowsRaw
                .Select(x =>
                {
                    var net = MoneyValidation.Round2(x.NetRevenue);
                    var cogs = MoneyValidation.Round2(x.CogsTotal);
                    return new SalesReportProductRow(
                        x.ProductId,
                        x.ProductVariantId,
                        x.ProductName,
                        x.Sku,
                        x.Qty,
                        MoneyValidation.Round2(x.GrossRevenue),
                        MoneyValidation.Round2(x.Discounts),
                        net,
                        cogs,
                        MoneyValidation.Round2(net - cogs),
                        topUnitNames.GetValueOrDefault(x.ProductVariantId));
                })
                .ToList();

            var result = new SalesReportResult(
                fromDate,
                toDate,
                grossSales,
                salesDiscounts,
                salesReturns,
                netSales,
                invoiceCount,
                returnCount,
                averageOrderValue,
                totalCollections,
                totalCogs,
                estimatedGrossProfit,
                paymentMethods,
                topProducts,
                warehouses,
                warehouseFilter);

            return ReportsResult<SalesReportResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return ReportsResult<SalesReportResult>.Cancelled();
        }
    }

    public async Task<ReportsResult<InventoryReportResult>> GetInventoryReportAsync(
        InventoryReportCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
            var categoryPaths = CategoryHierarchy.BuildPathLookup(categoryNodes);
            var categories = CategoryHierarchy.OrderHierarchically(
                    categoryNodes,
                    c => c.Id,
                    c => c.Name,
                    c => c.ParentId)
                .Select(c => new InventoryReportCategoryOption(
                    c.Id,
                    c.Name,
                    c.ParentId,
                    categoryPaths.GetValueOrDefault(c.Id, c.Name)))
                .ToList();

            var warehouseFilter = criteria.WarehouseId is { } wid && wid != Guid.Empty ? (Guid?)wid : null;

            var warehouses = await _dbContext.Warehouses
                .AsNoTracking()
                .OrderByDescending(w => w.IsDefault)
                .ThenBy(w => w.Code)
                .Select(w => new ReportsWarehouseOption(w.Id, w.Code, w.Name))
                .ToListAsync(cancellationToken);

            var balancesSource = _dbContext.StockBalances.AsNoTracking();
            if (warehouseFilter.HasValue)
            {
                balancesSource = balancesSource.Where(b => b.WarehouseId == warehouseFilter.Value);
            }

            var balances = await balancesSource
                .GroupBy(b => b.ProductVariantId)
                .Select(g => new
                {
                    ProductVariantId = g.Key,
                    Qty = g.Sum(x => x.QuantityOnHand),
                    Value = g.Sum(x => x.RemainingValue)
                })
                .ToDictionaryAsync(x => x.ProductVariantId, cancellationToken);

            var nonZeroBalanceVariantIds = balances
                .Where(kvp => kvp.Value.Qty > 0m || kvp.Value.Value > 0m)
                .Select(kvp => kvp.Key)
                .ToList();

            var variantsQuery = _dbContext.ProductVariants
                .AsNoTracking()
                .Where(v => v.Product != null
                            && ((v.IsActive && v.Product.IsActive)
                                || nonZeroBalanceVariantIds.Contains(v.Id)));

            if (criteria.CategoryId.HasValue && criteria.CategoryId.Value != Guid.Empty)
            {
                var expandedCategoryIds = CategoryHierarchy.ExpandWithDescendants(categoryNodes, [criteria.CategoryId.Value]);
                variantsQuery = variantsQuery.Where(v => expandedCategoryIds.Contains(v.Product!.Category.Id));
            }

            if (!string.IsNullOrWhiteSpace(criteria.SearchQuery))
            {
                var term = criteria.SearchQuery.Trim();
                variantsQuery = variantsQuery.Where(v =>
                    v.Sku.Contains(term)
                    || (v.Barcode != null && v.Barcode.Contains(term))
                    || v.Product!.Name.Contains(term));
            }

            var variants = await variantsQuery
                .Select(v => new
                {
                    ProductId = v.Product!.Id,
                    ProductVariantId = v.Id,
                    ProductName = v.Product.Name,
                    CategoryId = v.Product.Category.Id,
                    CategoryName = v.Product.Category.Name,
                    v.Sku,
                    v.Size,
                    v.Color,
                    v.SellingPrice
                })
                .OrderBy(x => x.ProductName)
                .ThenBy(x => x.Sku)
                .ToListAsync(cancellationToken);

            var baseUnitNames = await LoadBaseUnitNamesAsync(variants.Select(v => v.ProductVariantId), cancellationToken);
            var threshold = criteria.LowStockThreshold;
            var allRows = new List<InventoryReportRow>(variants.Count);

            foreach (var v in variants)
            {
                var hasBalance = balances.TryGetValue(v.ProductVariantId, out var bal);
                var qty = hasBalance ? bal!.Qty : 0m;
                var totalValue = hasBalance ? MoneyValidation.Round2(bal!.Value) : 0m;
                var avgCost = qty > 0m ? MoneyValidation.Round2(totalValue / qty) : 0m;
                var isOutOfStock = qty <= 0m;
                var isLowStock = qty > 0m && qty <= threshold;

                allRows.Add(new InventoryReportRow(
                    v.ProductId,
                    v.ProductVariantId,
                    v.ProductName,
                    v.Sku,
                    v.CategoryName,
                    v.Size,
                    v.Color,
                    qty,
                    avgCost,
                    totalValue,
                    MoneyValidation.Round2(v.SellingPrice),
                    isOutOfStock,
                    isLowStock,
                    baseUnitNames.GetValueOrDefault(v.ProductVariantId),
                    categoryPaths.GetValueOrDefault(v.CategoryId, v.CategoryName)));
            }

            var totalVariants = allRows.Count;
            var totalUnitsOnHand = allRows.Sum(r => r.QuantityOnHand);
            var totalInventoryValue = MoneyValidation.Round2(allRows.Sum(r => r.TotalValue));
            var outOfStockCount = allRows.Count(r => r.IsOutOfStock);
            var lowStockCount = allRows.Count(r => r.IsLowStock);

            var filteredRows = criteria.StockFilter switch
            {
                InventoryStockFilter.OutOfStock => allRows.Where(r => r.IsOutOfStock).ToList(),
                InventoryStockFilter.LowStock => allRows.Where(r => r.IsLowStock).ToList(),
                InventoryStockFilter.InStock => allRows.Where(r => !r.IsOutOfStock && !r.IsLowStock).ToList(),
                _ => allRows
            };

            return ReportsResult<InventoryReportResult>.Success(
                new InventoryReportResult(
                    threshold,
                    totalVariants,
                    totalUnitsOnHand,
                    totalInventoryValue,
                    outOfStockCount,
                    lowStockCount,
                    categories,
                    filteredRows,
                    warehouses,
                    warehouseFilter));
        }
        catch (OperationCanceledException)
        {
            return ReportsResult<InventoryReportResult>.Cancelled();
        }
    }

    public async Task<ReportsResult<PartyBalancesResult>> GetPartyBalancesAsync(
        PartyBalancesCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // --- Customers (matches DashboardStore / AccountingStore reconciliation formulas) ---
            var customersList = await _dbContext.Customers
                .AsNoTracking()
                .Select(c => new { c.Id, c.Name, c.Phone })
                .OrderBy(c => c.Name)
                .ToListAsync(cancellationToken);

            var arInvByCustomer = await _dbContext.SalesInvoices
                .AsNoTracking()
                .Where(i => i.Status == SalesInvoiceStatus.Approved && i.CustomerId.HasValue)
                .GroupBy(i => i.CustomerId!.Value)
                .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.FinalTotal) })
                .ToListAsync(cancellationToken);

            var arPayByCustomer = await _dbContext.SalesPayments
                .AsNoTracking()
                .Where(p => p.Status == SalesPaymentStatus.Active && p.CustomerId.HasValue)
                .GroupBy(p => p.CustomerId!.Value)
                .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.TotalAmount) })
                .ToListAsync(cancellationToken);

            var arRetByCustomer = await _dbContext.SalesReturns
                .AsNoTracking()
                .Where(r => r.Status == SalesReturnStatus.Approved && r.CustomerId.HasValue)
                .GroupBy(r => r.CustomerId!.Value)
                .Select(g => new { CustomerId = g.Key, Total = g.Sum(x => x.BalanceReductionAmount) })
                .ToListAsync(cancellationToken);

            var exchangeCandidates = await _dbContext.SalesInvoices
                .AsNoTracking()
                .Where(i => i.Status == SalesInvoiceStatus.Approved
                            && i.ExchangeForReturnId.HasValue
                            && i.CustomerId.HasValue)
                .Select(i => new
                {
                    i.Id,
                    CustomerId = i.CustomerId!.Value,
                    ExchangeForReturnId = i.ExchangeForReturnId!.Value,
                    i.FinalTotal
                })
                .ToListAsync(cancellationToken);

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

                foreach (var group in exchangeCandidates.GroupBy(c => c.CustomerId))
                {
                    var offset = AccountingStore.ComputeVerifiedExchangeOffsetTotal(
                        group.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                        returnTupleList);
                    if (offset != 0m)
                    {
                        exchangeOffsetByCustomer[group.Key] = offset;
                    }
                }
            }

            var customerBalances = new Dictionary<Guid, decimal>();
            foreach (var row in arInvByCustomer)
            {
                customerBalances[row.CustomerId] = customerBalances.GetValueOrDefault(row.CustomerId) + row.Total;
            }
            foreach (var row in arPayByCustomer)
            {
                customerBalances[row.CustomerId] = customerBalances.GetValueOrDefault(row.CustomerId) - row.Total;
            }
            foreach (var row in arRetByCustomer)
            {
                customerBalances[row.CustomerId] = customerBalances.GetValueOrDefault(row.CustomerId) - row.Total;
            }
            foreach (var kvp in exchangeOffsetByCustomer)
            {
                customerBalances[kvp.Key] = customerBalances.GetValueOrDefault(kvp.Key) - kvp.Value;
            }

            var customerCreditsRaw = await _dbContext.CustomerCreditEntries
                .AsNoTracking()
                .GroupBy(e => new { e.CustomerId, e.Direction })
                .Select(g => new { g.Key.CustomerId, g.Key.Direction, Total = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken);

            var customerCredits = new Dictionary<Guid, decimal>();
            foreach (var row in customerCreditsRaw)
            {
                var delta = row.Direction == CustomerCreditDirection.Credit ? row.Total : -row.Total;
                customerCredits[row.CustomerId] = customerCredits.GetValueOrDefault(row.CustomerId) + delta;
            }

            var customerRows = customersList
                .Select(c => new CustomerBalanceRow(
                    c.Id,
                    c.Name,
                    c.Phone,
                    MoneyValidation.Round2(customerBalances.GetValueOrDefault(c.Id)),
                    MoneyValidation.Round2(customerCredits.GetValueOrDefault(c.Id))))
                .Where(r => criteria.IncludeZeroBalances || r.ReceivableBalance != 0m || r.CreditBalance != 0m)
                .OrderByDescending(r => r.ReceivableBalance)
                .ThenByDescending(r => r.CreditBalance)
                .ThenBy(r => r.Name)
                .ToList();

            // --- Suppliers ---
            var suppliersList = await _dbContext.Suppliers
                .AsNoTracking()
                .Select(s => new { s.Id, s.Name, s.Phone })
                .OrderBy(s => s.Name)
                .ToListAsync(cancellationToken);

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

            var supplierBalances = new Dictionary<Guid, decimal>();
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

            var supplierCreditsRaw = await _dbContext.SupplierCreditEntries
                .AsNoTracking()
                .GroupBy(c => new { c.SupplierId, c.Direction })
                .Select(g => new { g.Key.SupplierId, g.Key.Direction, Total = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken);

            var supplierCredits = new Dictionary<Guid, decimal>();
            foreach (var row in supplierCreditsRaw)
            {
                var delta = row.Direction == SupplierCreditDirection.Credit ? row.Total : -row.Total;
                supplierCredits[row.SupplierId] = supplierCredits.GetValueOrDefault(row.SupplierId) + delta;
            }

            var supplierRows = suppliersList
                .Select(s => new SupplierBalanceRow(
                    s.Id,
                    s.Name,
                    s.Phone,
                    MoneyValidation.Round2(supplierBalances.GetValueOrDefault(s.Id)),
                    MoneyValidation.Round2(supplierCredits.GetValueOrDefault(s.Id))))
                .Where(r => criteria.IncludeZeroBalances || r.PayableBalance != 0m || r.CreditBalance != 0m)
                .OrderByDescending(r => r.PayableBalance)
                .ThenByDescending(r => r.CreditBalance)
                .ThenBy(r => r.Name)
                .ToList();

            var result = new PartyBalancesResult(
                MoneyValidation.Round2(customerRows.Sum(r => r.ReceivableBalance)),
                MoneyValidation.Round2(customerRows.Sum(r => r.CreditBalance)),
                MoneyValidation.Round2(supplierRows.Sum(r => r.PayableBalance)),
                MoneyValidation.Round2(supplierRows.Sum(r => r.CreditBalance)),
                customerRows,
                supplierRows);

            return ReportsResult<PartyBalancesResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return ReportsResult<PartyBalancesResult>.Cancelled();
        }
    }

    private async Task<Dictionary<Guid, string>> LoadBaseUnitNamesAsync(
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await (
            from vu in _dbContext.ProductVariantUnits.AsNoTracking()
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
            where ids.Contains(vu.ProductVariantId) && vu.IsBaseUnit
            select new { vu.ProductVariantId, u.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.ProductVariantId)
            .ToDictionary(g => g.Key, g => g.First().Name);
    }
}
