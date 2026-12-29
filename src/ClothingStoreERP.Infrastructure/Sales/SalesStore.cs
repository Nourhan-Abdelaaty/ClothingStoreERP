using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Sales;

internal sealed class SalesStore : ISalesStore
{
    private const int AppLockTimeoutMs = 30000;

    private readonly ApplicationDbContext _dbContext;
    private readonly IAccountingPostingEngine _postingEngine;
    private readonly ILogger<SalesStore> _logger;

    public SalesStore(
        ApplicationDbContext dbContext,
        IAccountingPostingEngine postingEngine,
        ILogger<SalesStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _postingEngine = postingEngine;
        _logger = logger;
    }

    // --- Variant Lookup (POS) ---

    public async Task<SalesResult<VariantLookupResult>> LookupVariantAsync(
        string query,
        Guid? requestedWarehouseId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var (warehouseId, whError) = await ResolveActiveWarehouseIdAsync(requestedWarehouseId, cancellationToken);
            if (!warehouseId.HasValue)
            {
                return SalesResult<VariantLookupResult>.Failure(whError!);
            }

            var trimmed = query.Trim();
            var normalizedSku = trimmed.ToUpperInvariant();
            var activeWarehouseId = warehouseId.Value;

            // 1. Check unit-level barcode first (returns variant + matched unit + unit selling price).
            var unitMatch = await (
                from vu in _dbContext.ProductVariantUnits.AsNoTracking()
                join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
                join variant in _dbContext.ProductVariants.AsNoTracking() on vu.ProductVariantId equals variant.Id
                join balance in _dbContext.StockBalances.AsNoTracking()
                    .Where(b => b.WarehouseId == activeWarehouseId)
                    on variant.Id equals balance.ProductVariantId into balances
                from balance in balances.DefaultIfEmpty()
                where vu.IsActive && u.IsActive && vu.Barcode == trimmed
                select new
                {
                    ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                    ProductVariantId = variant.Id,
                    ProductName = variant.Product!.Name,
                    variant.Sku,
                    Barcode = vu.Barcode,
                    variant.Size,
                    variant.Color,
                    SellingPrice = vu.SellingPrice,
                    QuantityOnHand = balance != null ? balance.QuantityOnHand : 0m,
                    IsActive = variant.Product.IsActive && variant.IsActive,
                    vu.UnitOfMeasureId,
                    UnitName = u.Name,
                    vu.ConversionFactor,
                    u.AllowFractions
                })
                .FirstOrDefaultAsync(cancellationToken);

            VariantLookupResult? row = null;
            if (unitMatch is not null)
            {
                var availableUnits = await LoadAvailableVariantUnitsAsync(unitMatch.ProductVariantId, cancellationToken);
                row = new VariantLookupResult(
                    unitMatch.ProductId,
                    unitMatch.ProductVariantId,
                    unitMatch.ProductName,
                    unitMatch.Sku,
                    unitMatch.Barcode,
                    unitMatch.Size,
                    unitMatch.Color,
                    unitMatch.SellingPrice,
                    unitMatch.QuantityOnHand,
                    unitMatch.IsActive,
                    unitMatch.UnitOfMeasureId,
                    unitMatch.UnitName,
                    unitMatch.ConversionFactor,
                    unitMatch.AllowFractions,
                    availableUnits);
            }
            else
            {
                var baseRow = await (
                    from variant in _dbContext.ProductVariants.AsNoTracking()
                    join balance in _dbContext.StockBalances.AsNoTracking()
                        .Where(b => b.WarehouseId == activeWarehouseId)
                        on variant.Id equals balance.ProductVariantId into balances
                    from balance in balances.DefaultIfEmpty()
                    where variant.Barcode == trimmed
                        || EF.Property<string>(variant, CatalogModelConstants.NormalizedSkuColumn) == normalizedSku
                    select new
                    {
                        ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                        ProductVariantId = variant.Id,
                        ProductName = variant.Product!.Name,
                        variant.Sku,
                        variant.Barcode,
                        variant.Size,
                        variant.Color,
                        variant.SellingPrice,
                        QuantityOnHand = balance != null ? balance.QuantityOnHand : 0m,
                        IsActive = variant.Product.IsActive && variant.IsActive
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (baseRow is not null)
                {
                    var availableUnits = await LoadAvailableVariantUnitsAsync(baseRow.ProductVariantId, cancellationToken);
                    var defaultUnit = availableUnits.FirstOrDefault(u => u.IsDefaultSalesUnit)
                        ?? availableUnits.FirstOrDefault(u => u.IsBaseUnit);

                    row = new VariantLookupResult(
                        baseRow.ProductId,
                        baseRow.ProductVariantId,
                        baseRow.ProductName,
                        baseRow.Sku,
                        baseRow.Barcode,
                        baseRow.Size,
                        baseRow.Color,
                        defaultUnit?.SellingPrice ?? baseRow.SellingPrice,
                        baseRow.QuantityOnHand,
                        baseRow.IsActive,
                        defaultUnit?.UnitOfMeasureId,
                        defaultUnit?.UnitName,
                        defaultUnit?.ConversionFactor ?? 1m,
                        defaultUnit?.AllowFractions ?? true,
                        availableUnits);
                }
            }

            return row is null
                ? SalesResult<VariantLookupResult>.NotFound("VariantNotFound", nameof(query))
                : SalesResult<VariantLookupResult>.Success(row);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<VariantLookupResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("LookupVariant", ex);
            return SalesResult<VariantLookupResult>.Failure("SalesPersistenceFailure");
        }
    }

    // --- Customers ---

    public async Task<SalesResult<PagedResult<CustomerResult>>> SearchCustomersAsync(
        CustomerSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.Customers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(criteria.Name))
            {
                var nameFilter = criteria.Name.Trim();
                query = query.Where(c => c.Name.Contains(nameFilter));
            }

            if (criteria.IsActive.HasValue)
            {
                query = query.Where(c => c.IsActive == criteria.IsActive.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var customers = await query
                .OrderBy(c => c.Name)
                .Skip(skip)
                .Take(criteria.PageSize)
                .ToListAsync(cancellationToken);

            var customerIds = customers.Select(c => c.Id).ToList();
            var summaries = await ComputeCustomerDebtAndCreditMapAsync(customerIds, cancellationToken);

            var items = customers.Select(c =>
            {
                summaries.TryGetValue(c.Id, out var s);
                return new CustomerResult(
                    c.Id,
                    c.Name,
                    c.Phone,
                    c.Email,
                    c.Address,
                    c.Notes,
                    c.CreditLimit,
                    s.Outstanding,
                    c.CalculateAvailableCredit(s.Outstanding),
                    s.CreditBalance,
                    c.IsActive,
                    c.CreatedAtUtc,
                    c.CreatedByUserId,
                    c.UpdatedAtUtc,
                    c.UpdatedByUserId);
            }).ToList();

            return SalesResult<PagedResult<CustomerResult>>.Success(
                new PagedResult<CustomerResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<CustomerResult>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchCustomers", ex);
            return SalesResult<PagedResult<CustomerResult>>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<CustomerResult>> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _dbContext.Customers
                .AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken);

            if (customer is null)
            {
                return SalesResult<CustomerResult>.NotFound("CustomerNotFound");
            }

            var outstanding = await ComputeCustomerOutstandingAsync(customerId, cancellationToken);
            var creditBalance = await ComputeCustomerCreditBalanceAsync(customerId, cancellationToken);

            return SalesResult<CustomerResult>.Success(new CustomerResult(
                customer.Id,
                customer.Name,
                customer.Phone,
                customer.Email,
                customer.Address,
                customer.Notes,
                customer.CreditLimit,
                outstanding,
                customer.CalculateAvailableCredit(outstanding),
                creditBalance,
                customer.IsActive,
                customer.CreatedAtUtc,
                customer.CreatedByUserId,
                customer.UpdatedAtUtc,
                customer.UpdatedByUserId));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<CustomerResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetCustomer", ex);
            return SalesResult<CustomerResult>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<Guid>> CreateCustomerAsync(
        CreateCustomerInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var comparisonKey = input.Name.Trim().ToUpperInvariant();
            var exists = await _dbContext.Customers
                .AsNoTracking()
                .AnyAsync(c => EF.Property<string>(c, SalesModelConstants.NormalizedNameColumn) == comparisonKey, cancellationToken);
            if (exists)
            {
                return SalesResult<Guid>.Conflict("DuplicateCustomerName", nameof(input.Name));
            }

            var customer = Customer.Create(
                input.Name,
                timestampUtc,
                performedByUserId,
                input.CreditLimit,
                input.Phone,
                input.Email,
                input.Address,
                input.Notes);

            _dbContext.Customers.Add(customer);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return SalesResult<Guid>.Success(customer.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult<Guid>.Cancelled();
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure<Guid>("CreateCustomer", ex);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CreateCustomer", ex);
            return SalesResult<Guid>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult> UpdateCustomerAsync(
        UpdateCustomerInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _dbContext.Customers
                .SingleOrDefaultAsync(c => c.Id == input.CustomerId, cancellationToken);
            if (customer is null)
            {
                return SalesResult.NotFound("CustomerNotFound");
            }

            var comparisonKey = input.Name.Trim().ToUpperInvariant();
            var duplicate = await _dbContext.Customers
                .AsNoTracking()
                .AnyAsync(
                    c => c.Id != input.CustomerId
                        && EF.Property<string>(c, SalesModelConstants.NormalizedNameColumn) == comparisonKey,
                    cancellationToken);
            if (duplicate)
            {
                return SalesResult.Conflict("DuplicateCustomerName", nameof(input.Name));
            }

            customer.UpdateDetails(input.Name, timestampUtc, performedByUserId, input.Phone, input.Email, input.Address, input.Notes);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return SalesResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult.Conflict("ConcurrencyConflict");
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure("UpdateCustomer", ex);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("UpdateCustomer", ex);
            return SalesResult.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult> UpdateCustomerCreditLimitAsync(
        UpdateCustomerCreditLimitInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("UpdateCustomerCreditLimit", cancellationToken);
        if (transaction is null)
        {
            return SalesResult.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var lockResult = await AcquireCustomerLockAsync(transaction, input.CustomerId, cancellationToken);
                if (lockResult.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return lockResult;
                }

                var customer = await _dbContext.Customers
                    .SingleOrDefaultAsync(c => c.Id == input.CustomerId, cancellationToken);
                if (customer is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("CustomerNotFound");
                }

                customer.ChangeCreditLimit(input.NewCreditLimit, timestampUtc, performedByUserId);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return SalesResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("ConcurrencyConflict");
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("UpdateCustomerCreditLimit", ex);
                return SalesResult.Failure("SalesPersistenceFailure");
            }
        }
    }

    public async Task<SalesResult> SetCustomerActiveAsync(
        Guid customerId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _dbContext.Customers
                .SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken);
            if (customer is null)
            {
                return SalesResult.NotFound("CustomerNotFound");
            }

            if (isActive)
            {
                customer.Activate(timestampUtc, performedByUserId);
            }
            else
            {
                customer.Deactivate(timestampUtc, performedByUserId);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return SalesResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult.Conflict("ConcurrencyConflict");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("SetCustomerActive", ex);
            return SalesResult.Failure("SalesPersistenceFailure");
        }
    }

    // --- Sales Invoices & POS ---

    public async Task<SalesResult<PagedResult<SalesInvoiceSummaryResult>>> SearchInvoicesAsync(
        SalesInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.SalesInvoices.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(criteria.InvoiceNumber))
            {
                var numberFilter = criteria.InvoiceNumber.Trim();
                query = query.Where(i => i.InvoiceNumber.Contains(numberFilter));
            }

            if (!string.IsNullOrWhiteSpace(criteria.CustomerName))
            {
                var customerFilter = criteria.CustomerName.Trim();
                var matchingCustomerIds = _dbContext.Customers.AsNoTracking()
                    .Where(c => c.Name.Contains(customerFilter))
                    .Select(c => c.Id);
                query = query.Where(i => i.CustomerId.HasValue && matchingCustomerIds.Contains(i.CustomerId.Value));
            }

            if (criteria.FromDate.HasValue)
            {
                query = query.Where(i => i.InvoiceDate >= criteria.FromDate.Value);
            }

            if (criteria.ToDate.HasValue)
            {
                query = query.Where(i => i.InvoiceDate <= criteria.ToDate.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(i => i.Status == criteria.Status.Value);
            }

            if (criteria.WarehouseId.HasValue && criteria.WarehouseId.Value != Guid.Empty)
            {
                var filterWhId = criteria.WarehouseId.Value;
                query = query.Where(i => i.WarehouseId == filterWhId);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var invoices = await query
                .Include(i => i.Lines)
                .OrderByDescending(i => i.InvoiceDate)
                .ThenByDescending(i => i.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .ToListAsync(cancellationToken);

            var invoiceIds = invoices.Select(i => i.Id).ToList();
            var customerIds = invoices.Where(i => i.CustomerId.HasValue).Select(i => i.CustomerId!.Value).Distinct().ToList();
            var warehouseIds = invoices.Select(i => i.WarehouseId).Distinct().ToList();

            var customerNames = await _dbContext.Customers.AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

            var warehouseMap = await _dbContext.Warehouses.AsNoTracking()
                .Where(w => warehouseIds.Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => (w.Code, w.Name), cancellationToken);

            var paidByInvoice = await _dbContext.SalesPayments.AsNoTracking()
                .Where(p => invoiceIds.Contains(p.SalesInvoiceId) && p.Status == SalesPaymentStatus.Active)
                .GroupBy(p => p.SalesInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.TotalAmount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var returnedByInvoice = await _dbContext.SalesReturns.AsNoTracking()
                .Where(r => invoiceIds.Contains(r.SalesInvoiceId) && r.Status == SalesReturnStatus.Approved)
                .GroupBy(r => r.SalesInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(r => r.BalanceReductionAmount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
                invoices.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                cancellationToken);

            var items = invoices.Select(i =>
            {
                var paid = paidByInvoice.GetValueOrDefault(i.Id, 0m);
                var returned = returnedByInvoice.GetValueOrDefault(i.Id, 0m);
                var exchangeOffset = exchangeOffsets.GetValueOrDefault(i.Id, 0m);
                var balance = i.CalculateBalance(returned, paid, exchangeOffsetApplied: exchangeOffset);
                var state = ResolvePaymentState(balance.NetPayable, balance.RemainingBalance, paid);
                var customerName = i.CustomerId.HasValue ? customerNames.GetValueOrDefault(i.CustomerId.Value) : null;

                return new SalesInvoiceSummaryResult(
                    i.Id,
                    i.InvoiceNumber,
                    i.CustomerId,
                    customerName,
                    i.SaleType,
                    i.InvoiceDate,
                    i.Status,
                    i.Subtotal,
                    i.DiscountAmount,
                    i.FinalTotal,
                    returned,
                    paid,
                    balance.RemainingBalance,
                    state,
                    i.Currency,
                    i.Lines.Count,
                    i.CreatedAtUtc,
                    i.ApprovedAtUtc,
                    i.WarehouseId,
                    warehouseMap.TryGetValue(i.WarehouseId, out var wh) ? wh.Code : null,
                    warehouseMap.TryGetValue(i.WarehouseId, out var wh2) ? wh2.Name : null);
            }).ToList();

            return SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Success(
                new PagedResult<SalesInvoiceSummaryResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchInvoices", ex);
            return SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<SalesInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _dbContext.SalesInvoices.AsNoTracking()
                .Include(i => i.Lines)
                .SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
            if (invoice is null)
            {
                return SalesResult<SalesInvoiceDetailResult>.NotFound("InvoiceNotFound");
            }

            string? customerName = null;
            if (invoice.CustomerId.HasValue)
            {
                customerName = await _dbContext.Customers.AsNoTracking()
                    .Where(c => c.Id == invoice.CustomerId.Value)
                    .Select(c => c.Name)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var invoiceWarehouse = await _dbContext.Warehouses.AsNoTracking()
                .Where(w => w.Id == invoice.WarehouseId)
                .Select(w => new { w.Code, w.Name })
                .SingleOrDefaultAsync(cancellationToken);

            var payments = await _dbContext.SalesPayments.AsNoTracking()
                .Include(p => p.MethodLines)
                .Where(p => p.SalesInvoiceId == invoiceId)
                .OrderBy(p => p.PaymentDate)
                .ThenBy(p => p.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            var returns = await _dbContext.SalesReturns.AsNoTracking()
                .Include(r => r.Lines)
                .Where(r => r.SalesInvoiceId == invoiceId)
                .OrderBy(r => r.ReturnDate)
                .ThenBy(r => r.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            var returnedQtyByLine = returns
                .Where(r => r.Status == SalesReturnStatus.Approved)
                .SelectMany(r => r.Lines)
                .GroupBy(l => l.SalesInvoiceLineId)
                .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

            var totalActivePaid = payments.Where(p => p.Status == SalesPaymentStatus.Active).Sum(p => p.TotalAmount);
            var totalReturnedReduction = returns.Where(r => r.Status == SalesReturnStatus.Approved).Sum(r => r.BalanceReductionAmount);
            var totalCashRefunded = returns.Where(r => r.Status == SalesReturnStatus.Approved).Sum(r => r.CashRefundAmount);
            var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
                [(invoice.Id, invoice.ExchangeForReturnId, invoice.FinalTotal)],
                cancellationToken);
            var exchangeOffset = exchangeOffsets.GetValueOrDefault(invoice.Id, 0m);
            var balance = invoice.CalculateBalance(totalReturnedReduction, totalActivePaid, totalCashRefunded, exchangeOffset);
            var state = ResolvePaymentState(balance.NetPayable, balance.RemainingBalance, totalActivePaid);

            var lineResults = invoice.Lines.Select(l =>
            {
                var alreadyReturned = returnedQtyByLine.GetValueOrDefault(l.Id, 0m);
                return new SalesInvoiceLineResult(
                    l.Id,
                    l.ProductId,
                    l.ProductVariantId,
                    l.SkuSnapshot,
                    l.ProductNameSnapshot,
                    l.Quantity,
                    alreadyReturned,
                    Math.Max(0m, l.Quantity - alreadyReturned),
                    l.UnitPrice,
                    l.GrossLineTotal,
                    l.LineDiscountType,
                    l.LineDiscountValue,
                    l.LineDiscountAmount,
                    l.NetLineTotal,
                    invoice.GetEffectiveNetLineTotal(l.Id),
                    l.UnitOfMeasureId,
                    l.UnitNameSnapshot,
                    l.ConversionFactorSnapshot,
                    l.BaseQuantity);
            }).ToList();

            var paymentResults = payments.Select(p => new SalesPaymentResult(
                p.Id,
                p.PaymentNumber,
                p.SalesInvoiceId,
                invoice.InvoiceNumber,
                p.CustomerId,
                customerName,
                p.TotalAmount,
                p.Currency,
                p.PaymentDate,
                p.Status,
                p.Notes,
                p.CreatedAtUtc,
                p.CreatedByUserId,
                p.VoidedAtUtc,
                p.VoidedByUserId,
                p.VoidReason,
                p.MethodLines.Select(m => new SalesPaymentMethodLineResult(m.Id, m.PaymentMethod, m.Amount, m.ReferenceNumber)).ToList())).ToList();

            var returnResults = returns.Select(r => new SalesReturnSummaryResult(
                r.Id,
                r.ReturnNumber,
                r.SalesInvoiceId,
                invoice.InvoiceNumber,
                r.CustomerId,
                customerName,
                r.ExchangeSalesInvoiceId,
                r.ReturnDate,
                r.ReturnType,
                r.Status,
                r.TotalReturnAmount,
                r.CashRefundAmount,
                r.CustomerCreditAmount,
                r.BalanceReductionAmount,
                r.CreatedAtUtc,
                r.ApprovedAtUtc)).ToList();

            return SalesResult<SalesInvoiceDetailResult>.Success(new SalesInvoiceDetailResult(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.CustomerId,
                customerName,
                invoice.SaleType,
                invoice.InvoiceDate,
                invoice.Status,
                invoice.DiscountType,
                invoice.DiscountValue,
                invoice.Subtotal,
                invoice.LineDiscountTotal,
                invoice.InvoiceDiscountAmount,
                invoice.DiscountAmount,
                invoice.FinalTotal,
                totalReturnedReduction,
                totalActivePaid,
                totalCashRefunded,
                balance.NetPayable,
                balance.RemainingBalance,
                balance.RefundablePaidAmount,
                state,
                invoice.Currency,
                invoice.Notes,
                invoice.ExchangeForReturnId,
                invoice.CreatedAtUtc,
                invoice.CreatedByUserId,
                invoice.UpdatedAtUtc,
                invoice.UpdatedByUserId,
                invoice.ApprovedAtUtc,
                invoice.ApprovedByUserId,
                invoice.CancelledAtUtc,
                invoice.CancelledByUserId,
                lineResults,
                paymentResults,
                returnResults,
                invoice.WarehouseId,
                invoiceWarehouse?.Code,
                invoiceWarehouse?.Name));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<SalesInvoiceDetailResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetInvoice", ex);
            return SalesResult<SalesInvoiceDetailResult>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<Guid>> CreateInvoiceDraftAsync(
        CreateSalesInvoiceDraftInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            if (input.CustomerId.HasValue)
            {
                var customerOk = await _dbContext.Customers.AsNoTracking()
                    .AnyAsync(c => c.Id == input.CustomerId.Value && c.IsActive, cancellationToken);
                if (!customerOk)
                {
                    return SalesResult<Guid>.NotFound("CustomerNotFound", nameof(input.CustomerId));
                }
            }

            var invoiceId = Guid.NewGuid();
            var buildResult = await BuildInvoiceLinesAsync(invoiceId, input.Lines, cancellationToken);
            if (buildResult.Outcome != SalesOutcome.Succeeded || buildResult.Value is null)
            {
                return SalesResult<Guid>.Validation(buildResult.Errors?.ToArray() ?? []);
            }

            var (resolvedWarehouseId, whError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
            if (!resolvedWarehouseId.HasValue)
            {
                return SalesResult<Guid>.Failure(whError!);
            }

            var invoice = SalesInvoice.CreateDraft(
                invoiceId,
                SalesInvoice.GenerateInvoiceNumber(invoiceId, timestampUtc),
                input.CustomerId,
                input.SaleType,
                input.InvoiceDate,
                input.DiscountType,
                input.DiscountValue,
                timestampUtc,
                performedByUserId,
                buildResult.Value,
                input.Notes);
            invoice.SetWarehouse(resolvedWarehouseId.Value);

            _dbContext.SalesInvoices.Add(invoice);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return SalesResult<Guid>.Success(invoice.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult<Guid>.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult<Guid>.Validation(new SalesError("InvoiceValidationFailed", null, ex.Message));
        }
        catch (ArgumentException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return SalesResult<Guid>.Validation(new SalesError("InvoiceValidationFailed", ex.ParamName, ex.Message));
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure<Guid>("CreateInvoiceDraft", ex);
        }
        catch (Exception ex) when (ex is DbException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CreateInvoiceDraft", ex);
            return SalesResult<Guid>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult> UpdateInvoiceDraftAsync(
        UpdateSalesInvoiceDraftInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("UpdateInvoiceDraft", cancellationToken);
        if (transaction is null)
        {
            return SalesResult.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoiceLock = await AcquireInvoiceLockAsync(transaction, input.InvoiceId, cancellationToken);
                if (invoiceLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invoiceLock;
                }

                var invoice = await _dbContext.SalesInvoices
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == input.InvoiceId, cancellationToken);
                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("InvoiceNotFound");
                }

                if (invoice.Status != SalesInvoiceStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be edited.");
                }

                if (input.CustomerId.HasValue)
                {
                    var customerOk = await _dbContext.Customers.AsNoTracking()
                        .AnyAsync(c => c.Id == input.CustomerId.Value && c.IsActive, cancellationToken);
                    if (!customerOk)
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult.NotFound("CustomerNotFound", nameof(input.CustomerId));
                    }
                }

                var buildResult = await BuildInvoiceLinesAsync(invoice.Id, input.Lines, cancellationToken);
                if (buildResult.Outcome != SalesOutcome.Succeeded || buildResult.Value is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Validation(buildResult.Errors?.ToArray() ?? []);
                }

                if (input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty)
                {
                    var (resolvedWhId, whErr) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                    if (!resolvedWhId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult.Failure(whErr!);
                    }

                    invoice.SetWarehouse(resolvedWhId.Value);
                }

                // Replace old lines explicitly so EF tracks deletions cleanly.
                _dbContext.SalesInvoiceLines.RemoveRange(invoice.Lines);
                invoice.UpdateDraft(
                    input.CustomerId,
                    input.SaleType,
                    input.InvoiceDate,
                    input.DiscountType,
                    input.DiscountValue,
                    timestampUtc,
                    performedByUserId,
                    buildResult.Value,
                    input.Notes);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return SalesResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure("UpdateInvoiceDraft", ex);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Validation(new SalesError("InvoiceValidationFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("UpdateInvoiceDraft", ex);
                return SalesResult.Failure("SalesPersistenceFailure");
            }
        }
    }

    public async Task<SalesResult> ApproveInvoiceDraftAsync(
        ApproveSalesInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("ApproveInvoiceDraft", cancellationToken);
        if (transaction is null)
        {
            return SalesResult.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                // Preliminary unlocked lookup to preserve strict Customer -> Invoice -> Inventory lock order.
                var preliminary = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Id == input.InvoiceId)
                    .Select(i => new { i.CustomerId })
                    .SingleOrDefaultAsync(cancellationToken);
                if (preliminary is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("InvoiceNotFound");
                }

                if (preliminary.CustomerId.HasValue)
                {
                    var custLock = await AcquireCustomerLockAsync(transaction, preliminary.CustomerId.Value, cancellationToken);
                    if (custLock.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return custLock;
                    }
                }

                var invLock = await AcquireInvoiceLockAsync(transaction, input.InvoiceId, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invLock;
                }

                var invoice = await _dbContext.SalesInvoices
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == input.InvoiceId, cancellationToken);
                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("InvoiceNotFound");
                }

                var requestedWarehouseId = invoice.WarehouseId != Guid.Empty ? (Guid?)invoice.WarehouseId : null;
                var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(requestedWarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Failure(warehouseError ?? "DefaultWarehouseMissing");
                }

                if (invoice.WarehouseId != warehouseId.Value)
                {
                    invoice.SetWarehouse(warehouseId.Value);
                }

                // Re-verify preliminary lookup under lock.
                if (invoice.CustomerId != preliminary.CustomerId)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("ConcurrencyConflict", null, "Invoice customer changed concurrently. Please retry.");
                }

                if (invoice.Status != SalesInvoiceStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be approved.");
                }

                var variantIds = invoice.Lines.Select(l => l.ProductVariantId).Distinct().OrderBy(id => id).ToList();
                var invBalanceLock = await AcquireVariantLocksAsync(transaction, warehouseId.Value, variantIds, cancellationToken);
                if (invBalanceLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invBalanceLock;
                }

                var totalInitialPayment = MoneyValidation.Round2(input.InitialPayments.Sum(p => p.Amount));
                var creditPaymentAmount = MoneyValidation.Round2(input.InitialPayments
                    .Where(p => p.PaymentMethod == SalesPaymentMethod.CustomerCredit)
                    .Sum(p => p.Amount));

                // EC-01 / UD-06: CustomerCredit strictly registered customers only.
                if (!invoice.CustomerId.HasValue && creditPaymentAmount > 0m)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Validation(new SalesError(
                        "CustomerCreditRequiresCustomer",
                        nameof(input.InitialPayments),
                        "Customer Credit payment method is only available for registered customers."));
                }

                // UD-01: Walk-in customers must pay full amount.
                if (invoice.IsWalkIn && totalInitialPayment != invoice.FinalTotal)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Validation(new SalesError(
                        "WalkInRequiresFullPayment",
                        nameof(input.InitialPayments),
                        "Walk-in customers must pay the full invoice amount."));
                }

                if (totalInitialPayment > invoice.FinalTotal)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Validation(new SalesError(
                        "PaymentExceedsTotal",
                        nameof(input.InitialPayments),
                        "Payment amount cannot exceed the invoice final total."));
                }

                // UD-02 / UD-06: Validate customer credit limit & CustomerCredit balance under lock.
                if (invoice.CustomerId.HasValue)
                {
                    var checkResult = await ValidateCustomerCreditUnderLockAsync(
                        invoice.CustomerId.Value,
                        unpaidAmount: invoice.FinalTotal - totalInitialPayment,
                        creditPaymentAmount,
                        cancellationToken);
                    if (checkResult.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return checkResult;
                    }
                }

                // Validate stock & apply SalesIssue movements.
                var stockResult = await DeductStockForInvoiceAsync(
                    warehouseId.Value,
                    invoice,
                    timestampUtc,
                    performedByUserId,
                    cancellationToken);
                if (stockResult.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return stockResult;
                }

                invoice.Approve(timestampUtc, performedByUserId, totalInitialPayment);

                SalesPayment? initialPayment = null;
                if (totalInitialPayment > 0m)
                {
                    initialPayment = RecordPaymentAndCreditUsage(
                        invoice.Id,
                        invoice.CustomerId,
                        invoice.InvoiceDate,
                        input.InitialPayments,
                        input.PaymentNotes,
                        timestampUtc,
                        performedByUserId);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 8: Centralized GL posting (gated by AccountingSettings.IsSalesIntegrationActive).
                if (await IsSalesAccountingActiveAsync(cancellationToken))
                {
                    var postingError = await PostSalesInvoiceEntriesAsync(
                        invoice,
                        initialPayment,
                        timestampUtc,
                        performedByUserId,
                        cancellationToken);
                    if (postingError is not null)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return postingError;
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return SalesResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure("ApproveInvoiceDraft", ex);
            }
            catch (OriginalCostUnavailableException origEx)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("OriginalCostUnavailable", null, origEx.Message);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Validation(new SalesError("InvoiceApprovalFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ApproveInvoiceDraft", ex);
                return SalesResult.Failure("SalesPersistenceFailure");
            }
        }
    }

    public async Task<SalesResult> CancelInvoiceDraftAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("CancelInvoiceDraft", cancellationToken);
        if (transaction is null)
        {
            return SalesResult.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invLock = await AcquireInvoiceLockAsync(transaction, invoiceId, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invLock;
                }

                var invoice = await _dbContext.SalesInvoices
                    .SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("InvoiceNotFound");
                }

                if (invoice.Status != SalesInvoiceStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be cancelled.");
                }

                invoice.Cancel(timestampUtc, performedByUserId);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return SalesResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure("CancelInvoiceDraft", ex);
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CancelInvoiceDraft", ex);
                return SalesResult.Failure("SalesPersistenceFailure");
            }
        }
    }

    public async Task<SalesResult<Guid>> CompletePosSaleAsync(
        CompletePosSaleInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("CompletePosSale", cancellationToken);
        if (transaction is null)
        {
            return SalesResult<Guid>.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var (warehouseId, whError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Failure(whError!);
                }

                // Strict lock order: Customer -> sorted Inventory:Balance
                if (input.CustomerId.HasValue)
                {
                    var custLock = await AcquireCustomerLockAsync(transaction, input.CustomerId.Value, cancellationToken);
                    if (custLock.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return MapToGeneric<Guid>(custLock);
                    }
                }

                var variantIds = input.Lines.Select(l => l.ProductVariantId).Distinct().OrderBy(id => id).ToList();
                var invLock = await AcquireVariantLocksAsync(transaction, warehouseId.Value, variantIds, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapToGeneric<Guid>(invLock);
                }

                var invoiceId = Guid.NewGuid();
                var buildResult = await BuildInvoiceLinesAsync(invoiceId, input.Lines, cancellationToken);
                if (buildResult.Outcome != SalesOutcome.Succeeded || buildResult.Value is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(buildResult.Errors?.ToArray() ?? []);
                }

                var invoice = SalesInvoice.CreateDraft(
                    invoiceId,
                    SalesInvoice.GenerateInvoiceNumber(invoiceId, timestampUtc),
                    input.CustomerId,
                    input.SaleType,
                    input.InvoiceDate,
                    input.DiscountType,
                    input.DiscountValue,
                    timestampUtc,
                    performedByUserId,
                    buildResult.Value,
                    input.Notes);
                invoice.SetWarehouse(warehouseId.Value);

                var totalPaid = MoneyValidation.Round2(input.Payments.Sum(p => p.Amount));
                var creditPaymentAmount = MoneyValidation.Round2(input.Payments
                    .Where(p => p.PaymentMethod == SalesPaymentMethod.CustomerCredit)
                    .Sum(p => p.Amount));

                if (invoice.IsWalkIn && totalPaid != invoice.FinalTotal)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "WalkInRequiresFullPayment",
                        nameof(input.Payments),
                        "Walk-in customers must pay the full invoice amount."));
                }

                if (totalPaid > invoice.FinalTotal)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "PaymentExceedsTotal",
                        nameof(input.Payments),
                        "Payment amount cannot exceed the invoice final total."));
                }

                if (input.CustomerId.HasValue)
                {
                    var checkResult = await ValidateCustomerCreditUnderLockAsync(
                        input.CustomerId.Value,
                        unpaidAmount: invoice.FinalTotal - totalPaid,
                        creditPaymentAmount,
                        cancellationToken);
                    if (checkResult.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return MapToGeneric<Guid>(checkResult);
                    }
                }

                _dbContext.SalesInvoices.Add(invoice);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var stockResult = await DeductStockForInvoiceAsync(
                    warehouseId.Value,
                    invoice,
                    timestampUtc,
                    performedByUserId,
                    cancellationToken);
                if (stockResult.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapToGeneric<Guid>(stockResult);
                }

                invoice.Approve(timestampUtc, performedByUserId, totalPaid);

                SalesPayment? initialPayment = null;
                if (totalPaid > 0m)
                {
                    initialPayment = RecordPaymentAndCreditUsage(
                        invoice.Id,
                        invoice.CustomerId,
                        invoice.InvoiceDate,
                        input.Payments,
                        notes: null,
                        timestampUtc,
                        performedByUserId);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 8: Centralized GL posting (gated by AccountingSettings.IsSalesIntegrationActive).
                if (await IsSalesAccountingActiveAsync(cancellationToken))
                {
                    var postingError = await PostSalesInvoiceEntriesAsync(
                        invoice,
                        initialPayment,
                        timestampUtc,
                        performedByUserId,
                        cancellationToken);
                    if (postingError is not null)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapToGeneric<Guid>(postingError);
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return SalesResult<Guid>.Success(invoice.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure<Guid>("CompletePosSale", ex);
            }
            catch (OriginalCostUnavailableException origEx)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Conflict("OriginalCostUnavailable", null, origEx.Message);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Validation(new SalesError("PosSaleFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CompletePosSale", ex);
                return SalesResult<Guid>.Failure("SalesPersistenceFailure");
            }
        }
    }

    // --- Sales Payments ---

    public async Task<SalesResult<PagedResult<SalesPaymentResult>>> SearchPaymentsAsync(
        SalesPaymentSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.SalesPayments.AsNoTracking();

            if (criteria.SalesInvoiceId.HasValue)
            {
                query = query.Where(p => p.SalesInvoiceId == criteria.SalesInvoiceId.Value);
            }

            if (criteria.CustomerId.HasValue)
            {
                query = query.Where(p => p.CustomerId == criteria.CustomerId.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(p => p.Status == criteria.Status.Value);
            }

            if (criteria.FromDate.HasValue)
            {
                query = query.Where(p => p.PaymentDate >= criteria.FromDate.Value);
            }

            if (criteria.ToDate.HasValue)
            {
                query = query.Where(p => p.PaymentDate <= criteria.ToDate.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var payments = await query
                .Include(p => p.MethodLines)
                .OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .ToListAsync(cancellationToken);

            var invoiceIds = payments.Select(p => p.SalesInvoiceId).Distinct().ToList();
            var customerIds = payments.Where(p => p.CustomerId.HasValue).Select(p => p.CustomerId!.Value).Distinct().ToList();

            var invoiceNumbers = await _dbContext.SalesInvoices.AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.InvoiceNumber, cancellationToken);

            var customerNames = await _dbContext.Customers.AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

            var items = payments.Select(p => new SalesPaymentResult(
                p.Id,
                p.PaymentNumber,
                p.SalesInvoiceId,
                invoiceNumbers.GetValueOrDefault(p.SalesInvoiceId, string.Empty),
                p.CustomerId,
                p.CustomerId.HasValue ? customerNames.GetValueOrDefault(p.CustomerId.Value) : null,
                p.TotalAmount,
                p.Currency,
                p.PaymentDate,
                p.Status,
                p.Notes,
                p.CreatedAtUtc,
                p.CreatedByUserId,
                p.VoidedAtUtc,
                p.VoidedByUserId,
                p.VoidReason,
                p.MethodLines.Select(m => new SalesPaymentMethodLineResult(m.Id, m.PaymentMethod, m.Amount, m.ReferenceNumber)).ToList())).ToList();

            return SalesResult<PagedResult<SalesPaymentResult>>.Success(
                new PagedResult<SalesPaymentResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesPaymentResult>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchPayments", ex);
            return SalesResult<PagedResult<SalesPaymentResult>>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<Guid>> RecordPaymentAsync(
        RecordSalesPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("RecordPayment", cancellationToken);
        if (transaction is null)
        {
            return SalesResult<Guid>.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var preliminary = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Id == input.SalesInvoiceId)
                    .Select(i => new { i.CustomerId })
                    .SingleOrDefaultAsync(cancellationToken);
                if (preliminary is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.NotFound("InvoiceNotFound");
                }

                if (preliminary.CustomerId.HasValue)
                {
                    var custLock = await AcquireCustomerLockAsync(transaction, preliminary.CustomerId.Value, cancellationToken);
                    if (custLock.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return MapToGeneric<Guid>(custLock);
                    }
                }

                var invLock = await AcquireInvoiceLockAsync(transaction, input.SalesInvoiceId, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapToGeneric<Guid>(invLock);
                }

                var invoice = await _dbContext.SalesInvoices.AsNoTracking()
                    .SingleOrDefaultAsync(i => i.Id == input.SalesInvoiceId, cancellationToken);
                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.NotFound("InvoiceNotFound");
                }

                if (invoice.CustomerId != preliminary.CustomerId)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Conflict("ConcurrencyConflict", null, "Invoice customer changed concurrently. Please retry.");
                }

                if (invoice.Status != SalesInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Conflict("InvalidInvoiceStatus", null, "Payments can only be recorded against approved invoices.");
                }

                var totalAmount = MoneyValidation.Round2(input.MethodLines.Sum(m => m.Amount));
                var creditPaymentAmount = MoneyValidation.Round2(input.MethodLines
                    .Where(m => m.PaymentMethod == SalesPaymentMethod.CustomerCredit)
                    .Sum(m => m.Amount));

                if (!invoice.CustomerId.HasValue && creditPaymentAmount > 0m)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "CustomerCreditRequiresCustomer",
                        nameof(input.MethodLines),
                        "Customer Credit payment method is only available for registered customers."));
                }

                var activePaid = await _dbContext.SalesPayments.AsNoTracking()
                    .Where(p => p.SalesInvoiceId == invoice.Id && p.Status == SalesPaymentStatus.Active)
                    .SumAsync(p => p.TotalAmount, cancellationToken);

                var returnedReduction = await _dbContext.SalesReturns.AsNoTracking()
                    .Where(r => r.SalesInvoiceId == invoice.Id && r.Status == SalesReturnStatus.Approved)
                    .SumAsync(r => r.BalanceReductionAmount, cancellationToken);

                var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
                    [(invoice.Id, invoice.ExchangeForReturnId, invoice.FinalTotal)],
                    cancellationToken);
                var exchangeOffset = exchangeOffsets.GetValueOrDefault(invoice.Id, 0m);

                var balance = invoice.CalculateBalance(returnedReduction, activePaid, exchangeOffsetApplied: exchangeOffset);
                if (totalAmount > balance.RemainingBalance)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "OverpaymentNotAllowed",
                        nameof(input.MethodLines),
                        $"Payment amount ({totalAmount}) exceeds remaining invoice balance ({balance.RemainingBalance}).",
                        RemainingBalance: balance.RemainingBalance));
                }

                if (invoice.CustomerId.HasValue && creditPaymentAmount > 0m)
                {
                    var availableCreditBalance = await ComputeCustomerCreditBalanceAsync(invoice.CustomerId.Value, cancellationToken);
                    if (creditPaymentAmount > availableCreditBalance)
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult<Guid>.InsufficientCustomerCredit(creditPaymentAmount, availableCreditBalance, nameof(input.MethodLines));
                    }
                }

                var payment = RecordPaymentAndCreditUsage(
                    invoice.Id,
                    invoice.CustomerId,
                    input.PaymentDate,
                    input.MethodLines,
                    input.Notes,
                    timestampUtc,
                    performedByUserId);

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 8: Centralized GL posting (gated by AccountingSettings.IsSalesIntegrationActive).
                if (await IsSalesAccountingActiveAsync(cancellationToken))
                {
                    var payRequest = SalesPostingBuilder.BuildSalesPaymentRequest(
                        payment,
                        invoice.InvoiceNumber,
                        timestampUtc,
                        performedByUserId);
                    if (payRequest is not null)
                    {
                        var payResult = await _postingEngine.PostAsync(payRequest, cancellationToken);
                        if (!payResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure<Guid>(payResult);
                        }
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return SalesResult<Guid>.Success(payment.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure<Guid>("RecordPayment", ex);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Validation(new SalesError("PaymentFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("RecordPayment", ex);
                return SalesResult<Guid>.Failure("SalesPersistenceFailure");
            }
        }
    }

    public async Task<SalesResult> VoidPaymentAsync(
        VoidSalesPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("VoidPayment", cancellationToken);
        if (transaction is null)
        {
            return SalesResult.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var preliminary = await _dbContext.SalesPayments.AsNoTracking()
                    .Where(p => p.Id == input.PaymentId)
                    .Select(p => new { p.SalesInvoiceId, p.CustomerId })
                    .SingleOrDefaultAsync(cancellationToken);
                if (preliminary is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("PaymentNotFound");
                }

                if (preliminary.CustomerId.HasValue)
                {
                    var custLock = await AcquireCustomerLockAsync(transaction, preliminary.CustomerId.Value, cancellationToken);
                    if (custLock.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return custLock;
                    }
                }

                var invLock = await AcquireInvoiceLockAsync(transaction, preliminary.SalesInvoiceId, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invLock;
                }

                var payment = await _dbContext.SalesPayments
                    .Include(p => p.MethodLines)
                    .SingleOrDefaultAsync(p => p.Id == input.PaymentId, cancellationToken);
                if (payment is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.NotFound("PaymentNotFound");
                }

                if (payment.SalesInvoiceId != preliminary.SalesInvoiceId || payment.CustomerId != preliminary.CustomerId)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("ConcurrencyConflict");
                }

                if (payment.Status == SalesPaymentStatus.Voided)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult.Conflict("PaymentAlreadyVoided", null, "Sales payment is already voided.");
                }

                // P4-F02: Prevent voiding a Walk-in payment when remaining active paid amount would drop below cash refunds already issued.
                if (!payment.CustomerId.HasValue)
                {
                    var activePaidBeforeVoid = await _dbContext.SalesPayments.AsNoTracking()
                        .Where(p => p.SalesInvoiceId == payment.SalesInvoiceId && p.Status == SalesPaymentStatus.Active)
                        .SumAsync(p => (decimal?)p.TotalAmount, cancellationToken) ?? 0m;
                    var approvedCashRefunded = await _dbContext.SalesReturns.AsNoTracking()
                        .Where(r => r.SalesInvoiceId == payment.SalesInvoiceId && r.Status == SalesReturnStatus.Approved)
                        .SumAsync(r => (decimal?)r.CashRefundAmount, cancellationToken) ?? 0m;

                    if (!CanVoidWalkInPayment(activePaidBeforeVoid, payment.TotalAmount, approvedCashRefunded))
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult.Conflict(
                            "PaymentCoversCashRefund",
                            null,
                            "Cannot void a walk-in payment that has already been refunded in cash.");
                    }
                }

                payment.Void(input.Reason, timestampUtc, performedByUserId);

                // UD-06 / UD-07: Restore any CustomerCredit allocation atomically via immutable reversal entry.
                if (payment.CustomerId.HasValue && payment.CustomerCreditAmount > 0m)
                {
                    var reversal = CustomerCreditEntry.CreatePaymentVoidReversal(
                        payment.CustomerId.Value,
                        payment.CustomerCreditAmount,
                        payment.Id,
                        payment.SalesInvoiceId,
                        timestampUtc,
                        performedByUserId,
                        notes: $"Void payment {payment.PaymentNumber}: {input.Reason}");
                    _dbContext.CustomerCreditEntries.Add(reversal);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 8: Centralized GL reversal (ACC-OQ-04, UQ-04 strict blocking if original JE missing).
                if (await IsSalesAccountingActiveAsync(cancellationToken))
                {
                    var originalJeId = await _dbContext.JournalEntries
                        .AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted
                                    && !e.IsReversal
                                    && e.SourceModule == SalesPostingKeys.SourceModule
                                    && e.SourceDocumentType == SalesPostingKeys.SalesPaymentDocType
                                    && e.SourceDocumentId == payment.Id
                                    && e.PostingKey == SalesPostingKeys.PaymentPost)
                        .Select(e => (Guid?)e.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (!originalJeId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult.Conflict(
                            "OriginalJournalEntryNotFound",
                            message: "Cannot void payment because its original posted journal entry was not found.");
                    }

                    var reversalDate = DateOnly.FromDateTime(timestampUtc.UtcDateTime);
                    var revResult = await _postingEngine.ReverseAsync(
                        new JournalReversalRequest(
                            originalJeId.Value,
                            reversalDate,
                            input.Reason,
                            timestampUtc,
                            performedByUserId),
                        cancellationToken);

                    if (!revResult.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapPostingFailure(revResult);
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return SalesResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure("VoidPayment", ex);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult.Validation(new SalesError("VoidPaymentFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("VoidPayment", ex);
                return SalesResult.Failure("SalesPersistenceFailure");
            }
        }
    }

    // --- Sales Returns & Exchanges ---

    public async Task<SalesResult<PagedResult<SalesReturnSummaryResult>>> SearchReturnsAsync(
        SalesReturnSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.SalesReturns.AsNoTracking();

            if (criteria.SalesInvoiceId.HasValue)
            {
                query = query.Where(r => r.SalesInvoiceId == criteria.SalesInvoiceId.Value);
            }

            if (criteria.CustomerId.HasValue)
            {
                query = query.Where(r => r.CustomerId == criteria.CustomerId.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(r => r.Status == criteria.Status.Value);
            }

            if (criteria.ReturnType.HasValue)
            {
                query = query.Where(r => r.ReturnType == criteria.ReturnType.Value);
            }

            if (criteria.WarehouseId.HasValue && criteria.WarehouseId.Value != Guid.Empty)
            {
                var filterWhId = criteria.WarehouseId.Value;
                query = query.Where(r => r.WarehouseId == filterWhId);
            }

            if (criteria.FromDate.HasValue)
            {
                query = query.Where(r => r.ReturnDate >= criteria.FromDate.Value);
            }

            if (criteria.ToDate.HasValue)
            {
                query = query.Where(r => r.ReturnDate <= criteria.ToDate.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var returns = await query
                .OrderByDescending(r => r.ReturnDate)
                .ThenByDescending(r => r.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .ToListAsync(cancellationToken);

            var invoiceIds = returns.Select(r => r.SalesInvoiceId).Distinct().ToList();
            var customerIds = returns.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value).Distinct().ToList();
            var warehouseIds = returns.Select(r => r.WarehouseId).Distinct().ToList();

            var invoiceNumbers = await _dbContext.SalesInvoices.AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.InvoiceNumber, cancellationToken);

            var customerNames = await _dbContext.Customers.AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

            var warehouseMap = await _dbContext.Warehouses.AsNoTracking()
                .Where(w => warehouseIds.Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => (w.Code, w.Name), cancellationToken);

            var items = returns.Select(r => new SalesReturnSummaryResult(
                r.Id,
                r.ReturnNumber,
                r.SalesInvoiceId,
                invoiceNumbers.GetValueOrDefault(r.SalesInvoiceId, string.Empty),
                r.CustomerId,
                r.CustomerId.HasValue ? customerNames.GetValueOrDefault(r.CustomerId.Value) : null,
                r.ExchangeSalesInvoiceId,
                r.ReturnDate,
                r.ReturnType,
                r.Status,
                r.TotalReturnAmount,
                r.CashRefundAmount,
                r.CustomerCreditAmount,
                r.BalanceReductionAmount,
                r.CreatedAtUtc,
                r.ApprovedAtUtc,
                r.WarehouseId,
                warehouseMap.TryGetValue(r.WarehouseId, out var wh) ? wh.Code : null,
                warehouseMap.TryGetValue(r.WarehouseId, out var wh2) ? wh2.Name : null)).ToList();

            return SalesResult<PagedResult<SalesReturnSummaryResult>>.Success(
                new PagedResult<SalesReturnSummaryResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesReturnSummaryResult>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchReturns", ex);
            return SalesResult<PagedResult<SalesReturnSummaryResult>>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<SalesReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken)
    {
        try
        {
            var salesReturn = await _dbContext.SalesReturns.AsNoTracking()
                .Include(r => r.Lines)
                .SingleOrDefaultAsync(r => r.Id == returnId, cancellationToken);
            if (salesReturn is null)
            {
                return SalesResult<SalesReturnDetailResult>.NotFound("ReturnNotFound");
            }

            var invoiceNumber = await _dbContext.SalesInvoices.AsNoTracking()
                .Where(i => i.Id == salesReturn.SalesInvoiceId)
                .Select(i => i.InvoiceNumber)
                .SingleOrDefaultAsync(cancellationToken) ?? string.Empty;

            string? exchangeInvoiceNumber = null;
            if (salesReturn.ExchangeSalesInvoiceId.HasValue)
            {
                exchangeInvoiceNumber = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Id == salesReturn.ExchangeSalesInvoiceId.Value)
                    .Select(i => i.InvoiceNumber)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            string? customerName = null;
            if (salesReturn.CustomerId.HasValue)
            {
                customerName = await _dbContext.Customers.AsNoTracking()
                    .Where(c => c.Id == salesReturn.CustomerId.Value)
                    .Select(c => c.Name)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var returnWarehouse = await _dbContext.Warehouses.AsNoTracking()
                .Where(w => w.Id == salesReturn.WarehouseId)
                .Select(w => new { w.Code, w.Name })
                .SingleOrDefaultAsync(cancellationToken);

            return SalesResult<SalesReturnDetailResult>.Success(new SalesReturnDetailResult(
                salesReturn.Id,
                salesReturn.ReturnNumber,
                salesReturn.SalesInvoiceId,
                invoiceNumber,
                salesReturn.CustomerId,
                customerName,
                salesReturn.ExchangeSalesInvoiceId,
                exchangeInvoiceNumber,
                salesReturn.ReturnDate,
                salesReturn.ReturnType,
                salesReturn.Status,
                salesReturn.Reason,
                salesReturn.Notes,
                salesReturn.TotalReturnAmount,
                salesReturn.CashRefundAmount,
                salesReturn.CustomerCreditAmount,
                salesReturn.BalanceReductionAmount,
                salesReturn.CreatedAtUtc,
                salesReturn.CreatedByUserId,
                salesReturn.ApprovedAtUtc,
                salesReturn.ApprovedByUserId,
                salesReturn.Lines.Select(l => new SalesReturnLineResult(
                    l.Id,
                    l.SalesInvoiceLineId,
                    l.ProductId,
                    l.ProductVariantId,
                    l.SkuSnapshot,
                    l.Quantity,
                    l.UnitRefundAmount,
                    l.ReturnAmount,
                    l.Notes,
                    l.UnitNameSnapshot,
                    l.ConversionFactorSnapshot,
                    l.BaseQuantity)).ToList(),
                salesReturn.WarehouseId,
                returnWarehouse?.Code,
                returnWarehouse?.Name));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<SalesReturnDetailResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetReturn", ex);
            return SalesResult<SalesReturnDetailResult>.Failure("SalesPersistenceFailure");
        }
    }

    public async Task<SalesResult<Guid>> CreateAndApproveReturnAsync(
        CreateSalesReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("CreateAndApproveReturn", cancellationToken);
        if (transaction is null)
        {
            return SalesResult<Guid>.Failure("SalesPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                // Preliminary unlocked lookup to preserve strict Customer -> Invoice -> sorted Inventory lock order.
                var preliminary = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Id == input.SalesInvoiceId)
                    .Select(i => new { i.CustomerId, i.WarehouseId })
                    .SingleOrDefaultAsync(cancellationToken);
                if (preliminary is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.NotFound("InvoiceNotFound");
                }

                var targetWarehouseId = input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty
                    ? input.WarehouseId.Value
                    : preliminary.WarehouseId;
                var (warehouseId, whError) = await ResolveActiveWarehouseIdAsync(targetWarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Failure(whError!);
                }

                if (preliminary.CustomerId.HasValue)
                {
                    var custLock = await AcquireCustomerLockAsync(transaction, preliminary.CustomerId.Value, cancellationToken);
                    if (custLock.Outcome != SalesOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        return MapToGeneric<Guid>(custLock);
                    }
                }

                var invLock = await AcquireInvoiceLockAsync(transaction, input.SalesInvoiceId, cancellationToken);
                if (invLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapToGeneric<Guid>(invLock);
                }

                var invoice = await _dbContext.SalesInvoices
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == input.SalesInvoiceId, cancellationToken);
                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.NotFound("InvoiceNotFound");
                }

                if (invoice.CustomerId != preliminary.CustomerId)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Conflict("ConcurrencyConflict");
                }

                if (invoice.Status != SalesInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Conflict("InvalidInvoiceStatus", null, "Returns can only reference approved sales invoices.");
                }

                // Gather ALL affected variants (returned + any exchange replacement) sorted ascending by Guid.
                var returnInvoiceLineMap = invoice.Lines.ToDictionary(l => l.Id);
                var affectedVariantIds = new List<Guid>();
                foreach (var rl in input.Lines)
                {
                    if (!returnInvoiceLineMap.TryGetValue(rl.SalesInvoiceLineId, out var origLine))
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult<Guid>.Validation(new SalesError("InvoiceLineNotFound", nameof(input.Lines), "Original invoice line does not exist on this invoice."));
                    }

                    affectedVariantIds.Add(origLine.ProductVariantId);
                }

                if (input.ReturnType == SalesReturnType.Exchange && input.ReplacementLines is not null)
                {
                    affectedVariantIds.AddRange(input.ReplacementLines.Select(l => l.ProductVariantId));
                }

                var stockLock = await AcquireVariantLocksAsync(transaction, warehouseId.Value, affectedVariantIds, cancellationToken);
                if (stockLock.Outcome != SalesOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapToGeneric<Guid>(stockLock);
                }

                // Compute already-returned quantities and amounts per line.
                var previousReturns = await _dbContext.SalesReturns.AsNoTracking()
                    .Include(r => r.Lines)
                    .Where(r => r.SalesInvoiceId == invoice.Id && r.Status == SalesReturnStatus.Approved)
                    .ToListAsync(cancellationToken);

                var prevQtyByLine = previousReturns.SelectMany(r => r.Lines)
                    .GroupBy(l => l.SalesInvoiceLineId)
                    .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
                var prevAmtByLine = previousReturns.SelectMany(r => r.Lines)
                    .GroupBy(l => l.SalesInvoiceLineId)
                    .ToDictionary(g => g.Key, g => g.Sum(l => l.ReturnAmount));

                var returnUomIds = input.Lines
                    .Where(l => returnInvoiceLineMap[l.SalesInvoiceLineId].UnitOfMeasureId.HasValue)
                    .Select(l => returnInvoiceLineMap[l.SalesInvoiceLineId].UnitOfMeasureId!.Value)
                    .Distinct()
                    .ToList();
                var uomFractionsById = returnUomIds.Count > 0
                    ? await _dbContext.UnitsOfMeasure.AsNoTracking()
                        .Where(u => returnUomIds.Contains(u.Id))
                        .ToDictionaryAsync(u => u.Id, u => u.AllowFractions, cancellationToken)
                    : new Dictionary<Guid, bool>();

                var returnId = Guid.NewGuid();
                var returnLines = new List<SalesReturnLine>();
                foreach (var rl in input.Lines)
                {
                    var origLine = returnInvoiceLineMap[rl.SalesInvoiceLineId];
                    if (origLine.UnitOfMeasureId.HasValue
                        && uomFractionsById.TryGetValue(origLine.UnitOfMeasureId.Value, out var allowFractions)
                        && !allowFractions
                        && rl.Quantity != decimal.Truncate(rl.Quantity))
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult<Guid>.Validation(new SalesError(
                            "FractionalQuantityNotAllowed",
                            nameof(rl.Quantity),
                            $"Fractional quantities are not allowed for unit '{origLine.UnitNameSnapshot}'."));
                    }

                    var alreadyQty = prevQtyByLine.GetValueOrDefault(origLine.Id, 0m);
                    var alreadyAmt = prevAmtByLine.GetValueOrDefault(origLine.Id, 0m);

                    // UD-04: Net discounted valuation after line + proportional invoice discounts.
                    var netReturnAmt = invoice.CalculateReturnAmountForLine(origLine.Id, rl.Quantity, alreadyQty, alreadyAmt);
                    returnLines.Add(SalesReturnLine.Create(
                        returnId,
                        origLine.Id,
                        origLine.ProductId,
                        origLine.ProductVariantId,
                        origLine.SkuSnapshot,
                        rl.Quantity,
                        netReturnAmt,
                        rl.Notes,
                        origLine.UnitOfMeasureId,
                        origLine.UnitNameSnapshot,
                        origLine.ConversionFactorSnapshot));
                }

                var activePaid = await _dbContext.SalesPayments.AsNoTracking()
                    .Where(p => p.SalesInvoiceId == invoice.Id && p.Status == SalesPaymentStatus.Active)
                    .SumAsync(p => p.TotalAmount, cancellationToken);
                var prevCashRefunded = previousReturns.Sum(r => r.CashRefundAmount);
                var prevBalanceReduced = previousReturns.Sum(r => r.BalanceReductionAmount);
                var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
                    [(invoice.Id, invoice.ExchangeForReturnId, invoice.FinalTotal)],
                    cancellationToken);
                var exchangeOffset = exchangeOffsets.GetValueOrDefault(invoice.Id, 0m);
                var invoiceBalance = invoice.CalculateBalance(
                    prevBalanceReduced,
                    activePaid,
                    prevCashRefunded,
                    exchangeOffsetApplied: exchangeOffset);

                var totalReturnAmount = MoneyValidation.Round2(returnLines.Sum(l => l.ReturnAmount));

                // EC-01: Walk-in customers can never receive Customer Credit.
                if (!invoice.CustomerId.HasValue && input.CustomerCreditAmount > 0m)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "WalkInNoCustomerCredit",
                        nameof(input.CustomerCreditAmount),
                        "Walk-in customers cannot retain an exchange difference as Customer Credit."));
                }

                // MAJOR-01: Reject Walk-in CustomerCredit exchange payments before any DB writes.
                if (!invoice.CustomerId.HasValue
                    && input.ReturnType == SalesReturnType.Exchange
                    && input.ReplacementPayments is not null
                    && input.ReplacementPayments.Any(p => p.PaymentMethod == SalesPaymentMethod.CustomerCredit))
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "CustomerCreditRequiresCustomer",
                        nameof(input.ReplacementPayments),
                        "Customer Credit payment method is only available for registered customers."));
                }

                // Prepare replacement invoice for exchanges (UD-05).
                SalesInvoice? replacementInvoice = null;
                decimal exchangeValueApplied = 0m;
                if (input.ReturnType == SalesReturnType.Exchange)
                {
                    var replacementId = Guid.NewGuid();
                    var repLinesResult = await BuildInvoiceLinesAsync(replacementId, input.ReplacementLines!, cancellationToken);
                    if (repLinesResult.Outcome != SalesOutcome.Succeeded || repLinesResult.Value is null)
                    {
                        await RollbackSafelyAsync(transaction);
                        return SalesResult<Guid>.Validation(repLinesResult.Errors?.ToArray() ?? []);
                    }

                    replacementInvoice = SalesInvoice.CreateDraft(
                        replacementId,
                        SalesInvoice.GenerateInvoiceNumber(replacementId, timestampUtc),
                        invoice.CustomerId,
                        invoice.CustomerId.HasValue ? invoice.SaleType : SaleType.Cash,
                        input.ReturnDate,
                        input.ReplacementDiscountType,
                        input.ReplacementDiscountValue,
                        timestampUtc,
                        performedByUserId,
                        repLinesResult.Value,
                        notes: $"Exchange for invoice {invoice.InvoiceNumber}",
                        exchangeForReturnId: returnId);

                    exchangeValueApplied = Math.Min(totalReturnAmount, replacementInvoice.FinalTotal);
                }

                // Return Settlement Integrity: zero value may silently disappear.
                var expectedSettled = totalReturnAmount - exchangeValueApplied;
                var actualSettled = input.CashRefundAmount + input.CustomerCreditAmount + input.BalanceReductionAmount;
                if (actualSettled != expectedSettled)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "ReturnSettlementMismatch",
                        null,
                        $"Return settlement ({actualSettled}) must equal the refundable/excess return amount ({expectedSettled})."));
                }

                if (input.CashRefundAmount > invoiceBalance.RefundablePaidAmount)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "CashRefundExceedsPaidAmount",
                        nameof(input.CashRefundAmount),
                        $"Cash refund ({input.CashRefundAmount}) exceeds refundable amount actually paid ({invoiceBalance.RefundablePaidAmount})."));
                }

                if (input.BalanceReductionAmount > invoiceBalance.RemainingBalance)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "BalanceReductionExceedsRemaining",
                        nameof(input.BalanceReductionAmount),
                        $"Balance reduction ({input.BalanceReductionAmount}) exceeds remaining invoice balance ({invoiceBalance.RemainingBalance})."));
                }

                var maxRequiredBalanceReduction = Math.Min(expectedSettled, invoiceBalance.RemainingBalance);
                if (input.CustomerCreditAmount > 0m && input.BalanceReductionAmount < maxRequiredBalanceReduction)
                {
                    await RollbackSafelyAsync(transaction);
                    return SalesResult<Guid>.Validation(new SalesError(
                        "CustomerCreditWhileUnpaidBalanceRemains",
                        nameof(input.CustomerCreditAmount),
                        $"Reduce the remaining unpaid invoice balance ({maxRequiredBalanceReduction}) before issuing store credit."));
                }

                var salesReturn = SalesReturn.CreateDraft(
                    returnId,
                    SalesReturn.GenerateReturnNumber(returnId, timestampUtc),
                    invoice.Id,
                    invoice.CustomerId,
                    input.ReturnDate,
                    input.ReturnType,
                    input.Reason,
                    timestampUtc,
                    performedByUserId,
                    returnLines,
                    input.CashRefundAmount,
                    input.CustomerCreditAmount,
                    input.BalanceReductionAmount,
                    exchangeSalesInvoiceId: null, // Linked in step 2 inside same transaction.
                    input.Notes);

                // Step 1: Insert SalesReturn (and replacement SalesInvoice if Exchange) to satisfy circular FK ordering.
                salesReturn.SetWarehouse(warehouseId.Value);
                _dbContext.SalesReturns.Add(salesReturn);
                if (replacementInvoice is not null)
                {
                    replacementInvoice.SetWarehouse(warehouseId.Value);
                    _dbContext.SalesInvoices.Add(replacementInvoice);
                }
                await _dbContext.SaveChangesAsync(cancellationToken);

                // Step 2: Establish bidirectional exchange link inside the same transaction.
                if (replacementInvoice is not null)
                {
                    salesReturn.LinkExchangeSalesInvoice(replacementInvoice.Id);
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }

                // Step 3: Restore returned stock immediately (SalesReturn movements) using original captured COGS (Phase 7).
                // Note: NO Sales GL posting occurs in Phase 7 (deferred to Phase 8).
                var returnedVariantIds = returnLines.Select(l => l.ProductVariantId).Distinct().ToList();
                var origLinesById = invoice.Lines.ToDictionary(l => l.Id);
                var origLineIds = returnLines.Select(l => l.SalesInvoiceLineId).Distinct().ToList();
                var prevReturnsByOrigLine = await _dbContext.SalesReturnLines
                    .AsNoTracking()
                    .Join(
                        _dbContext.SalesReturns.AsNoTracking()
                            .Where(r => r.SalesInvoiceId == invoice.Id && r.Status == SalesReturnStatus.Approved),
                        rl => rl.SalesReturnId,
                        r => r.Id,
                        (rl, _) => new { rl.SalesInvoiceLineId, rl.Quantity, rl.ReversedCogsAmount })
                    .Where(x => origLineIds.Contains(x.SalesInvoiceLineId))
                    .GroupBy(x => x.SalesInvoiceLineId)
                    .Select(g => new
                    {
                        LineId = g.Key,
                        Qty = g.Sum(x => x.Quantity),
                        ReversedCogs = g.Sum(x => x.ReversedCogsAmount ?? 0m)
                    })
                    .ToDictionaryAsync(x => x.LineId, cancellationToken);

                var balances = await _dbContext.StockBalances
                    .Where(b => b.WarehouseId == warehouseId.Value && affectedVariantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

                foreach (var rl in returnLines)
                {
                    var origLine = origLinesById[rl.SalesInvoiceLineId];
                    prevReturnsByOrigLine.TryGetValue(rl.SalesInvoiceLineId, out var prev);

                    decimal reversedCogs;
                    try
                    {
                        reversedCogs = InventoryCosting.ComputeSalesReturnReversedCogs(
                            origLine.CogsAmount,
                            origLine.Quantity,
                            prev?.Qty ?? 0m,
                            prev?.ReversedCogs ?? 0m,
                            rl.Quantity);
                    }
                    catch (OriginalCostUnavailableException origEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult<Guid>.Conflict("OriginalCostUnavailable", null, origEx.Message);
                    }

                    var isNew = !balances.TryGetValue(rl.ProductVariantId, out var bal);
                    bal ??= StockBalance.Create(warehouseId.Value, rl.ProductId, rl.ProductVariantId, timestampUtc);

                    StockMovementCostResult costResult;
                    try
                    {
                        costResult = bal.ApplyIncreaseWithValue(rl.BaseQuantity, reversedCogs, timestampUtc);
                    }
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult<Guid>.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
                    }

                    if (isNew)
                    {
                        _dbContext.StockBalances.Add(bal);
                        balances[rl.ProductVariantId] = bal;
                    }

                    rl.RecordReversedCogsAmount(reversedCogs);
                    var movement = StockMovement.CreateSalesReturn(
                        warehouseId.Value,
                        rl.ProductId,
                        rl.ProductVariantId,
                        rl.SkuSnapshot,
                        rl.BaseQuantity,
                        costResult.BalanceAfter,
                        salesReturn.Id,
                        timestampUtc,
                        performedByUserId,
                        reason: $"Sales return {salesReturn.ReturnNumber}",
                        cost: costResult);
                    _dbContext.StockMovements.Add(movement);
                }

                salesReturn.Approve(timestampUtc, performedByUserId, invoiceBalance.RefundablePaidAmount);

                // Step 4: If Exchange, deduct replacement stock and record difference payment (if replacement > returned).
                SalesPayment? replacementPayment = null;
                if (replacementInvoice is not null)
                {
                    var differenceDue = Math.Max(0m, replacementInvoice.FinalTotal - totalReturnAmount);
                    var replacementPayments = input.ReplacementPayments ?? [];
                    var replacementPaid = MoneyValidation.Round2(replacementPayments.Sum(p => p.Amount));
                    var replacementCreditPaid = MoneyValidation.Round2(replacementPayments
                        .Where(p => p.PaymentMethod == SalesPaymentMethod.CustomerCredit)
                        .Sum(p => p.Amount));

                    if (!replacementInvoice.CustomerId.HasValue && replacementPaid != differenceDue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult<Guid>.Validation(new SalesError(
                            "WalkInRequiresFullPayment",
                            nameof(input.ReplacementPayments),
                            "Walk-in customers must pay the full exchange difference."));
                    }

                    if (replacementPaid > differenceDue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult<Guid>.Validation(new SalesError(
                            "PaymentExceedsDifference",
                            nameof(input.ReplacementPayments),
                            $"Exchange payment ({replacementPaid}) exceeds amount due ({differenceDue})."));
                    }

                    var unpaidDifference = differenceDue - replacementPaid;
                    if (RequiresCustomerCreditValidation(
                        replacementInvoice.CustomerId.HasValue,
                        unpaidDifference,
                        replacementCreditPaid))
                    {
                        var checkResult = await ValidateCustomerCreditUnderLockAsync(
                            replacementInvoice.CustomerId!.Value,
                            unpaidAmount: unpaidDifference,
                            replacementCreditPaid,
                            cancellationToken);
                        if (checkResult.Outcome != SalesOutcome.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapToGeneric<Guid>(checkResult);
                        }
                    }

                    var targetSaleType = ResolveReplacementInvoiceSaleType(
                        replacementInvoice.CustomerId.HasValue,
                        invoice.SaleType,
                        unpaidDifference);
                    if (replacementInvoice.SaleType != targetSaleType)
                    {
                        replacementInvoice.SetDraftSaleType(targetSaleType);
                    }

                    foreach (var repLine in replacementInvoice.Lines)
                    {
                        if (!balances.TryGetValue(repLine.ProductVariantId, out var bal))
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.InsufficientStock(repLine.SkuSnapshot, repLine.Quantity, 0m);
                        }

                        if (repLine.BaseQuantity > bal.QuantityOnHand)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.InsufficientStock(repLine.SkuSnapshot, repLine.BaseQuantity, bal.QuantityOnHand);
                        }

                        StockMovementCostResult costResult;
                        try
                        {
                            costResult = bal.ApplyDecreaseAtCurrentMwac(repLine.BaseQuantity, timestampUtc);
                        }
                        catch (InvalidInventoryCostStateException costStateEx)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
                        }
                        catch (NegativeInventoryValueException negValEx)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.Conflict("InventoryValueWouldBecomeNegative", null, negValEx.Message);
                        }

                        repLine.RecordCogsAmount(costResult.TotalCost);
                        var repMovement = StockMovement.CreateSalesIssue(
                            warehouseId.Value,
                            repLine.ProductId,
                            repLine.ProductVariantId,
                            repLine.SkuSnapshot,
                            repLine.BaseQuantity,
                            costResult.BalanceAfter,
                            replacementInvoice.Id,
                            timestampUtc,
                            performedByUserId,
                            reason: $"Exchange invoice {replacementInvoice.InvoiceNumber}",
                            cost: costResult);
                        _dbContext.StockMovements.Add(repMovement);
                    }

                    replacementInvoice.Approve(timestampUtc, performedByUserId, paymentAmountAtApproval: exchangeValueApplied + replacementPaid);

                    if (replacementPaid > 0m)
                    {
                        replacementPayment = RecordPaymentAndCreditUsage(
                            replacementInvoice.Id,
                            replacementInvoice.CustomerId,
                            input.ReturnDate,
                            replacementPayments,
                            notes: $"Exchange difference for return {salesReturn.ReturnNumber}",
                            timestampUtc,
                            performedByUserId);
                    }
                }

                // Step 5: Record immutable CustomerCreditEntry if registered customer keeps excess as credit (UD-06 / EC-01).
                if (invoice.CustomerId.HasValue && input.CustomerCreditAmount > 0m)
                {
                    var creditEntry = input.ReturnType == SalesReturnType.Exchange
                        ? CustomerCreditEntry.CreateExchangeCredit(
                            invoice.CustomerId.Value,
                            input.CustomerCreditAmount,
                            salesReturn.Id,
                            replacementInvoice?.Id,
                            timestampUtc,
                            performedByUserId,
                            notes: $"Exchange credit from {salesReturn.ReturnNumber}")
                        : CustomerCreditEntry.CreateReturnCredit(
                            invoice.CustomerId.Value,
                            input.CustomerCreditAmount,
                            salesReturn.Id,
                            timestampUtc,
                            performedByUserId,
                            notes: $"Return credit from {salesReturn.ReturnNumber}");

                    _dbContext.CustomerCreditEntries.Add(creditEntry);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 8: Centralized GL posting for SalesReturn (and atomic Exchange replacement invoice/payment).
                // Fail closed if the original sales invoice lacks its posted recognition/COGS journal entry.
                if (await IsSalesAccountingActiveAsync(cancellationToken))
                {
                    if (invoice.Subtotal > 0m)
                    {
                        var originalRevenueJeExists = await _dbContext.JournalEntries
                            .AsNoTracking()
                            .AnyAsync(
                                e => e.Status == JournalEntryStatus.Posted
                                     && !e.IsReversal
                                     && e.SourceModule == SalesPostingKeys.SourceModule
                                     && e.SourceDocumentType == SalesPostingKeys.SalesInvoiceDocType
                                     && e.SourceDocumentId == invoice.Id
                                     && e.PostingKey == SalesPostingKeys.InvoiceRevenue,
                                cancellationToken);

                        if (!originalRevenueJeExists)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.Conflict(
                                "OriginalJournalEntryNotFound",
                                message: "Cannot process sales return because the original sales invoice's posted journal entry was not found.");
                        }
                    }

                    var (costsValid, originalInvoiceCogs) = ValidateOriginalLineCostsForReturn(
                        invoice.Lines,
                        origLineIds.ToHashSet());
                    if (!costsValid)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return SalesResult<Guid>.Conflict(
                            "OriginalCostUnavailable",
                            message: "Cannot process sales return because the original sales invoice lacks captured COGS amounts.");
                    }

                    if (MoneyValidation.Round2(originalInvoiceCogs) > 0m)
                    {
                        var originalCogsJeExists = await _dbContext.JournalEntries
                            .AsNoTracking()
                            .AnyAsync(
                                e => e.Status == JournalEntryStatus.Posted
                                     && !e.IsReversal
                                     && e.SourceModule == SalesPostingKeys.SourceModule
                                     && e.SourceDocumentType == SalesPostingKeys.SalesInvoiceDocType
                                     && e.SourceDocumentId == invoice.Id
                                     && e.PostingKey == SalesPostingKeys.InvoiceCogs,
                                cancellationToken);

                        if (!originalCogsJeExists)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return SalesResult<Guid>.Conflict(
                                "OriginalJournalEntryNotFound",
                                message: "Cannot process sales return because the original sales invoice's posted COGS journal entry was not found.");
                        }
                    }

                    var returnRevRequest = SalesPostingBuilder.BuildSalesReturnRevenueRequest(
                        salesReturn,
                        exchangeValueApplied,
                        replacementInvoice?.InvoiceNumber,
                        timestampUtc,
                        performedByUserId);
                    if (returnRevRequest is not null)
                    {
                        var returnRevResult = await _postingEngine.PostAsync(returnRevRequest, cancellationToken);
                        if (!returnRevResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure<Guid>(returnRevResult);
                        }
                    }

                    var returnCogsRequest = SalesPostingBuilder.BuildSalesReturnCogsReversalRequest(
                        salesReturn,
                        timestampUtc,
                        performedByUserId);
                    if (returnCogsRequest is not null)
                    {
                        var returnCogsResult = await _postingEngine.PostAsync(returnCogsRequest, cancellationToken);
                        if (!returnCogsResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure<Guid>(returnCogsResult);
                        }
                    }

                    if (replacementInvoice is not null)
                    {
                        var replacementError = await PostSalesInvoiceEntriesAsync(
                            replacementInvoice,
                            replacementPayment,
                            timestampUtc,
                            performedByUserId,
                            cancellationToken);
                        if (replacementError is not null)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapToGeneric<Guid>(replacementError);
                        }
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return SalesResult<Guid>.Success(salesReturn.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Conflict("ConcurrencyConflict");
            }
            catch (DbUpdateException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateFailure<Guid>("CreateAndApproveReturn", ex);
            }
            catch (OriginalCostUnavailableException origEx)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Conflict("OriginalCostUnavailable", null, origEx.Message);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return SalesResult<Guid>.Validation(new SalesError("ReturnFailed", null, ex.Message));
            }
            catch (DbException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CreateAndApproveReturn", ex);
                return SalesResult<Guid>.Failure("SalesPersistenceFailure");
            }
        }
    }

    // --- Operational Customer Statement (UD-07: voided payments shown clearly, zero balance impact) ---

    public async Task<SalesResult<CustomerStatementResult>> GetCustomerStatementAsync(
        CustomerStatementCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var customer = await _dbContext.Customers.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == criteria.CustomerId, cancellationToken);
            if (customer is null)
            {
                return SalesResult<CustomerStatementResult>.NotFound("CustomerNotFound");
            }

            var invoices = await _dbContext.SalesInvoices.AsNoTracking()
                .Where(i => i.CustomerId == customer.Id && i.Status == SalesInvoiceStatus.Approved)
                .ToListAsync(cancellationToken);

            var payments = await _dbContext.SalesPayments.AsNoTracking()
                .Where(p => p.CustomerId == customer.Id)
                .ToListAsync(cancellationToken);

            var returns = await _dbContext.SalesReturns.AsNoTracking()
                .Where(r => r.CustomerId == customer.Id && r.Status == SalesReturnStatus.Approved)
                .ToListAsync(cancellationToken);

            var creditEntries = await _dbContext.CustomerCreditEntries.AsNoTracking()
                .Where(e => e.CustomerId == customer.Id)
                .OrderBy(e => e.OccurredAtUtc)
                .ToListAsync(cancellationToken);

            var timeline = new List<(DateOnly Date, DateTimeOffset At, string DocNo, CustomerStatementEntryType Type, string Status, bool IsVoided, decimal Debit, decimal Credit, string? Notes)>();

            foreach (var inv in invoices)
            {
                timeline.Add((inv.InvoiceDate, inv.ApprovedAtUtc ?? inv.CreatedAtUtc, inv.InvoiceNumber, CustomerStatementEntryType.SalesInvoice, "Approved", false, inv.FinalTotal, 0m, inv.Notes));
            }

            foreach (var pay in payments)
            {
                var isVoided = pay.Status == SalesPaymentStatus.Voided;
                var statusLabel = isVoided ? "Voided" : "Active";
                var note = isVoided && pay.VoidReason is not null
                    ? $"Voided: {pay.VoidReason}"
                    : pay.Notes;
                // UD-07: Voided payments stay visible marked Voided, with zero debit/credit impact on running balance.
                timeline.Add((pay.PaymentDate, pay.CreatedAtUtc, pay.PaymentNumber, CustomerStatementEntryType.CustomerPayment, statusLabel, isVoided, 0m, pay.TotalAmount, note));
            }

            foreach (var ret in returns)
            {
                if (ret.BalanceReductionAmount > 0m)
                {
                    timeline.Add((ret.ReturnDate, ret.ApprovedAtUtc ?? ret.CreatedAtUtc, ret.ReturnNumber, CustomerStatementEntryType.SalesReturn, "Approved", false, 0m, ret.BalanceReductionAmount, ret.Reason));
                }
            }

            // CRITICAL-01: Show Exchange Offset distinctly on replacement invoices without fabricating a cash payment or CustomerCreditEntry.
            var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
                invoices.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                cancellationToken);
            var returnNumbersById = returns.ToDictionary(r => r.Id, r => r.ReturnNumber);
            foreach (var inv in invoices)
            {
                if (inv.ExchangeForReturnId.HasValue
                    && exchangeOffsets.TryGetValue(inv.Id, out var offset)
                    && offset > 0m)
                {
                    var sourceReturnNumber = returnNumbersById.GetValueOrDefault(inv.ExchangeForReturnId.Value, string.Empty);
                    var note = string.IsNullOrEmpty(sourceReturnNumber)
                        ? $"Exchange offset applied to {inv.InvoiceNumber}"
                        : $"Exchange offset from {sourceReturnNumber} applied to {inv.InvoiceNumber}";
                    timeline.Add((inv.InvoiceDate, (inv.ApprovedAtUtc ?? inv.CreatedAtUtc).AddTicks(1), inv.InvoiceNumber, CustomerStatementEntryType.ExchangeOffset, "Applied", false, 0m, offset, note));
                }
            }

            var ordered = timeline
                .OrderBy(x => x.Date)
                .ThenBy(x => x.At)
                .ThenBy(x => x.DocNo)
                .ToList();

            decimal openingBalance = 0m;
            decimal runningBalance = 0m;
            var rows = new List<CustomerStatementRow>();

            foreach (var item in ordered)
            {
                var delta = item.IsVoided ? 0m : item.Debit - item.Credit;
                if (criteria.FromDate.HasValue && item.Date < criteria.FromDate.Value)
                {
                    openingBalance += delta;
                    runningBalance = openingBalance;
                    continue;
                }

                if (criteria.ToDate.HasValue && item.Date > criteria.ToDate.Value)
                {
                    continue;
                }

                runningBalance += delta;
                rows.Add(new CustomerStatementRow(
                    item.Date,
                    item.At,
                    item.DocNo,
                    item.Type,
                    item.Status,
                    item.IsVoided,
                    item.Debit,
                    item.Credit,
                    runningBalance,
                    item.Notes));
            }

            var currentOutstanding = await ComputeCustomerOutstandingAsync(customer.Id, cancellationToken);
            var creditBalance = creditEntries.Sum(e => e.SignedAmount);

            var creditResults = creditEntries.Select(e => new CustomerCreditEntryResult(
                e.Id,
                e.CustomerId,
                e.EntryType,
                e.Direction,
                e.Amount,
                e.SignedAmount,
                e.SalesReturnId,
                e.SalesPaymentId,
                e.SalesInvoiceId,
                e.Notes,
                e.OccurredAtUtc,
                e.PerformedByUserId)).ToList();

            return SalesResult<CustomerStatementResult>.Success(new CustomerStatementResult(
                customer.Id,
                customer.Name,
                customer.CreditLimit,
                openingBalance,
                currentOutstanding,
                customer.CalculateAvailableCredit(currentOutstanding),
                creditBalance,
                rows,
                creditResults));
        }
        catch (OperationCanceledException)
        {
            return SalesResult<CustomerStatementResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetCustomerStatement", ex);
            return SalesResult<CustomerStatementResult>.Failure("SalesPersistenceFailure");
        }
    }

    // --- Private Helpers ---

    private async Task<IReadOnlyList<VariantUnitOptionResult>> LoadAvailableVariantUnitsAsync(
        Guid productVariantId,
        CancellationToken cancellationToken)
    {
        return await (
            from vu in _dbContext.ProductVariantUnits.AsNoTracking()
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
            where vu.ProductVariantId == productVariantId && vu.IsActive && u.IsActive
            orderby vu.IsBaseUnit descending, vu.ConversionFactor, u.Name
            select new VariantUnitOptionResult(
                vu.UnitOfMeasureId,
                u.Name,
                u.Symbol,
                u.AllowFractions,
                vu.ConversionFactor,
                vu.SellingPrice,
                vu.Barcode,
                vu.IsBaseUnit,
                vu.IsDefaultSalesUnit,
                vu.IsDefaultPurchaseUnit))
            .ToListAsync(cancellationToken);
    }

    private async Task<SalesResult<List<SalesInvoiceLine>>> BuildInvoiceLinesAsync(
        Guid invoiceId,
        IReadOnlyList<SalesInvoiceLineInput> lineInputs,
        CancellationToken cancellationToken)
    {
        var variantIds = lineInputs.Select(l => l.ProductVariantId).Distinct().ToList();
        var variants = await _dbContext.ProductVariants.AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new
            {
                v.Id,
                ProductId = EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                ProductName = v.Product!.Name,
                v.Sku,
                v.SellingPrice,
                IsActive = v.Product.IsActive && v.IsActive
            })
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        var unitRows = await (
            from vu in _dbContext.ProductVariantUnits.AsNoTracking()
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
            where variantIds.Contains(vu.ProductVariantId) && vu.IsActive && u.IsActive
            select new
            {
                vu.ProductVariantId,
                vu.UnitOfMeasureId,
                UnitName = u.Name,
                vu.ConversionFactor,
                vu.SellingPrice,
                u.AllowFractions
            })
            .ToListAsync(cancellationToken);

        var unitsByKey = unitRows.ToDictionary(u => (u.ProductVariantId, u.UnitOfMeasureId));

        var built = new List<SalesInvoiceLine>(lineInputs.Count);
        foreach (var lineInput in lineInputs)
        {
            if (!variants.TryGetValue(lineInput.ProductVariantId, out var variant))
            {
                return SalesResult<List<SalesInvoiceLine>>.NotFound("VariantNotFound", nameof(lineInput.ProductVariantId));
            }

            if (!variant.IsActive)
            {
                return SalesResult<List<SalesInvoiceLine>>.Validation(new SalesError(
                    "VariantInactive",
                    nameof(lineInput.ProductVariantId),
                    $"SKU '{variant.Sku}' is inactive and cannot be sold."));
            }

            Guid? unitOfMeasureId = null;
            string? unitNameSnapshot = null;
            decimal conversionFactor = 1m;
            decimal resolvedSellingPrice = variant.SellingPrice;

            if (lineInput.UnitOfMeasureId.HasValue)
            {
                if (!unitsByKey.TryGetValue((lineInput.ProductVariantId, lineInput.UnitOfMeasureId.Value), out var vu))
                {
                    return SalesResult<List<SalesInvoiceLine>>.Validation(new SalesError(
                        "InvalidVariantUnit",
                        nameof(lineInput.UnitOfMeasureId),
                        $"The selected unit is not active for SKU '{variant.Sku}'."));
                }

                if (!vu.AllowFractions && lineInput.Quantity != decimal.Truncate(lineInput.Quantity))
                {
                    return SalesResult<List<SalesInvoiceLine>>.Validation(new SalesError(
                        "FractionalQuantityNotAllowed",
                        nameof(lineInput.Quantity),
                        $"Fractional quantities are not allowed for unit '{vu.UnitName}'."));
                }

                unitOfMeasureId = vu.UnitOfMeasureId;
                unitNameSnapshot = vu.UnitName;
                conversionFactor = vu.ConversionFactor;
                resolvedSellingPrice = vu.SellingPrice;
            }

            var unitPrice = lineInput.UnitPrice ?? resolvedSellingPrice;
            built.Add(SalesInvoiceLine.Create(
                invoiceId,
                variant.ProductId,
                variant.Id,
                variant.Sku,
                variant.ProductName,
                lineInput.Quantity,
                unitPrice,
                lineInput.LineDiscountType,
                lineInput.LineDiscountValue,
                unitOfMeasureId,
                unitNameSnapshot,
                conversionFactor));
        }

        return SalesResult<List<SalesInvoiceLine>>.Success(built);
    }

    private async Task<SalesResult> ValidateCustomerCreditUnderLockAsync(
        Guid customerId,
        decimal unpaidAmount,
        decimal creditPaymentAmount,
        CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null)
        {
            return SalesResult.NotFound("CustomerNotFound");
        }

        if (!customer.IsActive)
        {
            return SalesResult.Validation(new SalesError("CustomerInactive", nameof(customerId), "Inactive customer cannot complete sales."));
        }

        if (unpaidAmount > 0m)
        {
            var currentOutstanding = await ComputeCustomerOutstandingAsync(customerId, cancellationToken);
            if (!customer.CanIncurDebt(currentOutstanding, unpaidAmount))
            {
                return SalesResult.CreditLimitExceeded(unpaidAmount, customer.CalculateAvailableCredit(currentOutstanding));
            }
        }

        if (creditPaymentAmount > 0m)
        {
            var availableCreditBalance = await ComputeCustomerCreditBalanceAsync(customerId, cancellationToken);
            if (creditPaymentAmount > availableCreditBalance)
            {
                return SalesResult.InsufficientCustomerCredit(creditPaymentAmount, availableCreditBalance);
            }
        }

        return SalesResult.Success();
    }

    private async Task<SalesResult> DeductStockForInvoiceAsync(
        Guid warehouseId,
        SalesInvoice invoice,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var variantIds = invoice.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
        var balances = await _dbContext.StockBalances
            .Where(b => b.WarehouseId == warehouseId && variantIds.Contains(b.ProductVariantId))
            .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

        foreach (var line in invoice.Lines)
        {
            if (!balances.TryGetValue(line.ProductVariantId, out var balance))
            {
                return SalesResult.InsufficientStock(line.SkuSnapshot, line.BaseQuantity, 0m);
            }

            if (line.BaseQuantity > balance.QuantityOnHand)
            {
                return SalesResult.InsufficientStock(line.SkuSnapshot, line.BaseQuantity, balance.QuantityOnHand);
            }

            StockMovementCostResult costResult;
            try
            {
                costResult = balance.ApplyDecreaseAtCurrentMwac(line.BaseQuantity, timestampUtc);
            }
            catch (InvalidInventoryCostStateException costStateEx)
            {
                return SalesResult.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
            }
            catch (NegativeInventoryValueException negValEx)
            {
                return SalesResult.Conflict("InventoryValueWouldBecomeNegative", null, negValEx.Message);
            }

            line.RecordCogsAmount(costResult.TotalCost);
            var movement = StockMovement.CreateSalesIssue(
                warehouseId,
                line.ProductId,
                line.ProductVariantId,
                line.SkuSnapshot,
                line.BaseQuantity,
                costResult.BalanceAfter,
                invoice.Id,
                timestampUtc,
                performedByUserId,
                reason: $"Sales invoice {invoice.InvoiceNumber}",
                cost: costResult);
            _dbContext.StockMovements.Add(movement);
        }

        return SalesResult.Success();
    }

    private SalesPayment RecordPaymentAndCreditUsage(
        Guid invoiceId,
        Guid? customerId,
        DateOnly paymentDate,
        IReadOnlyList<PaymentMethodAllocationInput> methodInputs,
        string? notes,
        DateTimeOffset timestampUtc,
        string performedByUserId)
    {
        var paymentId = Guid.NewGuid();
        var methodLines = methodInputs
            .Select(m => SalesPaymentMethodLine.Create(paymentId, m.PaymentMethod, m.Amount, m.ReferenceNumber))
            .ToList();

        var payment = SalesPayment.Create(
            paymentId,
            SalesPayment.GeneratePaymentNumber(paymentId, timestampUtc),
            invoiceId,
            customerId,
            paymentDate,
            timestampUtc,
            performedByUserId,
            methodLines,
            notes);

        _dbContext.SalesPayments.Add(payment);

        if (customerId.HasValue && payment.CustomerCreditAmount > 0m)
        {
            _dbContext.CustomerCreditEntries.Add(CustomerCreditEntry.CreatePaymentUsage(
                customerId.Value,
                payment.CustomerCreditAmount,
                payment.Id,
                invoiceId,
                timestampUtc,
                performedByUserId,
                notes: $"Applied to payment {payment.PaymentNumber}"));
        }

        return payment;
    }

    private async Task<decimal> ComputeCustomerOutstandingAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var map = await ComputeCustomerDebtAndCreditMapAsync([customerId], cancellationToken);
        return map.TryGetValue(customerId, out var summary) ? summary.Outstanding : 0m;
    }

    private async Task<decimal> ComputeCustomerCreditBalanceAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var map = await ComputeCustomerDebtAndCreditMapAsync([customerId], cancellationToken);
        return map.TryGetValue(customerId, out var summary) ? summary.CreditBalance : 0m;
    }

    private async Task<Dictionary<Guid, (decimal Outstanding, decimal CreditBalance)>> ComputeCustomerDebtAndCreditMapAsync(
        IReadOnlyList<Guid> customerIds,
        CancellationToken cancellationToken)
    {
        if (customerIds.Count == 0)
        {
            return [];
        }

        var invoices = await _dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.CustomerId.HasValue && customerIds.Contains(i.CustomerId.Value) && i.Status == SalesInvoiceStatus.Approved)
            .Select(i => new { i.Id, CustomerId = i.CustomerId!.Value, i.FinalTotal, i.ExchangeForReturnId })
            .ToListAsync(cancellationToken);

        var invoiceIds = invoices.Select(i => i.Id).ToList();

        var paidByInvoice = await _dbContext.SalesPayments.AsNoTracking()
            .Where(p => invoiceIds.Contains(p.SalesInvoiceId) && p.Status == SalesPaymentStatus.Active)
            .GroupBy(p => p.SalesInvoiceId)
            .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.TotalAmount) })
            .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

        var returnedByInvoice = await _dbContext.SalesReturns.AsNoTracking()
            .Where(r => invoiceIds.Contains(r.SalesInvoiceId) && r.Status == SalesReturnStatus.Approved)
            .GroupBy(r => r.SalesInvoiceId)
            .Select(g => new { InvoiceId = g.Key, Total = g.Sum(r => r.BalanceReductionAmount) })
            .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

        var exchangeOffsets = await ComputeExchangeOffsetsByInvoiceAsync(
            invoices.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
            cancellationToken);

        var outstandingByCustomer = new Dictionary<Guid, decimal>();
        foreach (var inv in invoices)
        {
            var remaining = Math.Max(
                0m,
                inv.FinalTotal
                    - returnedByInvoice.GetValueOrDefault(inv.Id, 0m)
                    - paidByInvoice.GetValueOrDefault(inv.Id, 0m)
                    - exchangeOffsets.GetValueOrDefault(inv.Id, 0m));
            outstandingByCustomer[inv.CustomerId] = outstandingByCustomer.GetValueOrDefault(inv.CustomerId, 0m) + remaining;
        }

        var creditEntries = await _dbContext.CustomerCreditEntries.AsNoTracking()
            .Where(e => customerIds.Contains(e.CustomerId))
            .Select(e => new { e.CustomerId, e.Direction, e.Amount })
            .ToListAsync(cancellationToken);

        var creditByCustomer = new Dictionary<Guid, decimal>();
        foreach (var entry in creditEntries)
        {
            var signed = entry.Direction == CustomerCreditDirection.Credit ? entry.Amount : -entry.Amount;
            creditByCustomer[entry.CustomerId] = creditByCustomer.GetValueOrDefault(entry.CustomerId, 0m) + signed;
        }

        var result = new Dictionary<Guid, (decimal Outstanding, decimal CreditBalance)>();
        foreach (var customerId in customerIds)
        {
            result[customerId] = (
                outstandingByCustomer.GetValueOrDefault(customerId, 0m),
                creditByCustomer.GetValueOrDefault(customerId, 0m));
        }

        return result;
    }

    /// <summary>
    /// Derives ExchangeOffsetApplied = Min(ApprovedSalesReturn.TotalReturnAmount, ReplacementInvoice.FinalTotal)
    /// strictly from bidirectionally verified approved SalesReturns (CRITICAL-01).
    /// Never creates a fake cash payment or CustomerCreditEntry and never double-counts.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> ComputeExchangeOffsetsByInvoiceAsync(
        IReadOnlyList<(Guid InvoiceId, Guid? ExchangeForReturnId, decimal FinalTotal)> invoices,
        CancellationToken cancellationToken)
    {
        var exchangeCandidates = invoices
            .Where(i => i.ExchangeForReturnId.HasValue)
            .ToList();

        if (exchangeCandidates.Count == 0)
        {
            return [];
        }

        var returnIds = exchangeCandidates.Select(i => i.ExchangeForReturnId!.Value).Distinct().ToList();
        var approvedReturns = await _dbContext.SalesReturns.AsNoTracking()
            .Where(r => returnIds.Contains(r.Id)
                && r.Status == SalesReturnStatus.Approved
                && r.ReturnType == SalesReturnType.Exchange
                && r.ExchangeSalesInvoiceId.HasValue)
            .Select(r => new { r.Id, r.ExchangeSalesInvoiceId, r.TotalReturnAmount })
            .ToDictionaryAsync(r => r.Id, cancellationToken);

        var offsets = new Dictionary<Guid, decimal>();
        foreach (var inv in exchangeCandidates)
        {
            if (approvedReturns.TryGetValue(inv.ExchangeForReturnId!.Value, out var salesReturn)
                && salesReturn.ExchangeSalesInvoiceId == inv.InvoiceId)
            {
                offsets[inv.InvoiceId] = Math.Min(salesReturn.TotalReturnAmount, inv.FinalTotal);
            }
        }

        return offsets;
    }

    private static SalesInvoicePaymentState ResolvePaymentState(decimal netPayable, decimal remainingBalance, decimal activePaid)
    {
        if (netPayable == 0m || remainingBalance == 0m)
        {
            return SalesInvoicePaymentState.Paid;
        }

        return activePaid > 0m ? SalesInvoicePaymentState.PartiallyPaid : SalesInvoicePaymentState.Unpaid;
    }

    private async Task<Guid?> ResolveDefaultWarehouseIdAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.Warehouses.AsNoTracking()
            .Where(w => w.IsDefault && w.IsActive)
            .Select(w => (Guid?)w.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<(Guid? WarehouseId, string? ErrorCode)> ResolveActiveWarehouseIdAsync(
        Guid? requestedWarehouseId,
        CancellationToken cancellationToken)
    {
        if (!requestedWarehouseId.HasValue || requestedWarehouseId.Value == Guid.Empty)
        {
            var defaultId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            return defaultId.HasValue
                ? (defaultId.Value, null)
                : (null, "DefaultWarehouseMissing");
        }

        var warehouse = await _dbContext.Warehouses.AsNoTracking()
            .Where(w => w.Id == requestedWarehouseId.Value)
            .Select(w => new { w.Id, w.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (warehouse is null)
        {
            return (null, "WarehouseNotFound");
        }

        if (!warehouse.IsActive)
        {
            return (null, "WarehouseInactive");
        }

        return (warehouse.Id, null);
    }

    private Task<SalesResult> AcquireCustomerLockAsync(IDbContextTransaction transaction, Guid customerId, CancellationToken cancellationToken)
        => AcquireAppLockAsync(transaction, $"ClothingStoreERP:Sales:Customer:{customerId:N}", cancellationToken);

    private Task<SalesResult> AcquireInvoiceLockAsync(IDbContextTransaction transaction, Guid invoiceId, CancellationToken cancellationToken)
        => AcquireAppLockAsync(transaction, $"ClothingStoreERP:Sales:Invoice:{invoiceId:N}", cancellationToken);

    private async Task<SalesResult> AcquireVariantLocksAsync(
        IDbContextTransaction transaction,
        Guid warehouseId,
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        foreach (var variantId in variantIds.Distinct().OrderBy(id => id))
        {
            var res = await AcquireAppLockAsync(
                transaction,
                $"ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}",
                cancellationToken);
            if (res.Outcome != SalesOutcome.Succeeded)
            {
                return res;
            }
        }

        return SalesResult.Success();
    }

    private async Task<SalesResult> AcquireAppLockAsync(
        IDbContextTransaction transaction,
        string resourceName,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return SalesResult.Failure("LockFailed", "SQL Server transaction is required for sales locking.");
        }

        await using var command = sqlConnection.CreateCommand();
        command.Transaction = sqlTransaction;
        // Give SqlCommand headroom above sp_getapplock @LockTimeout so SQL Server returns -1 cleanly instead of raising Error -2.
        command.CommandTimeout = (AppLockTimeoutMs / 1000) + 15;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @lockTimeout;
            SELECT @result;
            """;
        command.Parameters.Add(new SqlParameter("@resource", resourceName));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        return rawResult is int code && code >= 0
            ? SalesResult.Success()
            : SalesResult.Conflict("LockTimeout", null, "Could not acquire lock due to concurrent activity. Please retry.");
    }

    private async Task<IDbContextTransaction?> TryBeginTransactionAsync(string operation, CancellationToken cancellationToken)
    {
        try
        {
            return await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogPersistenceFailure($"{operation}.BeginTransaction", ex);
            return null;
        }
    }

    private static async Task RollbackSafelyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch
        {
            // Ignore rollback exceptions during failure cleanup.
        }
    }

    internal static (bool Succeeded, decimal KnownOriginalInvoiceCogs) ValidateOriginalLineCostsForReturn(
        IEnumerable<SalesInvoiceLine> invoiceLines,
        IReadOnlySet<Guid> returnedLineIds)
    {
        decimal originalInvoiceCogs = 0m;
        foreach (var origInvLine in invoiceLines)
        {
            if (!origInvLine.CogsAmount.HasValue)
            {
                if (returnedLineIds.Contains(origInvLine.Id))
                {
                    return (false, 0m);
                }

                continue;
            }

            originalInvoiceCogs += origInvLine.CogsAmount.Value;
        }

        return (true, originalInvoiceCogs);
    }

    internal static bool RequiresCustomerCreditValidation(
        bool hasCustomer,
        decimal unpaidDifference,
        decimal replacementCreditPaid) =>
        hasCustomer && (unpaidDifference > 0m || replacementCreditPaid > 0m);

    internal static SaleType ResolveReplacementInvoiceSaleType(
        bool hasCustomer,
        SaleType originalSaleType,
        decimal unpaidDifference)
    {
        if (!hasCustomer)
        {
            return SaleType.Cash;
        }

        return unpaidDifference > 0m ? SaleType.Credit : originalSaleType;
    }

    internal static bool CanVoidWalkInPayment(
        decimal activePaidBeforeVoid,
        decimal paymentAmountToVoid,
        decimal approvedCashRefunded)
    {
        var activePaidAfterVoid = MoneyValidation.Round2(activePaidBeforeVoid - paymentAmountToVoid);
        return activePaidAfterVoid >= MoneyValidation.Round2(approvedCashRefunded);
    }

    internal SalesResult MapDbUpdateFailure(string operation, DbUpdateException exception)
    {
        LogPersistenceFailure(operation, exception);
        return SalesResult.Conflict("ConcurrencyConflict", null, "A uniqueness or persistence conflict occurred.");
    }

    internal SalesResult<T> MapDbUpdateFailure<T>(string operation, DbUpdateException exception)
    {
        LogPersistenceFailure(operation, exception);
        return SalesResult<T>.Conflict("ConcurrencyConflict", null, "A uniqueness or persistence conflict occurred.");
    }

    private async Task<bool> IsSalesAccountingActiveAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.AccountingSettings
            .AsNoTracking()
            .AnyAsync(s => s.Id == AccountingSettings.SingletonId && s.CutoverDate != null, cancellationToken);
    }

    private async Task<SalesResult?> PostSalesInvoiceEntriesAsync(
        SalesInvoice invoice,
        SalesPayment? initialPayment,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var revRequest = SalesPostingBuilder.BuildInvoiceRevenueRequest(invoice, timestampUtc, performedByUserId);
        if (revRequest is not null)
        {
            var revResult = await _postingEngine.PostAsync(revRequest, cancellationToken);
            if (!revResult.Succeeded)
            {
                return MapPostingFailure(revResult);
            }
        }

        var cogsRequest = SalesPostingBuilder.BuildInvoiceCogsRequest(invoice, timestampUtc, performedByUserId);
        if (cogsRequest is not null)
        {
            var cogsResult = await _postingEngine.PostAsync(cogsRequest, cancellationToken);
            if (!cogsResult.Succeeded)
            {
                return MapPostingFailure(cogsResult);
            }
        }

        if (initialPayment is not null)
        {
            var payRequest = SalesPostingBuilder.BuildSalesPaymentRequest(
                initialPayment,
                invoice.InvoiceNumber,
                timestampUtc,
                performedByUserId);
            if (payRequest is not null)
            {
                var payResult = await _postingEngine.PostAsync(payRequest, cancellationToken);
                if (!payResult.Succeeded)
                {
                    return MapPostingFailure(payResult);
                }
            }
        }

        return null;
    }

    private static SalesResult MapPostingFailure(PostingResult postingResult)
    {
        if (postingResult.Outcome == PostingOutcome.Cancelled)
        {
            return SalesResult.Cancelled();
        }

        var errors = (postingResult.Errors ?? [])
            .Select(e => new SalesError(e.Code, e.Field, e.Message))
            .ToArray();

        return postingResult.Outcome switch
        {
            PostingOutcome.ValidationFailed => SalesResult.Validation(errors),
            PostingOutcome.NotFound => new SalesResult(SalesOutcome.NotFound, errors),
            PostingOutcome.PeriodClosed or
            PostingOutcome.BeforeCutoverDate or
            PostingOutcome.DuplicatePosting or
            PostingOutcome.AccountMappingMissing or
            PostingOutcome.AccountInactiveOrNonPostable or
            PostingOutcome.AlreadyReversed or
            PostingOutcome.Conflict => new SalesResult(SalesOutcome.Conflict, errors),
            _ => new SalesResult(SalesOutcome.Failure, errors)
        };
    }

    private static SalesResult<T> MapPostingFailure<T>(PostingResult postingResult)
    {
        var nonGeneric = MapPostingFailure(postingResult);
        return MapToGeneric<T>(nonGeneric);
    }

    private static SalesResult<T> MapToGeneric<T>(SalesResult source) =>
        new(source.Outcome, default, source.Errors);

    private void LogPersistenceFailure(string operation, Exception exception)
    {
        _logger.LogError(exception, "Sales persistence operation {Operation} failed.", operation);
    }
}
