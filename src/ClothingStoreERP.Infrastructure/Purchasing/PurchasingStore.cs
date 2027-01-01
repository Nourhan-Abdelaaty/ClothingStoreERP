using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Purchasing;

internal sealed class PurchasingStore : IPurchasingStore
{
    private const int AppLockTimeoutMs = 30000;

    private readonly ApplicationDbContext _dbContext;
    private readonly IAccountingPostingEngine _postingEngine;
    private readonly ILogger<PurchasingStore> _logger;

    public PurchasingStore(
        ApplicationDbContext dbContext,
        IAccountingPostingEngine postingEngine,
        ILogger<PurchasingStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _postingEngine = postingEngine;
        _logger = logger;
    }

    // --- Suppliers ---

    public async Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(
        SupplierSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.Suppliers.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(criteria.Name))
            {
                var nameFilter = criteria.Name.Trim();
                query = query.Where(s => s.Name.Contains(nameFilter));
            }

            if (criteria.IsActive.HasValue)
            {
                var isActive = criteria.IsActive.Value;
                query = query.Where(s => s.IsActive == isActive);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderBy(s => s.Name)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(s => new SupplierResult(
                    s.Id,
                    s.Name,
                    s.Phone,
                    s.Email,
                    s.Address,
                    s.Notes,
                    s.IsActive,
                    s.CreatedAtUtc,
                    s.CreatedByUserId,
                    s.UpdatedAtUtc,
                    s.UpdatedByUserId))
                .ToListAsync(cancellationToken);

            return PurchasingResult<PagedResult<SupplierResult>>.Success(
                new PagedResult<SupplierResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchSuppliers", exception);
            return PurchasingResult<PagedResult<SupplierResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<SupplierResult>> GetSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .AsNoTracking()
                .Where(s => s.Id == supplierId)
                .Select(s => new SupplierResult(
                    s.Id,
                    s.Name,
                    s.Phone,
                    s.Email,
                    s.Address,
                    s.Notes,
                    s.IsActive,
                    s.CreatedAtUtc,
                    s.CreatedByUserId,
                    s.UpdatedAtUtc,
                    s.UpdatedByUserId))
                .SingleOrDefaultAsync(cancellationToken);

            return supplier is null
                ? PurchasingResult<SupplierResult>.NotFound("SupplierNotFound")
                : PurchasingResult<SupplierResult>.Success(supplier);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetSupplier", exception);
            return PurchasingResult<SupplierResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<Guid>> CreateSupplierAsync(
        CreateSupplierInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var comparisonKey = input.Name.Trim().ToUpperInvariant();
            var exists = await _dbContext.Suppliers
                .AsNoTracking()
                .AnyAsync(
                    s => EF.Property<string>(s, PurchasingModelConstants.NormalizedNameColumn) == comparisonKey,
                    cancellationToken);

            if (exists)
            {
                return PurchasingResult<Guid>.Conflict("DuplicateSupplierName", nameof(input.Name));
            }

            var supplier = Supplier.Create(
                input.Name,
                timestampUtc,
                performedByUserId,
                input.Phone,
                input.Email,
                input.Address,
                input.Notes);

            _dbContext.Suppliers.Add(supplier);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return PurchasingResult<Guid>.Success(supplier.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult<Guid>.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapNonSuccessResult<Guid>(MapDbUpdateException("CreateSupplier", exception));
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CreateSupplier", exception);
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult> UpdateSupplierAsync(
        UpdateSupplierInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .SingleOrDefaultAsync(s => s.Id == input.SupplierId, cancellationToken);

            if (supplier is null)
            {
                return PurchasingResult.NotFound("SupplierNotFound");
            }

            var comparisonKey = input.Name.Trim().ToUpperInvariant();
            var duplicate = await _dbContext.Suppliers
                .AsNoTracking()
                .AnyAsync(
                    s => s.Id != input.SupplierId
                        && EF.Property<string>(s, PurchasingModelConstants.NormalizedNameColumn) == comparisonKey,
                    cancellationToken);

            if (duplicate)
            {
                return PurchasingResult.Conflict("DuplicateSupplierName", nameof(input.Name));
            }

            supplier.UpdateDetails(
                input.Name,
                timestampUtc,
                performedByUserId,
                input.Phone,
                input.Email,
                input.Address,
                input.Notes);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return PurchasingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("UpdateSupplier", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("UpdateSupplier", exception);
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult> SetSupplierActiveStateAsync(
        Guid supplierId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .SingleOrDefaultAsync(s => s.Id == supplierId, cancellationToken);

            if (supplier is null)
            {
                return PurchasingResult.NotFound("SupplierNotFound");
            }

            if (isActive)
            {
                supplier.Activate(timestampUtc, performedByUserId);
            }
            else
            {
                supplier.Deactivate(timestampUtc, performedByUserId);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return PurchasingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("SetSupplierActiveState", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("SetSupplierActiveState", exception);
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }
    }

    // --- Purchase Invoices ---

    public async Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(
        PurchaseInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query =
                from invoice in _dbContext.PurchaseInvoices.AsNoTracking()
                join supplier in _dbContext.Suppliers.AsNoTracking()
                    on invoice.SupplierId equals supplier.Id
                join warehouse in _dbContext.Warehouses.AsNoTracking()
                    on invoice.WarehouseId equals warehouse.Id into warehouses
                from warehouse in warehouses.DefaultIfEmpty()
                select new { invoice, supplier, WarehouseCode = warehouse != null ? warehouse.Code : null, WarehouseName = warehouse != null ? warehouse.Name : null };

            if (criteria.WarehouseId.HasValue && criteria.WarehouseId.Value != Guid.Empty)
            {
                var filterWhId = criteria.WarehouseId.Value;
                query = query.Where(x => x.invoice.WarehouseId == filterWhId);
            }

            if (criteria.SupplierId.HasValue)
            {
                var supplierId = criteria.SupplierId.Value;
                query = query.Where(x => x.invoice.SupplierId == supplierId);
            }

            if (criteria.Status.HasValue)
            {
                var status = criteria.Status.Value;
                query = query.Where(x => x.invoice.Status == status);
            }

            if (!string.IsNullOrWhiteSpace(criteria.InvoiceNumber))
            {
                var invNum = criteria.InvoiceNumber.Trim();
                query = query.Where(x => x.invoice.InvoiceNumber.Contains(invNum));
            }

            if (!string.IsNullOrWhiteSpace(criteria.SupplierInvoiceNumber))
            {
                var supNum = criteria.SupplierInvoiceNumber.Trim();
                query = query.Where(x => x.invoice.SupplierInvoiceNumber != null && x.invoice.SupplierInvoiceNumber.Contains(supNum));
            }

            if (criteria.FromDate.HasValue)
            {
                var from = criteria.FromDate.Value;
                query = query.Where(x => x.invoice.InvoiceDate >= from);
            }

            if (criteria.ToDate.HasValue)
            {
                var to = criteria.ToDate.Value;
                query = query.Where(x => x.invoice.InvoiceDate <= to);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var pageRows = await query
                .OrderByDescending(x => x.invoice.InvoiceDate)
                .ThenByDescending(x => x.invoice.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(x => new
                {
                    x.invoice.Id,
                    x.invoice.InvoiceNumber,
                    x.invoice.SupplierInvoiceNumber,
                    x.invoice.SupplierId,
                    SupplierName = x.supplier.Name,
                    x.invoice.InvoiceDate,
                    x.invoice.Status,
                    x.invoice.FinalTotal,
                    x.invoice.Currency,
                    LineCount = x.invoice.Lines.Count,
                    x.invoice.CreatedAtUtc,
                    x.invoice.ApprovedAtUtc,
                    x.invoice.WarehouseId,
                    x.WarehouseCode,
                    x.WarehouseName
                })
                .ToListAsync(cancellationToken);

            var invoiceIds = pageRows.Select(r => r.Id).ToList();
            Dictionary<Guid, decimal> returnedByInvoice;
            Dictionary<Guid, decimal> paidByInvoice;
            Dictionary<Guid, decimal> creditSettledByInvoice;
            Dictionary<Guid, decimal> returnCreditsByInvoice;

            if (invoiceIds.Count == 0)
            {
                returnedByInvoice = [];
                paidByInvoice = [];
                creditSettledByInvoice = [];
                returnCreditsByInvoice = [];
            }
            else
            {
                returnedByInvoice = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => invoiceIds.Contains(r.PurchaseInvoiceId) && r.Status == PurchaseReturnStatus.Approved)
                    .GroupBy(r => r.PurchaseInvoiceId)
                    .Select(g => new { InvoiceId = g.Key, Total = g.Sum(r => r.TotalReturnAmount) })
                    .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

                paidByInvoice = await _dbContext.SupplierPayments
                    .AsNoTracking()
                    .Where(p => invoiceIds.Contains(p.PurchaseInvoiceId) && p.Status == SupplierPaymentStatus.Active)
                    .GroupBy(p => p.PurchaseInvoiceId)
                    .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.Amount) })
                    .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

                creditSettledByInvoice = await _dbContext.SupplierCreditEntries
                    .AsNoTracking()
                    .Where(c => c.EntryType == SupplierCreditEntryType.InvoiceSettlement
                                && c.PurchaseInvoiceId != null
                                && invoiceIds.Contains(c.PurchaseInvoiceId.Value))
                    .GroupBy(c => c.PurchaseInvoiceId!.Value)
                    .Select(g => new { InvoiceId = g.Key, Total = g.Sum(c => c.Amount) })
                    .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

                returnCreditsByInvoice = await (
                    from entry in _dbContext.SupplierCreditEntries.AsNoTracking()
                    join ret in _dbContext.PurchaseReturns.AsNoTracking()
                        on entry.PurchaseReturnId equals ret.Id
                    where entry.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit
                          && entry.PurchaseReturnId != null
                          && entry.SupplierId == ret.SupplierId
                          && invoiceIds.Contains(ret.PurchaseInvoiceId)
                          && ret.Status == PurchaseReturnStatus.Approved
                    group entry by ret.PurchaseInvoiceId into g
                    select new { InvoiceId = g.Key, Total = g.Sum(c => c.Amount) })
                    .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);
            }

            var items = pageRows.Select(r =>
            {
                var totalReturned = returnedByInvoice.GetValueOrDefault(r.Id);
                var totalPaid = paidByInvoice.GetValueOrDefault(r.Id);
                var totalCreditSettled = creditSettledByInvoice.GetValueOrDefault(r.Id);
                var returnCreditsIssued = returnCreditsByInvoice.GetValueOrDefault(r.Id);

                var summaryBalance = ComputeInvoiceSummaryBalance(
                    r.FinalTotal,
                    totalReturned,
                    totalPaid,
                    totalCreditSettled,
                    returnCreditsIssued);

                return new PurchaseInvoiceSummaryResult(
                    r.Id,
                    r.InvoiceNumber,
                    r.SupplierInvoiceNumber,
                    r.SupplierId,
                    r.SupplierName,
                    r.InvoiceDate,
                    r.Status,
                    r.FinalTotal,
                    totalReturned,
                    totalPaid,
                    summaryBalance.RemainingBalance,
                    summaryBalance.CreditDueInformational,
                    summaryBalance.PaymentState,
                    r.Currency,
                    r.LineCount,
                    r.CreatedAtUtc,
                    r.ApprovedAtUtc,
                    r.WarehouseId,
                    r.WarehouseCode,
                    r.WarehouseName,
                    totalCreditSettled);
            }).ToList();

            return PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Success(
                new PagedResult<PurchaseInvoiceSummaryResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchInvoices", exception);
            return PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var header = await (
                from i in _dbContext.PurchaseInvoices.AsNoTracking()
                join sup in _dbContext.Suppliers.AsNoTracking() on i.SupplierId equals sup.Id
                join wh in _dbContext.Warehouses.AsNoTracking() on i.WarehouseId equals wh.Id into whs
                from wh in whs.DefaultIfEmpty()
                where i.Id == invoiceId
                select new
                {
                    Invoice = i,
                    SupplierName = sup.Name,
                    SupplierIsActive = sup.IsActive,
                    WarehouseCode = wh != null ? wh.Code : null,
                    WarehouseName = wh != null ? wh.Name : null
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (header is null)
            {
                return PurchasingResult<PurchaseInvoiceDetailResult>.NotFound("InvoiceNotFound");
            }

            var inv = header.Invoice;

            var lineRows = await (
                from line in _dbContext.PurchaseInvoiceLines.AsNoTracking()
                join variant in _dbContext.ProductVariants.AsNoTracking() on line.ProductVariantId equals variant.Id
                join product in _dbContext.Products.AsNoTracking() on line.ProductId equals product.Id
                where line.PurchaseInvoiceId == invoiceId
                orderby product.Name, variant.Sku
                select new { Line = line, ProductName = product.Name, CurrentSku = variant.Sku })
                .ToListAsync(cancellationToken);

            var returnedQtyByLine = await (
                from rl in _dbContext.PurchaseReturnLines.AsNoTracking()
                join pr in _dbContext.PurchaseReturns.AsNoTracking() on rl.PurchaseReturnId equals pr.Id
                where pr.PurchaseInvoiceId == invoiceId && pr.Status == PurchaseReturnStatus.Approved
                group rl by rl.PurchaseInvoiceLineId into g
                select new { LineId = g.Key, Qty = g.Sum(x => x.ReturnQuantity) })
                .ToDictionaryAsync(x => x.LineId, x => x.Qty, cancellationToken);

            var payments = await _dbContext.SupplierPayments
                .AsNoTracking()
                .Where(p => p.PurchaseInvoiceId == invoiceId)
                .OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.CreatedAtUtc)
                .Select(p => new SupplierPaymentResult(
                    p.Id,
                    p.PaymentNumber,
                    p.PurchaseInvoiceId,
                    inv.InvoiceNumber,
                    p.SupplierId,
                    header.SupplierName,
                    p.Amount,
                    p.Currency,
                    p.PaymentDate,
                    p.PaymentMethod,
                    p.Status,
                    p.ReferenceNumber,
                    p.Notes,
                    p.CreatedAtUtc,
                    p.CreatedByUserId,
                    p.VoidedAtUtc,
                    p.VoidedByUserId,
                    p.VoidReason))
                .ToListAsync(cancellationToken);

            var returns = await (
                from r in _dbContext.PurchaseReturns.AsNoTracking()
                join wh in _dbContext.Warehouses.AsNoTracking() on r.WarehouseId equals wh.Id into whs
                from wh in whs.DefaultIfEmpty()
                where r.PurchaseInvoiceId == invoiceId
                orderby r.ReturnDate descending, r.CreatedAtUtc descending
                select new PurchaseReturnSummaryResult(
                    r.Id,
                    r.ReturnNumber,
                    r.PurchaseInvoiceId,
                    inv.InvoiceNumber,
                    r.SupplierId,
                    header.SupplierName,
                    r.ReturnDate,
                    r.Status,
                    r.Reason,
                    r.TotalReturnAmount,
                    r.Lines.Count,
                    r.CreatedAtUtc,
                    r.ApprovedAtUtc,
                    r.WarehouseId,
                    wh != null ? wh.Code : null,
                    wh != null ? wh.Name : null))
                .ToListAsync(cancellationToken);

            var totalReturned = returns
                .Where(r => r.Status == PurchaseReturnStatus.Approved)
                .Sum(r => r.TotalReturnAmount);
            var totalPaid = payments
                .Where(p => p.Status == SupplierPaymentStatus.Active)
                .Sum(p => p.Amount);
            var totalCreditSettled = await GetCreditSettledForInvoiceAsync(inv.Id, cancellationToken);
            var returnCreditsIssued = await GetReturnOverpaymentCreditsIssuedForInvoiceAsync(inv.Id, cancellationToken);
            var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnCreditsIssued);
            var balance = inv.CalculateBalance(effectiveReturned, totalPaid + totalCreditSettled);

            var lines = lineRows.Select(r =>
            {
                var returnedQty = returnedQtyByLine.GetValueOrDefault(r.Line.Id);
                return new PurchaseInvoiceLineResult(
                    r.Line.Id,
                    r.Line.ProductId,
                    r.ProductName,
                    r.Line.ProductVariantId,
                    r.Line.SkuSnapshot,
                    r.CurrentSku,
                    r.Line.Quantity,
                    r.Line.AcceptedQuantity,
                    r.Line.RejectedQuantity,
                    r.Line.UnitPurchasePrice,
                    r.Line.LineTotal,
                    r.Line.RejectionReason,
                    returnedQty,
                    Math.Max(0m, r.Line.AcceptedQuantity - returnedQty),
                    r.Line.UnitOfMeasureId,
                    r.Line.UnitNameSnapshot,
                    r.Line.ConversionFactorSnapshot,
                    r.Line.BaseQuantity,
                    r.Line.BaseAcceptedQuantity);
            }).ToList();

            var detail = new PurchaseInvoiceDetailResult(
                inv.Id,
                inv.InvoiceNumber,
                inv.SupplierInvoiceNumber,
                inv.SupplierId,
                header.SupplierName,
                header.SupplierIsActive,
                inv.InvoiceDate,
                inv.Status,
                inv.DiscountType,
                inv.DiscountValue,
                inv.Subtotal,
                inv.DiscountAmount,
                inv.FinalTotal,
                totalReturned,
                totalPaid,
                balance.NetPayable,
                balance.RemainingBalance,
                balance.CreditDueInformational,
                ComputePaymentState(totalPaid + totalCreditSettled, balance.RemainingBalance),
                inv.Currency,
                inv.Notes,
                inv.CreatedAtUtc,
                inv.CreatedByUserId,
                inv.UpdatedAtUtc,
                inv.UpdatedByUserId,
                inv.ApprovedAtUtc,
                inv.ApprovedByUserId,
                inv.CancelledAtUtc,
                inv.CancelledByUserId,
                lines,
                payments,
                returns,
                inv.InitialPaidAmount,
                inv.InitialPaymentMethod,
                inv.InitialPaymentReferenceNumber,
                inv.WarehouseId,
                header.WarehouseCode,
                header.WarehouseName,
                totalCreditSettled,
                returnCreditsIssued);

            return PurchasingResult<PurchaseInvoiceDetailResult>.Success(detail);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PurchaseInvoiceDetailResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetInvoice", exception);
            return PurchasingResult<PurchaseInvoiceDetailResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(
        CreatePurchaseInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.Id == input.SupplierId, cancellationToken);

            if (supplier is null)
            {
                return PurchasingResult<Guid>.NotFound("SupplierNotFound", nameof(input.SupplierId));
            }

            if (!supplier.IsActive)
            {
                return PurchasingResult<Guid>.Validation(new PurchasingError("SupplierInactive", nameof(input.SupplierId)));
            }

            if (input.SupplierInvoiceNumber is not null)
            {
                var normalizedSupplierInvNum = input.SupplierInvoiceNumber.Trim().ToUpperInvariant();
                var duplicate = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .AnyAsync(
                        i => i.SupplierId == input.SupplierId
                            && i.Status != PurchaseInvoiceStatus.Cancelled
                            && EF.Property<string?>(i, PurchasingModelConstants.NormalizedSupplierInvoiceNumberColumn) == normalizedSupplierInvNum,
                        cancellationToken);

                if (duplicate)
                {
                    return PurchasingResult<Guid>.Conflict("DuplicateSupplierInvoiceNumber", nameof(input.SupplierInvoiceNumber));
                }
            }

            var variantIds = input.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
            var variants = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
            var variantUnits = await LoadActiveVariantUnitsMapAsync(variantIds, cancellationToken);

            var invoiceId = Guid.NewGuid();
            var lines = new List<PurchaseInvoiceLine>(input.Lines.Count);
            foreach (var lineInput in input.Lines)
            {
                if (!variants.TryGetValue(lineInput.ProductVariantId, out var variant))
                {
                    return PurchasingResult<Guid>.NotFound("VariantNotFound", nameof(lineInput.ProductVariantId));
                }

                if (lineInput.ProductId.HasValue && lineInput.ProductId.Value != variant.ProductId)
                {
                    return PurchasingResult<Guid>.Validation(new PurchasingError("ProductVariantMismatch"));
                }

                Guid? unitOfMeasureId = null;
                string? unitNameSnapshot = null;
                decimal conversionFactor = 1m;
                if (lineInput.UnitOfMeasureId.HasValue)
                {
                    if (!variantUnits.TryGetValue((lineInput.ProductVariantId, lineInput.UnitOfMeasureId.Value), out var vu))
                    {
                        return PurchasingResult<Guid>.Validation(new PurchasingError(
                            "InvalidVariantUnit",
                            nameof(lineInput.UnitOfMeasureId),
                            $"The selected unit is not active for SKU '{variant.Sku}'."));
                    }

                    if (!vu.AllowFractions && (lineInput.Quantity != decimal.Truncate(lineInput.Quantity)
                        || lineInput.AcceptedQuantity != decimal.Truncate(lineInput.AcceptedQuantity)
                        || lineInput.RejectedQuantity != decimal.Truncate(lineInput.RejectedQuantity)))
                    {
                        return PurchasingResult<Guid>.Validation(new PurchasingError(
                            "FractionalQuantityNotAllowed",
                            nameof(lineInput.Quantity),
                            $"Fractional quantities are not allowed for unit '{vu.UnitName}'."));
                    }

                    unitOfMeasureId = vu.UnitOfMeasureId;
                    unitNameSnapshot = vu.UnitName;
                    conversionFactor = vu.ConversionFactor;
                }

                lines.Add(PurchaseInvoiceLine.Create(
                    invoiceId,
                    variant.ProductId,
                    variant.VariantId,
                    variant.Sku,
                    lineInput.Quantity,
                    lineInput.AcceptedQuantity,
                    lineInput.RejectedQuantity,
                    lineInput.UnitPurchasePrice,
                    lineInput.RejectionReason,
                    unitOfMeasureId,
                    unitNameSnapshot,
                    conversionFactor));
            }

            var (resolvedWarehouseId, whError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
            if (!resolvedWarehouseId.HasValue)
            {
                return PurchasingResult<Guid>.Failure(whError!);
            }

            var invoiceNumber = PurchaseInvoice.GenerateInvoiceNumber(invoiceId, timestampUtc);
            var invoice = PurchaseInvoice.CreateDraft(
                invoiceId,
                invoiceNumber,
                input.SupplierId,
                input.InvoiceDate,
                input.DiscountType,
                input.DiscountValue,
                timestampUtc,
                performedByUserId,
                lines,
                input.SupplierInvoiceNumber,
                input.Notes,
                input.InitialPaidAmount,
                input.InitialPaymentMethod,
                input.InitialPaymentReferenceNumber);
            invoice.SetWarehouse(resolvedWarehouseId.Value);

            _dbContext.PurchaseInvoices.Add(invoice);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return PurchasingResult<Guid>.Success(invoice.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult<Guid>.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapNonSuccessResult<Guid>(MapDbUpdateException("CreatePurchaseInvoiceDraft", exception));
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CreatePurchaseInvoiceDraft", exception);
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(
        UpdatePurchaseInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("UpdatePurchaseInvoiceDraft", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoice = await _dbContext.PurchaseInvoices
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == input.InvoiceId, cancellationToken);

                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("InvoiceNotFound");
                }

                if (invoice.Status != PurchaseInvoiceStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be edited.");
                }

                var supplier = await _dbContext.Suppliers
                    .AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == input.SupplierId, cancellationToken);

                if (supplier is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("SupplierNotFound", nameof(input.SupplierId));
                }

                if (!supplier.IsActive)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Validation(new PurchasingError("SupplierInactive", nameof(input.SupplierId)));
                }

                if (input.SupplierInvoiceNumber is not null)
                {
                    var normalizedNum = input.SupplierInvoiceNumber.Trim().ToUpperInvariant();
                    var duplicate = await _dbContext.PurchaseInvoices
                        .AsNoTracking()
                        .AnyAsync(
                            i => i.Id != input.InvoiceId
                                && i.SupplierId == input.SupplierId
                                && i.Status != PurchaseInvoiceStatus.Cancelled
                                && EF.Property<string?>(i, PurchasingModelConstants.NormalizedSupplierInvoiceNumberColumn) == normalizedNum,
                            cancellationToken);

                    if (duplicate)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Conflict("DuplicateSupplierInvoiceNumber", nameof(input.SupplierInvoiceNumber));
                    }
                }

                var variantIds = input.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
                var variants = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
                var variantUnits = await LoadActiveVariantUnitsMapAsync(variantIds, cancellationToken);

                var newLines = new List<PurchaseInvoiceLine>(input.Lines.Count);
                foreach (var lineInput in input.Lines)
                {
                    if (!variants.TryGetValue(lineInput.ProductVariantId, out var variant))
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.NotFound("VariantNotFound", nameof(lineInput.ProductVariantId));
                    }

                    if (lineInput.ProductId.HasValue && lineInput.ProductId.Value != variant.ProductId)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError("ProductVariantMismatch"));
                    }

                    Guid? unitOfMeasureId = null;
                    string? unitNameSnapshot = null;
                    decimal conversionFactor = 1m;
                    if (lineInput.UnitOfMeasureId.HasValue)
                    {
                        if (!variantUnits.TryGetValue((lineInput.ProductVariantId, lineInput.UnitOfMeasureId.Value), out var vu))
                        {
                            await RollbackSafelyAsync(transaction);
                            return PurchasingResult.Validation(new PurchasingError(
                                "InvalidVariantUnit",
                                nameof(lineInput.UnitOfMeasureId),
                                $"The selected unit is not active for SKU '{variant.Sku}'."));
                        }

                        if (!vu.AllowFractions && (lineInput.Quantity != decimal.Truncate(lineInput.Quantity)
                            || lineInput.AcceptedQuantity != decimal.Truncate(lineInput.AcceptedQuantity)
                            || lineInput.RejectedQuantity != decimal.Truncate(lineInput.RejectedQuantity)))
                        {
                            await RollbackSafelyAsync(transaction);
                            return PurchasingResult.Validation(new PurchasingError(
                                "FractionalQuantityNotAllowed",
                                nameof(lineInput.Quantity),
                                $"Fractional quantities are not allowed for unit '{vu.UnitName}'."));
                        }

                        unitOfMeasureId = vu.UnitOfMeasureId;
                        unitNameSnapshot = vu.UnitName;
                        conversionFactor = vu.ConversionFactor;
                    }

                    newLines.Add(PurchaseInvoiceLine.Create(
                        invoice.Id,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        lineInput.Quantity,
                        lineInput.AcceptedQuantity,
                        lineInput.RejectedQuantity,
                        lineInput.UnitPurchasePrice,
                        lineInput.RejectionReason,
                        unitOfMeasureId,
                        unitNameSnapshot,
                        conversionFactor));
                }

                if (input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty)
                {
                    var (resolvedWhId, whError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                    if (!resolvedWhId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Failure(whError!);
                    }

                    invoice.SetWarehouse(resolvedWhId.Value);
                }

                _dbContext.PurchaseInvoiceLines.RemoveRange(invoice.Lines);
                invoice.UpdateDraft(
                    input.SupplierId,
                    input.InvoiceDate,
                    input.DiscountType,
                    input.DiscountValue,
                    timestampUtc,
                    performedByUserId,
                    newLines,
                    input.SupplierInvoiceNumber,
                    input.Notes,
                    input.InitialPaidAmount,
                    input.InitialPaymentMethod,
                    input.InitialPaymentReferenceNumber);
                _dbContext.PurchaseInvoiceLines.AddRange(newLines);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The invoice changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("UpdatePurchaseInvoiceDraft", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("UpdatePurchaseInvoiceDraft", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> ApprovePurchaseInvoiceAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("ApprovePurchaseInvoice", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{invoiceId:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invoiceLock;
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("InvoiceNotFound");
                }

                if (invoice.Status != PurchaseInvoiceStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be approved.");
                }

                var requestedWarehouseId = invoice.WarehouseId != Guid.Empty ? (Guid?)invoice.WarehouseId : null;
                var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(requestedWarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Failure(warehouseError ?? "DefaultWarehouseMissing");
                }

                if (invoice.WarehouseId != warehouseId.Value)
                {
                    invoice.SetWarehouse(warehouseId.Value);
                }

                var alreadyPosted = await _dbContext.StockMovements
                    .AsNoTracking()
                    .AnyAsync(m => m.PurchaseInvoiceId == invoiceId, cancellationToken);

                if (alreadyPosted)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("DuplicateStockMovement", null, "Inventory movements have already been posted for this invoice.");
                }

                var acceptedLines = invoice.Lines.Where(l => l.AcceptedQuantity > 0m).ToList();
                if (acceptedLines.Count > 0)
                {
                    var variantIds = acceptedLines.Select(l => l.ProductVariantId).Distinct().OrderBy(id => id).ToList();
                    foreach (var variantId in variantIds)
                    {
                        var lockResult = await AcquireAppLockAsync(
                            transaction,
                            $"ClothingStoreERP:Inventory:Balance:{warehouseId.Value:N}:{variantId:N}",
                            cancellationToken);
                        if (lockResult.Outcome != PurchasingOutcome.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return lockResult;
                        }
                    }

                    var variants = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
                    var existingBalances = await _dbContext.StockBalances
                        .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                        .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

                    var netLineCosts = InventoryCosting.ProratePurchaseInvoiceNetCosts(
                        acceptedLines.Select(l => (l.Id, l.LineTotal)).ToList(),
                        invoice.Subtotal,
                        invoice.DiscountAmount,
                        invoice.FinalTotal);

                    foreach (var line in acceptedLines)
                    {
                        if (!variants.TryGetValue(line.ProductVariantId, out var variant))
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return PurchasingResult.NotFound("VariantNotFound");
                        }

                        var isNewBalance = !existingBalances.TryGetValue(line.ProductVariantId, out var balance);
                        balance ??= StockBalance.Create(
                            warehouseId.Value,
                            variant.ProductId,
                            variant.VariantId,
                            timestampUtc);

                        StockMovementCostResult costResult;
                        try
                        {
                            costResult = balance.ApplyIncreaseWithValue(
                                line.BaseAcceptedQuantity,
                                netLineCosts[line.Id],
                                timestampUtc);
                        }
                        catch (InvalidInventoryCostStateException costStateEx)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return PurchasingResult.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
                        }

                        if (isNewBalance)
                        {
                            _dbContext.StockBalances.Add(balance);
                            existingBalances[line.ProductVariantId] = balance;
                        }

                        var movement = StockMovement.CreatePurchaseReceipt(
                            warehouseId.Value,
                            variant.ProductId,
                            variant.VariantId,
                            variant.Sku,
                            line.BaseAcceptedQuantity,
                            costResult.BalanceAfter,
                            invoice.Id,
                            timestampUtc,
                            performedByUserId,
                            reason: $"Purchase invoice {invoice.InvoiceNumber}",
                            cost: costResult);

                        _dbContext.StockMovements.Add(movement);
                    }
                }

                invoice.Approve(timestampUtc, performedByUserId);

                SupplierPayment? initialPayment = null;
                if (invoice.InitialPaidAmount > 0m)
                {
                    if (!invoice.InitialPaymentMethod.HasValue || !Enum.IsDefined(invoice.InitialPaymentMethod.Value))
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Validation(new PurchasingError(
                            "PaymentMethodRequired",
                            nameof(invoice.InitialPaymentMethod),
                            "Payment method is required when initial paid amount is greater than zero."));
                    }

                    if (invoice.InitialPaidAmount > invoice.FinalTotal)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Validation(new PurchasingError(
                            "InitialPaidAmountExceedsTotal",
                            nameof(invoice.InitialPaidAmount),
                            "Initial paid amount cannot exceed the invoice total."));
                    }

                    var hasExistingPayment = await _dbContext.SupplierPayments
                        .AsNoTracking()
                        .AnyAsync(p => p.PurchaseInvoiceId == invoice.Id, cancellationToken);

                    if (hasExistingPayment)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Conflict(
                            "DuplicateInitialPayment",
                            null,
                            "A supplier payment has already been recorded for this invoice.");
                    }

                    var paymentId = Guid.NewGuid();
                    var paymentNumber = SupplierPayment.GeneratePaymentNumber(paymentId, timestampUtc);
                    initialPayment = SupplierPayment.Create(
                        paymentId,
                        paymentNumber,
                        invoice.Id,
                        invoice.SupplierId,
                        invoice.InitialPaidAmount,
                        invoice.InvoiceDate,
                        invoice.InitialPaymentMethod.Value,
                        timestampUtc,
                        performedByUserId,
                        referenceNumber: invoice.InitialPaymentMethod.Value == PaymentMethod.Cash
                            ? null
                            : invoice.InitialPaymentReferenceNumber);

                    _dbContext.SupplierPayments.Add(initialPayment);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 4: Centralized GL posting (gated by AccountingSettings.IsPurchasingIntegrationActive).
                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var recRequest = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(invoice, timestampUtc, performedByUserId);
                    if (recRequest is not null)
                    {
                        var recResult = await _postingEngine.PostAsync(recRequest, cancellationToken);
                        if (!recResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure(recResult);
                        }

                        if (invoice.DiscountAmount > 0m)
                        {
                            var allocRequest = PurchasingPostingBuilder.BuildImmediateDiscountAllocationRequest(
                                invoice,
                                recResult.JournalEntryId!.Value,
                                timestampUtc,
                                performedByUserId);
                            var allocResult = await _postingEngine.PostAsync(allocRequest, cancellationToken);
                            if (!allocResult.Succeeded)
                            {
                                await RollbackSafelyAsync(transaction);
                                _dbContext.ChangeTracker.Clear();
                                return MapPostingFailure(allocResult);
                            }
                        }
                    }

                    if (initialPayment is not null)
                    {
                        var payRequest = PurchasingPostingBuilder.BuildSupplierPaymentRequest(
                            initialPayment,
                            invoice.InvoiceNumber,
                            timestampUtc,
                            performedByUserId);
                        var payResult = await _postingEngine.PostAsync(payRequest, cancellationToken);
                        if (!payResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure(payResult);
                        }
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The invoice or stock balance changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("ApprovePurchaseInvoice", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ApprovePurchaseInvoice", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> CancelPurchaseInvoiceAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _dbContext.PurchaseInvoices
                .SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

            if (invoice is null)
            {
                return PurchasingResult.NotFound("InvoiceNotFound");
            }

            if (invoice.Status != PurchaseInvoiceStatus.Draft)
            {
                return PurchasingResult.Conflict("InvalidInvoiceStatus", null, "Only Draft invoices can be cancelled.");
            }

            invoice.Cancel(timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return PurchasingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Conflict("ConcurrencyConflict", null, "The invoice changed concurrently. Please retry.");
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("CancelPurchaseInvoice", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CancelPurchaseInvoice", exception);
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }
    }

    // --- Supplier Payments ---

    public async Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query =
                from p in _dbContext.SupplierPayments.AsNoTracking()
                join inv in _dbContext.PurchaseInvoices.AsNoTracking() on p.PurchaseInvoiceId equals inv.Id
                join sup in _dbContext.Suppliers.AsNoTracking() on p.SupplierId equals sup.Id
                select new { p, inv.InvoiceNumber, SupplierName = sup.Name };

            if (criteria.PurchaseInvoiceId.HasValue)
            {
                var invoiceId = criteria.PurchaseInvoiceId.Value;
                query = query.Where(x => x.p.PurchaseInvoiceId == invoiceId);
            }

            if (criteria.SupplierId.HasValue)
            {
                var supplierId = criteria.SupplierId.Value;
                query = query.Where(x => x.p.SupplierId == supplierId);
            }

            if (criteria.PaymentMethod.HasValue)
            {
                var method = criteria.PaymentMethod.Value;
                query = query.Where(x => x.p.PaymentMethod == method);
            }

            if (criteria.Status.HasValue)
            {
                var status = criteria.Status.Value;
                query = query.Where(x => x.p.Status == status);
            }

            if (criteria.FromDate.HasValue)
            {
                var from = criteria.FromDate.Value;
                query = query.Where(x => x.p.PaymentDate >= from);
            }

            if (criteria.ToDate.HasValue)
            {
                var to = criteria.ToDate.Value;
                query = query.Where(x => x.p.PaymentDate <= to);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderByDescending(x => x.p.PaymentDate)
                .ThenByDescending(x => x.p.CreatedAtUtc)
                .ThenByDescending(x => x.p.Id)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(x => new SupplierPaymentResult(
                    x.p.Id,
                    x.p.PaymentNumber,
                    x.p.PurchaseInvoiceId,
                    x.InvoiceNumber,
                    x.p.SupplierId,
                    x.SupplierName,
                    x.p.Amount,
                    x.p.Currency,
                    x.p.PaymentDate,
                    x.p.PaymentMethod,
                    x.p.Status,
                    x.p.ReferenceNumber,
                    x.p.Notes,
                    x.p.CreatedAtUtc,
                    x.p.CreatedByUserId,
                    x.p.VoidedAtUtc,
                    x.p.VoidedByUserId,
                    x.p.VoidReason))
                .ToListAsync(cancellationToken);

            return PurchasingResult<PagedResult<SupplierPaymentResult>>.Success(
                new PagedResult<SupplierPaymentResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierPaymentResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchPayments", exception);
            return PurchasingResult<PagedResult<SupplierPaymentResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(
        Guid paymentId,
        CancellationToken cancellationToken)
    {
        try
        {
            var payment = await (
                from p in _dbContext.SupplierPayments.AsNoTracking()
                join inv in _dbContext.PurchaseInvoices.AsNoTracking() on p.PurchaseInvoiceId equals inv.Id
                join sup in _dbContext.Suppliers.AsNoTracking() on p.SupplierId equals sup.Id
                where p.Id == paymentId
                select new SupplierPaymentResult(
                    p.Id,
                    p.PaymentNumber,
                    p.PurchaseInvoiceId,
                    inv.InvoiceNumber,
                    p.SupplierId,
                    sup.Name,
                    p.Amount,
                    p.Currency,
                    p.PaymentDate,
                    p.PaymentMethod,
                    p.Status,
                    p.ReferenceNumber,
                    p.Notes,
                    p.CreatedAtUtc,
                    p.CreatedByUserId,
                    p.VoidedAtUtc,
                    p.VoidedByUserId,
                    p.VoidReason))
                .SingleOrDefaultAsync(cancellationToken);

            return payment is null
                ? PurchasingResult<SupplierPaymentResult>.NotFound("PaymentNotFound")
                : PurchasingResult<SupplierPaymentResult>.Success(payment);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierPaymentResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetPayment", exception);
            return PurchasingResult<SupplierPaymentResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(
        RecordSupplierPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("RecordSupplierPayment", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{input.PurchaseInvoiceId:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(invoiceLock);
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .SingleOrDefaultAsync(i => i.Id == input.PurchaseInvoiceId, cancellationToken);

                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.NotFound("InvoiceNotFound", nameof(input.PurchaseInvoiceId));
                }

                // Approved OQ-01: no supplier payments before Purchase Invoice is approved.
                if (invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "InvoiceNotApproved",
                        nameof(input.PurchaseInvoiceId),
                        "Payments can only be recorded against approved purchase invoices."));
                }

                var totalReturned = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => r.PurchaseInvoiceId == invoice.Id && r.Status == PurchaseReturnStatus.Approved)
                    .SumAsync(r => (decimal?)r.TotalReturnAmount, cancellationToken) ?? 0m;

                var totalPaid = await _dbContext.SupplierPayments
                    .AsNoTracking()
                    .Where(p => p.PurchaseInvoiceId == invoice.Id && p.Status == SupplierPaymentStatus.Active)
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;

                var totalCreditSettled = await GetCreditSettledForInvoiceAsync(invoice.Id, cancellationToken);
                var returnCreditsIssued = await GetReturnOverpaymentCreditsIssuedForInvoiceAsync(invoice.Id, cancellationToken);
                var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnCreditsIssued);

                var balance = invoice.CalculateBalance(effectiveReturned, totalPaid + totalCreditSettled);
                if (input.Amount > balance.RemainingBalance)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "PaymentExceedsOutstanding",
                        nameof(input.Amount),
                        $"Payment amount exceeds remaining balance ({balance.RemainingBalance:F2} EGP).",
                        RemainingBalance: balance.RemainingBalance));
                }

                var paymentId = Guid.NewGuid();
                var paymentNumber = SupplierPayment.GeneratePaymentNumber(paymentId, timestampUtc);
                var payment = SupplierPayment.Create(
                    paymentId,
                    paymentNumber,
                    invoice.Id,
                    invoice.SupplierId,
                    input.Amount,
                    input.PaymentDate,
                    input.PaymentMethod,
                    timestampUtc,
                    performedByUserId,
                    input.ReferenceNumber,
                    input.Notes);

                _dbContext.SupplierPayments.Add(payment);
                await _dbContext.SaveChangesAsync(cancellationToken);

                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var payRequest = PurchasingPostingBuilder.BuildSupplierPaymentRequest(
                        payment,
                        invoice.InvoiceNumber,
                        timestampUtc,
                        performedByUserId);
                    var payResult = await _postingEngine.PostAsync(payRequest, cancellationToken);
                    if (!payResult.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapPostingFailure<Guid>(payResult);
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult<Guid>.Success(payment.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Cancelled();
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("RecordSupplierPayment", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("RecordSupplierPayment", exception);
                return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> VoidSupplierPaymentAsync(
        VoidSupplierPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("VoidSupplierPayment", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var paymentHeader = await _dbContext.SupplierPayments
                    .AsNoTracking()
                    .Where(p => p.Id == input.PaymentId)
                    .Select(p => new { p.Id, p.PurchaseInvoiceId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (paymentHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("PaymentNotFound");
                }

                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{paymentHeader.PurchaseInvoiceId:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invoiceLock;
                }

                var payment = await _dbContext.SupplierPayments
                    .SingleOrDefaultAsync(p => p.Id == input.PaymentId, cancellationToken);

                if (payment is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("PaymentNotFound");
                }

                if (payment.Status == SupplierPaymentStatus.Voided)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("PaymentAlreadyVoided", null, "This payment has already been voided.");
                }

                payment.Void(input.Reason, timestampUtc, performedByUserId);
                await _dbContext.SaveChangesAsync(cancellationToken);

                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var originalJeId = await _dbContext.JournalEntries
                        .AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted
                                    && !e.IsReversal
                                    && e.SourceModule == PurchasingPostingKeys.SourceModule
                                    && e.SourceDocumentType == PurchasingPostingKeys.SupplierPaymentDocType
                                    && e.SourceDocumentId == payment.Id
                                    && e.PostingKey == PurchasingPostingKeys.PaymentPost)
                        .Select(e => (Guid?)e.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (!originalJeId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Conflict(
                            "OriginalJournalEntryNotFound",
                            message: "Cannot void payment because its original posted journal entry was not found.");
                    }

                    // Approved ACC-OQ-04: reversal dated on cancellation date in an open accounting period.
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
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The payment changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("VoidSupplierPayment", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("VoidSupplierPayment", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    // --- Purchase Returns ---

    public async Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(
        PurchaseReturnSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query =
                from r in _dbContext.PurchaseReturns.AsNoTracking()
                join inv in _dbContext.PurchaseInvoices.AsNoTracking() on r.PurchaseInvoiceId equals inv.Id
                join sup in _dbContext.Suppliers.AsNoTracking() on r.SupplierId equals sup.Id
                join wh in _dbContext.Warehouses.AsNoTracking() on r.WarehouseId equals wh.Id into whs
                from wh in whs.DefaultIfEmpty()
                select new
                {
                    r,
                    inv.InvoiceNumber,
                    SupplierName = sup.Name,
                    WarehouseCode = wh != null ? wh.Code : null,
                    WarehouseName = wh != null ? wh.Name : null
                };

            if (criteria.WarehouseId.HasValue && criteria.WarehouseId.Value != Guid.Empty)
            {
                var filterWhId = criteria.WarehouseId.Value;
                query = query.Where(x => x.r.WarehouseId == filterWhId);
            }

            if (criteria.PurchaseInvoiceId.HasValue)
            {
                var invoiceId = criteria.PurchaseInvoiceId.Value;
                query = query.Where(x => x.r.PurchaseInvoiceId == invoiceId);
            }

            if (criteria.SupplierId.HasValue)
            {
                var supplierId = criteria.SupplierId.Value;
                query = query.Where(x => x.r.SupplierId == supplierId);
            }

            if (criteria.Status.HasValue)
            {
                var status = criteria.Status.Value;
                query = query.Where(x => x.r.Status == status);
            }

            if (!string.IsNullOrWhiteSpace(criteria.ReturnNumber))
            {
                var num = criteria.ReturnNumber.Trim();
                query = query.Where(x => x.r.ReturnNumber.Contains(num));
            }

            if (criteria.FromDate.HasValue)
            {
                var from = criteria.FromDate.Value;
                query = query.Where(x => x.r.ReturnDate >= from);
            }

            if (criteria.ToDate.HasValue)
            {
                var to = criteria.ToDate.Value;
                query = query.Where(x => x.r.ReturnDate <= to);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderByDescending(x => x.r.ReturnDate)
                .ThenByDescending(x => x.r.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(x => new PurchaseReturnSummaryResult(
                    x.r.Id,
                    x.r.ReturnNumber,
                    x.r.PurchaseInvoiceId,
                    x.InvoiceNumber,
                    x.r.SupplierId,
                    x.SupplierName,
                    x.r.ReturnDate,
                    x.r.Status,
                    x.r.Reason,
                    x.r.TotalReturnAmount,
                    x.r.Lines.Count,
                    x.r.CreatedAtUtc,
                    x.r.ApprovedAtUtc,
                    x.r.WarehouseId,
                    x.WarehouseCode,
                    x.WarehouseName))
                .ToListAsync(cancellationToken);

            return PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Success(
                new PagedResult<PurchaseReturnSummaryResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchReturns", exception);
            return PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken)
    {
        try
        {
            var header = await (
                from r in _dbContext.PurchaseReturns.AsNoTracking()
                join inv in _dbContext.PurchaseInvoices.AsNoTracking() on r.PurchaseInvoiceId equals inv.Id
                join sup in _dbContext.Suppliers.AsNoTracking() on r.SupplierId equals sup.Id
                join wh in _dbContext.Warehouses.AsNoTracking() on r.WarehouseId equals wh.Id into whs
                from wh in whs.DefaultIfEmpty()
                where r.Id == returnId
                select new
                {
                    Return = r,
                    inv.InvoiceNumber,
                    SupplierName = sup.Name,
                    WarehouseCode = wh != null ? wh.Code : null,
                    WarehouseName = wh != null ? wh.Name : null
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (header is null)
            {
                return PurchasingResult<PurchaseReturnDetailResult>.NotFound("ReturnNotFound");
            }

            var rDoc = header.Return;
            var lines = await (
                from rl in _dbContext.PurchaseReturnLines.AsNoTracking()
                join variant in _dbContext.ProductVariants.AsNoTracking() on rl.ProductVariantId equals variant.Id
                join product in _dbContext.Products.AsNoTracking() on rl.ProductId equals product.Id
                where rl.PurchaseReturnId == returnId
                orderby product.Name, variant.Sku
                select new PurchaseReturnLineResult(
                    rl.Id,
                    rl.PurchaseInvoiceLineId,
                    rl.ProductId,
                    product.Name,
                    rl.ProductVariantId,
                    rl.SkuSnapshot,
                    variant.Sku,
                    rl.ReturnQuantity,
                    rl.UnitPurchasePrice,
                    rl.ReturnAmount,
                    rl.Notes,
                    rl.UnitNameSnapshot,
                    rl.ConversionFactorSnapshot,
                    rl.BaseQuantity,
                    rl.GrossReturnAmount,
                    rl.ProratedDiscountAmount))
                .ToListAsync(cancellationToken);

            var grossTotal = MoneyValidation.Round2(lines.Sum(l => l.GrossReturnAmount));
            var totalDiscount = MoneyValidation.Round2(lines.Sum(l => l.ProratedDiscountAmount));

            return PurchasingResult<PurchaseReturnDetailResult>.Success(new PurchaseReturnDetailResult(
                rDoc.Id,
                rDoc.ReturnNumber,
                rDoc.PurchaseInvoiceId,
                header.InvoiceNumber,
                rDoc.SupplierId,
                header.SupplierName,
                rDoc.ReturnDate,
                rDoc.Status,
                rDoc.Reason,
                rDoc.Notes,
                rDoc.TotalReturnAmount,
                rDoc.CreatedAtUtc,
                rDoc.CreatedByUserId,
                rDoc.UpdatedAtUtc,
                rDoc.UpdatedByUserId,
                rDoc.ApprovedAtUtc,
                rDoc.ApprovedByUserId,
                rDoc.CancelledAtUtc,
                rDoc.CancelledByUserId,
                lines,
                rDoc.WarehouseId,
                header.WarehouseCode,
                header.WarehouseName,
                grossTotal,
                totalDiscount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PurchaseReturnDetailResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetReturn", exception);
            return PurchasingResult<PurchaseReturnDetailResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    public Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        return GetReturnableInvoiceLinesAsync(invoiceId, warehouseId: null, cancellationToken);
    }

    public async Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        Guid? warehouseId,
        CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _dbContext.PurchaseInvoices
                .AsNoTracking()
                .Include(i => i.Lines)
                .SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

            if (invoice is null)
            {
                return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.NotFound("InvoiceNotFound");
            }

            if (invoice.Status != PurchaseInvoiceStatus.Approved)
            {
                return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Validation(
                    new PurchasingError("InvoiceNotApproved", nameof(invoiceId)));
            }

            var requestedWarehouseId = warehouseId.HasValue && warehouseId.Value != Guid.Empty
                ? warehouseId
                : invoice.WarehouseId != Guid.Empty
                    ? (Guid?)invoice.WarehouseId
                    : null;
            var (resolvedWarehouseId, whError) = await ResolveActiveWarehouseIdAsync(requestedWarehouseId, cancellationToken);
            if (!resolvedWarehouseId.HasValue)
            {
                return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Failure(whError ?? "DefaultWarehouseMissing");
            }

            var activeWarehouseId = resolvedWarehouseId.Value;
            var lineRows = await (
                from line in _dbContext.PurchaseInvoiceLines.AsNoTracking()
                join variant in _dbContext.ProductVariants.AsNoTracking() on line.ProductVariantId equals variant.Id
                join product in _dbContext.Products.AsNoTracking() on line.ProductId equals product.Id
                join balance in _dbContext.StockBalances.AsNoTracking()
                    .Where(b => b.WarehouseId == activeWarehouseId)
                    on line.ProductVariantId equals balance.ProductVariantId into balances
                from balance in balances.DefaultIfEmpty()
                where line.PurchaseInvoiceId == invoiceId && line.AcceptedQuantity > 0m
                orderby product.Name, variant.Sku
                select new
                {
                    line.Id,
                    line.ProductId,
                    ProductName = product.Name,
                    line.ProductVariantId,
                    variant.Sku,
                    line.AcceptedQuantity,
                    line.UnitPurchasePrice,
                    line.UnitOfMeasureId,
                    line.UnitNameSnapshot,
                    line.ConversionFactorSnapshot,
                    AvailableStockBase = balance != null ? balance.QuantityOnHand : 0m
                })
                .ToListAsync(cancellationToken);

            var returnedByLine = await (
                from rl in _dbContext.PurchaseReturnLines.AsNoTracking()
                join pr in _dbContext.PurchaseReturns.AsNoTracking() on rl.PurchaseReturnId equals pr.Id
                where pr.PurchaseInvoiceId == invoiceId && pr.Status == PurchaseReturnStatus.Approved
                group rl by rl.PurchaseInvoiceLineId into g
                select new { LineId = g.Key, Qty = g.Sum(x => x.ReturnQuantity) })
                .ToDictionaryAsync(x => x.LineId, x => x.Qty, cancellationToken);

            var (receivedDiscountByLine, _, previouslyReversedDiscountByLine) =
                await LoadDiscountProrationBasisAsync(invoice, cancellationToken);

            var items = lineRows.Select(r =>
            {
                var returned = returnedByLine.GetValueOrDefault(r.Id);
                var factor = r.ConversionFactorSnapshot > 0m ? r.ConversionFactorSnapshot : 1m;
                var availableInPurchaseUnit = factor == 1m
                    ? r.AvailableStockBase
                    : Math.Floor((r.AvailableStockBase / factor) * 1000m) / 1000m;
                return new ReturnableInvoiceLineResult(
                    r.Id,
                    r.ProductId,
                    r.ProductName,
                    r.ProductVariantId,
                    r.Sku,
                    r.AcceptedQuantity,
                    returned,
                    Math.Max(0m, r.AcceptedQuantity - returned),
                    availableInPurchaseUnit,
                    r.UnitPurchasePrice,
                    receivedDiscountByLine.GetValueOrDefault(r.Id),
                    previouslyReversedDiscountByLine.GetValueOrDefault(r.Id),
                    r.UnitOfMeasureId,
                    r.UnitNameSnapshot,
                    factor,
                    r.AvailableStockBase);
            }).ToList();

            return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Success(items);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetReturnableInvoiceLines", exception);
            return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(
        CreatePurchaseReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await _dbContext.PurchaseInvoices
                .AsNoTracking()
                .Include(i => i.Lines)
                .SingleOrDefaultAsync(i => i.Id == input.PurchaseInvoiceId, cancellationToken);

            if (invoice is null)
            {
                return PurchasingResult<Guid>.NotFound("InvoiceNotFound", nameof(input.PurchaseInvoiceId));
            }

            if (invoice.Status != PurchaseInvoiceStatus.Approved)
            {
                return PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceNotApproved", nameof(input.PurchaseInvoiceId)));
            }

            var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
            var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
            var returnUomIds = input.Lines
                .Where(l => invoiceLinesById.TryGetValue(l.PurchaseInvoiceLineId, out var ol) && ol.UnitOfMeasureId.HasValue)
                .Select(l => invoiceLinesById[l.PurchaseInvoiceLineId].UnitOfMeasureId!.Value)
                .Distinct()
                .ToList();
            var uomFractionsById = returnUomIds.Count > 0
                ? await _dbContext.UnitsOfMeasure.AsNoTracking()
                    .Where(u => returnUomIds.Contains(u.Id))
                    .ToDictionaryAsync(u => u.Id, u => u.AllowFractions, cancellationToken)
                : new Dictionary<Guid, bool>();

            var returnId = Guid.NewGuid();
            var lines = new List<PurchaseReturnLine>(input.Lines.Count);
            foreach (var lineInput in input.Lines)
            {
                if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                {
                    return PurchasingResult<Guid>.Validation(new PurchasingError("LineNotReturnable", nameof(lineInput.PurchaseInvoiceLineId)));
                }

                if (origLine.UnitOfMeasureId.HasValue
                    && uomFractionsById.TryGetValue(origLine.UnitOfMeasureId.Value, out var allowFractions)
                    && !allowFractions
                    && lineInput.ReturnQuantity != decimal.Truncate(lineInput.ReturnQuantity))
                {
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "FractionalQuantityNotAllowed",
                        nameof(lineInput.ReturnQuantity),
                        $"Fractional quantities are not allowed for unit '{origLine.UnitNameSnapshot}'."));
                }

                var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
                if (lineInput.ReturnQuantity > remaining)
                {
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "ReturnExceedsReturnableQuantity",
                        nameof(lineInput.ReturnQuantity),
                        $"Return quantity exceeds remaining returnable quantity ({remaining:0.###}).",
                        origLine.SkuSnapshot,
                        lineInput.ReturnQuantity,
                        remaining));
                }

                lines.Add(PurchaseReturnLine.CreateWithDiscount(
                    returnId,
                    origLine.Id,
                    origLine.ProductId,
                    origLine.ProductVariantId,
                    origLine.SkuSnapshot,
                    lineInput.ReturnQuantity,
                    origLine.UnitPurchasePrice,
                    proratedDiscountAmount: 0m,
                    lineInput.Notes,
                    origLine.UnitOfMeasureId,
                    origLine.UnitNameSnapshot,
                    origLine.ConversionFactorSnapshot));
            }

            var targetWarehouseId = input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty
                ? input.WarehouseId.Value
                : invoice.WarehouseId;
            var (resolvedReturnWhId, returnWhErr) = await ResolveActiveWarehouseIdAsync(targetWarehouseId, cancellationToken);
            if (!resolvedReturnWhId.HasValue)
            {
                return PurchasingResult<Guid>.Failure(returnWhErr!);
            }

            var returnNumber = PurchaseReturn.GenerateReturnNumber(returnId, timestampUtc);
            var purchaseReturn = PurchaseReturn.CreateDraft(
                returnId,
                returnNumber,
                invoice.Id,
                invoice.SupplierId,
                input.ReturnDate,
                input.Reason,
                timestampUtc,
                performedByUserId,
                lines,
                input.Notes);
            purchaseReturn.SetWarehouse(resolvedReturnWhId.Value);

            if (invoice.DiscountAmount > 0m && invoice.Subtotal > 0m)
            {
                var (receivedDiscountByLine, acceptedQtyByLine, previouslyReversedDiscountByLine) =
                    await LoadDiscountProrationBasisAsync(invoice, cancellationToken);
                purchaseReturn.ApplyPerLineDiscountProration(
                    receivedDiscountByLine,
                    acceptedQtyByLine,
                    returnedByLine,
                    previouslyReversedDiscountByLine);
            }

            _dbContext.PurchaseReturns.Add(purchaseReturn);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return PurchasingResult<Guid>.Success(purchaseReturn.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult<Guid>.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapNonSuccessResult<Guid>(MapDbUpdateException("CreatePurchaseReturnDraft", exception));
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CreatePurchaseReturnDraft", exception);
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(
        UpdatePurchaseReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("UpdatePurchaseReturnDraft", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var purchaseReturn = await _dbContext.PurchaseReturns
                    .Include(r => r.Lines)
                    .SingleOrDefaultAsync(r => r.Id == input.ReturnId, cancellationToken);

                if (purchaseReturn is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
                }

                if (purchaseReturn.Status != PurchaseReturnStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("InvalidReturnStatus", null, "Only Draft returns can be edited.");
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == purchaseReturn.PurchaseInvoiceId, cancellationToken);

                if (invoice is null || invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Validation(new PurchasingError("InvoiceNotApproved"));
                }

                var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
                var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
                var returnUomIds = input.Lines
                    .Where(l => invoiceLinesById.TryGetValue(l.PurchaseInvoiceLineId, out var ol) && ol.UnitOfMeasureId.HasValue)
                    .Select(l => invoiceLinesById[l.PurchaseInvoiceLineId].UnitOfMeasureId!.Value)
                    .Distinct()
                    .ToList();
                var uomFractionsById = returnUomIds.Count > 0
                    ? await _dbContext.UnitsOfMeasure.AsNoTracking()
                        .Where(u => returnUomIds.Contains(u.Id))
                        .ToDictionaryAsync(u => u.Id, u => u.AllowFractions, cancellationToken)
                    : new Dictionary<Guid, bool>();

                var newLines = new List<PurchaseReturnLine>(input.Lines.Count);
                foreach (var lineInput in input.Lines)
                {
                    if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError("LineNotReturnable"));
                    }

                    if (origLine.UnitOfMeasureId.HasValue
                        && uomFractionsById.TryGetValue(origLine.UnitOfMeasureId.Value, out var allowFractions)
                        && !allowFractions
                        && lineInput.ReturnQuantity != decimal.Truncate(lineInput.ReturnQuantity))
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError(
                            "FractionalQuantityNotAllowed",
                            nameof(lineInput.ReturnQuantity),
                            $"Fractional quantities are not allowed for unit '{origLine.UnitNameSnapshot}'."));
                    }

                    var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
                    if (lineInput.ReturnQuantity > remaining)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError(
                            "ReturnExceedsReturnableQuantity",
                            nameof(lineInput.ReturnQuantity),
                            $"Return quantity exceeds remaining returnable quantity ({remaining:0.###}).",
                            origLine.SkuSnapshot,
                            lineInput.ReturnQuantity,
                            remaining));
                    }

                    newLines.Add(PurchaseReturnLine.CreateWithDiscount(
                        purchaseReturn.Id,
                        origLine.Id,
                        origLine.ProductId,
                        origLine.ProductVariantId,
                        origLine.SkuSnapshot,
                        lineInput.ReturnQuantity,
                        origLine.UnitPurchasePrice,
                        proratedDiscountAmount: 0m,
                        lineInput.Notes,
                        origLine.UnitOfMeasureId,
                        origLine.UnitNameSnapshot,
                        origLine.ConversionFactorSnapshot));
                }

                if (input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty)
                {
                    var (resolvedWhId, whErr) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                    if (!resolvedWhId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Failure(whErr!);
                    }

                    purchaseReturn.SetWarehouse(resolvedWhId.Value);
                }

                _dbContext.PurchaseReturnLines.RemoveRange(purchaseReturn.Lines);
                purchaseReturn.UpdateDraft(
                    input.ReturnDate,
                    input.Reason,
                    timestampUtc,
                    performedByUserId,
                    newLines,
                    input.Notes);
                if (invoice.DiscountAmount > 0m && invoice.Subtotal > 0m)
                {
                    var (receivedDiscountByLine, acceptedQtyByLine, previouslyReversedDiscountByLine) =
                        await LoadDiscountProrationBasisAsync(invoice, cancellationToken);
                    purchaseReturn.ApplyPerLineDiscountProration(
                        receivedDiscountByLine,
                        acceptedQtyByLine,
                        returnedByLine,
                        previouslyReversedDiscountByLine);
                }
                _dbContext.PurchaseReturnLines.AddRange(newLines);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The return changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("UpdatePurchaseReturnDraft", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("UpdatePurchaseReturnDraft", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public Task<PurchasingResult> ApprovePurchaseReturnAsync(
        Guid returnId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        return ApprovePurchaseReturnWithRefundAsync(
            returnId,
            immediateRefund: null,
            timestampUtc,
            performedByUserId,
            cancellationToken);
    }

    public async Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(
        CreatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("CreateAndApprovePurchaseReturn", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoiceHeader = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Where(i => i.Id == input.PurchaseInvoiceId)
                    .Select(i => new { i.Id, i.SupplierId, i.Status, i.WarehouseId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (invoiceHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.NotFound("InvoiceNotFound", nameof(input.PurchaseInvoiceId));
                }

                // Consistent lock order: Supplier -> Invoice -> Inventory:Balance (sorted) -> Accounting Sequence.
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{invoiceHeader.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(supplierLock);
                }

                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{invoiceHeader.Id:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(invoiceLock);
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == input.PurchaseInvoiceId, cancellationToken);

                if (invoice is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.NotFound("InvoiceNotFound", nameof(input.PurchaseInvoiceId));
                }

                if (invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceNotApproved", nameof(input.PurchaseInvoiceId)));
                }

                var targetWarehouseId = input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty
                    ? input.WarehouseId.Value
                    : invoice.WarehouseId;
                var (resolvedReturnWhId, returnWhErr) = await ResolveActiveWarehouseIdAsync(targetWarehouseId, cancellationToken);
                if (!resolvedReturnWhId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Failure(returnWhErr ?? "DefaultWarehouseMissing");
                }

                var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
                var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
                var returnUomIds = input.Lines
                    .Where(l => invoiceLinesById.TryGetValue(l.PurchaseInvoiceLineId, out var ol) && ol.UnitOfMeasureId.HasValue)
                    .Select(l => invoiceLinesById[l.PurchaseInvoiceLineId].UnitOfMeasureId!.Value)
                    .Distinct()
                    .ToList();
                var uomFractionsById = returnUomIds.Count > 0
                    ? await _dbContext.UnitsOfMeasure.AsNoTracking()
                        .Where(u => returnUomIds.Contains(u.Id))
                        .ToDictionaryAsync(u => u.Id, u => u.AllowFractions, cancellationToken)
                    : new Dictionary<Guid, bool>();

                var returnId = Guid.NewGuid();
                var lines = new List<PurchaseReturnLine>(input.Lines.Count);
                foreach (var lineInput in input.Lines)
                {
                    if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult<Guid>.Validation(new PurchasingError("LineNotReturnable", nameof(lineInput.PurchaseInvoiceLineId)));
                    }

                    if (origLine.UnitOfMeasureId.HasValue
                        && uomFractionsById.TryGetValue(origLine.UnitOfMeasureId.Value, out var allowFractions)
                        && !allowFractions
                        && lineInput.ReturnQuantity != decimal.Truncate(lineInput.ReturnQuantity))
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult<Guid>.Validation(new PurchasingError(
                            "FractionalQuantityNotAllowed",
                            nameof(lineInput.ReturnQuantity),
                            $"Fractional quantities are not allowed for unit '{origLine.UnitNameSnapshot}'."));
                    }

                    var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
                    if (lineInput.ReturnQuantity > remaining)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult<Guid>.Validation(new PurchasingError(
                            "ReturnExceedsReturnableQuantity",
                            nameof(lineInput.ReturnQuantity),
                            $"Return quantity exceeds remaining returnable quantity ({remaining:0.###}).",
                            origLine.SkuSnapshot,
                            lineInput.ReturnQuantity,
                            remaining));
                    }

                    lines.Add(PurchaseReturnLine.CreateWithDiscount(
                        returnId,
                        origLine.Id,
                        origLine.ProductId,
                        origLine.ProductVariantId,
                        origLine.SkuSnapshot,
                        lineInput.ReturnQuantity,
                        origLine.UnitPurchasePrice,
                        proratedDiscountAmount: 0m,
                        lineInput.Notes,
                        origLine.UnitOfMeasureId,
                        origLine.UnitNameSnapshot,
                        origLine.ConversionFactorSnapshot));
                }

                var returnNumber = PurchaseReturn.GenerateReturnNumber(returnId, timestampUtc);
                var purchaseReturn = PurchaseReturn.CreateDraft(
                    returnId,
                    returnNumber,
                    invoice.Id,
                    invoice.SupplierId,
                    input.ReturnDate,
                    input.Reason,
                    timestampUtc,
                    performedByUserId,
                    lines,
                    input.Notes);
                purchaseReturn.SetWarehouse(resolvedReturnWhId.Value);

                _dbContext.PurchaseReturns.Add(purchaseReturn);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var approveResult = await ApproveAndOptionallyRefundInTransactionAsync(
                    transaction,
                    purchaseReturn,
                    invoice,
                    immediateRefund,
                    timestampUtc,
                    performedByUserId,
                    cancellationToken);

                if (approveResult.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapNonSuccessResult<Guid>(approveResult);
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult<Guid>.Success(purchaseReturn.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Conflict("ConcurrencyConflict", null, "The return, stock balance, or supplier credit changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("CreateAndApprovePurchaseReturn", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CreateAndApprovePurchaseReturn", exception);
                return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(
        UpdatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("UpdateAndApprovePurchaseReturn", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var returnHeader = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => r.Id == input.ReturnId)
                    .Select(r => new { r.Id, r.PurchaseInvoiceId, r.SupplierId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (returnHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
                }

                // Consistent lock order: Supplier -> Invoice -> Inventory:Balance (sorted) -> Accounting Sequence.
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{returnHeader.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return supplierLock;
                }

                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{returnHeader.PurchaseInvoiceId:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invoiceLock;
                }

                var purchaseReturn = await _dbContext.PurchaseReturns
                    .Include(r => r.Lines)
                    .SingleOrDefaultAsync(r => r.Id == input.ReturnId, cancellationToken);

                if (purchaseReturn is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
                }

                if (purchaseReturn.Status != PurchaseReturnStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("InvalidReturnStatus", null, "Only Draft returns can be edited.");
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == purchaseReturn.PurchaseInvoiceId, cancellationToken);

                if (invoice is null || invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Validation(new PurchasingError("InvoiceNotApproved"));
                }

                var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
                var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
                var returnUomIds = input.Lines
                    .Where(l => invoiceLinesById.TryGetValue(l.PurchaseInvoiceLineId, out var ol) && ol.UnitOfMeasureId.HasValue)
                    .Select(l => invoiceLinesById[l.PurchaseInvoiceLineId].UnitOfMeasureId!.Value)
                    .Distinct()
                    .ToList();
                var uomFractionsById = returnUomIds.Count > 0
                    ? await _dbContext.UnitsOfMeasure.AsNoTracking()
                        .Where(u => returnUomIds.Contains(u.Id))
                        .ToDictionaryAsync(u => u.Id, u => u.AllowFractions, cancellationToken)
                    : new Dictionary<Guid, bool>();

                var newLines = new List<PurchaseReturnLine>(input.Lines.Count);
                foreach (var lineInput in input.Lines)
                {
                    if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError("LineNotReturnable"));
                    }

                    if (origLine.UnitOfMeasureId.HasValue
                        && uomFractionsById.TryGetValue(origLine.UnitOfMeasureId.Value, out var allowFractions)
                        && !allowFractions
                        && lineInput.ReturnQuantity != decimal.Truncate(lineInput.ReturnQuantity))
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError(
                            "FractionalQuantityNotAllowed",
                            nameof(lineInput.ReturnQuantity),
                            $"Fractional quantities are not allowed for unit '{origLine.UnitNameSnapshot}'."));
                    }

                    var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
                    if (lineInput.ReturnQuantity > remaining)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError(
                            "ReturnExceedsReturnableQuantity",
                            nameof(lineInput.ReturnQuantity),
                            $"Return quantity exceeds remaining returnable quantity ({remaining:0.###}).",
                            origLine.SkuSnapshot,
                            lineInput.ReturnQuantity,
                            remaining));
                    }

                    newLines.Add(PurchaseReturnLine.CreateWithDiscount(
                        purchaseReturn.Id,
                        origLine.Id,
                        origLine.ProductId,
                        origLine.ProductVariantId,
                        origLine.SkuSnapshot,
                        lineInput.ReturnQuantity,
                        origLine.UnitPurchasePrice,
                        proratedDiscountAmount: 0m,
                        lineInput.Notes,
                        origLine.UnitOfMeasureId,
                        origLine.UnitNameSnapshot,
                        origLine.ConversionFactorSnapshot));
                }

                if (input.WarehouseId.HasValue && input.WarehouseId.Value != Guid.Empty)
                {
                    var (resolvedWhId, whErr) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                    if (!resolvedWhId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Failure(whErr!);
                    }

                    purchaseReturn.SetWarehouse(resolvedWhId.Value);
                }

                _dbContext.PurchaseReturnLines.RemoveRange(purchaseReturn.Lines);
                purchaseReturn.UpdateDraft(
                    input.ReturnDate,
                    input.Reason,
                    timestampUtc,
                    performedByUserId,
                    newLines,
                    input.Notes);
                _dbContext.PurchaseReturnLines.AddRange(newLines);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var approveResult = await ApproveAndOptionallyRefundInTransactionAsync(
                    transaction,
                    purchaseReturn,
                    invoice,
                    immediateRefund,
                    timestampUtc,
                    performedByUserId,
                    cancellationToken);

                if (approveResult.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return approveResult;
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The return, stock balance, or supplier credit changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("UpdateAndApprovePurchaseReturn", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("UpdateAndApprovePurchaseReturn", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(
        Guid returnId,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("ApprovePurchaseReturn", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var purchaseReturnHeader = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => r.Id == returnId)
                    .Select(r => new { r.Id, r.PurchaseInvoiceId, r.SupplierId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (purchaseReturnHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
                }

                // Consistent lock order: Supplier -> Invoice -> Inventory:Balance (sorted) -> Accounting Sequence.
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{purchaseReturnHeader.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return supplierLock;
                }

                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{purchaseReturnHeader.PurchaseInvoiceId:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return invoiceLock;
                }

                var purchaseReturn = await _dbContext.PurchaseReturns
                    .Include(r => r.Lines)
                    .SingleOrDefaultAsync(r => r.Id == returnId, cancellationToken);

                if (purchaseReturn is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Include(i => i.Lines)
                    .SingleOrDefaultAsync(i => i.Id == purchaseReturn.PurchaseInvoiceId, cancellationToken);

                if (invoice is null || invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Validation(new PurchasingError("InvoiceNotApproved"));
                }

                var result = await ApproveAndOptionallyRefundInTransactionAsync(
                    transaction,
                    purchaseReturn,
                    invoice,
                    immediateRefund,
                    timestampUtc,
                    performedByUserId,
                    cancellationToken);

                if (result.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return result;
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The return, stock balance, or supplier credit changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("ApprovePurchaseReturn", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ApprovePurchaseReturn", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    private async Task<(
        Dictionary<Guid, decimal> ReceivedDiscountByLine,
        Dictionary<Guid, decimal> AcceptedQtyByLine,
        Dictionary<Guid, decimal> PreviouslyReversedDiscountByLine)> LoadDiscountProrationBasisAsync(
        PurchaseInvoice invoice,
        CancellationToken cancellationToken)
    {
        var acceptedInvoiceLines = invoice.Lines.Where(l => l.AcceptedQuantity > 0m).ToList();
        if (invoice.DiscountAmount <= 0m || invoice.Subtotal <= 0m || acceptedInvoiceLines.Count == 0)
        {
            return (
                acceptedInvoiceLines.ToDictionary(l => l.Id, _ => 0m),
                acceptedInvoiceLines.ToDictionary(l => l.Id, l => l.AcceptedQuantity),
                new Dictionary<Guid, decimal>());
        }

        var previouslyReversedDiscountByLine = await _dbContext.PurchaseReturnLines
            .AsNoTracking()
            .Join(
                _dbContext.PurchaseReturns.AsNoTracking()
                    .Where(r => r.PurchaseInvoiceId == invoice.Id && r.Status == PurchaseReturnStatus.Approved),
                rl => rl.PurchaseReturnId,
                r => r.Id,
                (rl, _) => new { rl.PurchaseInvoiceLineId, rl.ProratedDiscountAmount })
            .GroupBy(x => x.PurchaseInvoiceLineId)
            .Select(g => new { LineId = g.Key, Total = g.Sum(x => x.ProratedDiscountAmount) })
            .ToDictionaryAsync(x => x.LineId, x => x.Total, cancellationToken);

        var receivedNetCostsByLine = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            acceptedInvoiceLines.Select(l => (l.Id, l.LineTotal)).ToList(),
            invoice.Subtotal,
            invoice.DiscountAmount,
            invoice.FinalTotal);
        var receivedDiscountByLine = acceptedInvoiceLines.ToDictionary(
            l => l.Id,
            l => MoneyValidation.Round2(l.LineTotal - receivedNetCostsByLine[l.Id]));
        var acceptedQtyByLine = acceptedInvoiceLines.ToDictionary(l => l.Id, l => l.AcceptedQuantity);

        return (receivedDiscountByLine, acceptedQtyByLine, previouslyReversedDiscountByLine);
    }

    private async Task<PurchasingResult> ApproveAndOptionallyRefundInTransactionAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        PurchaseReturn purchaseReturn,
        PurchaseInvoice invoice,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var requestedWarehouseId = purchaseReturn.WarehouseId != Guid.Empty ? (Guid?)purchaseReturn.WarehouseId : null;
        var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(requestedWarehouseId, cancellationToken);
        if (!warehouseId.HasValue)
        {
            return PurchasingResult.Failure(warehouseError ?? "DefaultWarehouseMissing");
        }

        if (purchaseReturn.WarehouseId != warehouseId.Value)
        {
            purchaseReturn.SetWarehouse(warehouseId.Value);
        }

        if (purchaseReturn.Status != PurchaseReturnStatus.Draft)
        {
            return PurchasingResult.Conflict("InvalidReturnStatus", null, "Only Draft returns can be approved.");
        }

        var alreadyPosted = await _dbContext.StockMovements
            .AsNoTracking()
            .AnyAsync(m => m.PurchaseReturnId == purchaseReturn.Id, cancellationToken);

        if (alreadyPosted)
        {
            return PurchasingResult.Conflict("DuplicateStockMovement", null, "Inventory movements have already been posted for this return.");
        }

        var variantIds = purchaseReturn.Lines.Select(l => l.ProductVariantId).Distinct().OrderBy(id => id).ToList();
        foreach (var variantId in variantIds)
        {
            var lockResult = await AcquireAppLockAsync(
                transaction,
                $"ClothingStoreERP:Inventory:Balance:{warehouseId.Value:N}:{variantId:N}",
                cancellationToken);
            if (lockResult.Outcome != PurchasingOutcome.Succeeded)
            {
                return lockResult;
            }
        }

        var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
        var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
        var variants = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
        var balances = await _dbContext.StockBalances
            .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
            .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

        // Phase 4 / ACC-OQ-07 & ACC-OQ-09: Prorate original invoice-level discount onto return lines
        // FIRST so Phase 7 subtracts the exact original net discounted acquisition cost (never pooled MWAC, zero PPV).
        if (invoice.DiscountAmount > 0m && invoice.Subtotal <= 0m)
        {
            return PurchasingResult.Validation(new PurchasingError(
                "InvalidDiscountBasis",
                null,
                "Original invoice subtotal must be positive when prorating an invoice-level discount."));
        }

        var (receivedDiscountByLine, acceptedQtyByLine, previouslyReversedDiscountByLine) =
            await LoadDiscountProrationBasisAsync(invoice, cancellationToken);

        purchaseReturn.ApplyPerLineDiscountProration(
            receivedDiscountByLine,
            acceptedQtyByLine,
            returnedByLine,
            previouslyReversedDiscountByLine);

        foreach (var line in purchaseReturn.Lines)
        {
            if (!invoiceLinesById.TryGetValue(line.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
            {
                return PurchasingResult.Validation(new PurchasingError("LineNotReturnable"));
            }

            var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
            if (line.ReturnQuantity > remaining)
            {
                return PurchasingResult.Validation(new PurchasingError(
                    "ReturnExceedsReturnableQuantity",
                    null,
                    $"Return quantity exceeds remaining returnable quantity ({remaining:0.###}).",
                    origLine.SkuSnapshot,
                    line.ReturnQuantity,
                    remaining));
            }

            if (!variants.TryGetValue(line.ProductVariantId, out var variant))
            {
                return PurchasingResult.NotFound("VariantNotFound");
            }

            if (!balances.TryGetValue(line.ProductVariantId, out var balance))
            {
                return PurchasingResult.InsufficientStock(variant.Sku, line.BaseQuantity, 0m);
            }

            // Phase 7 / ACC-OQ-09: Subtract original net invoice cost (ReturnAmount) — NEVER current pooled MWAC, zero PPV.
            StockMovementCostResult costResult;
            try
            {
                costResult = balance.ApplyDecreaseWithExactValue(
                    line.BaseQuantity,
                    line.ReturnAmount,
                    timestampUtc);
            }
            catch (InsufficientStockException insufficient)
            {
                return PurchasingResult.InsufficientStock(
                    variant.Sku,
                    insufficient.RequestedQuantity,
                    insufficient.AvailableQuantity);
            }
            catch (InvalidInventoryCostStateException costStateEx)
            {
                return PurchasingResult.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
            }
            catch (NegativeInventoryValueException negValEx)
            {
                return PurchasingResult.Conflict("InventoryValueWouldBecomeNegative", null, negValEx.Message);
            }

            var movement = StockMovement.CreatePurchaseReturn(
                warehouseId.Value,
                variant.ProductId,
                variant.VariantId,
                variant.Sku,
                line.BaseQuantity,
                costResult.BalanceAfter,
                purchaseReturn.Id,
                timestampUtc,
                performedByUserId,
                reason: purchaseReturn.Reason,
                cost: costResult);

            _dbContext.StockMovements.Add(movement);
        }

        // Compute payable reduction vs. supplier credit created BEFORE approving this return.
        var prevApprovedReturned = await _dbContext.PurchaseReturns
            .AsNoTracking()
            .Where(r => r.PurchaseInvoiceId == invoice.Id && r.Status == PurchaseReturnStatus.Approved)
            .SumAsync(r => (decimal?)r.TotalReturnAmount, cancellationToken) ?? 0m;
        var prevPaid = await _dbContext.SupplierPayments
            .AsNoTracking()
            .Where(p => p.PurchaseInvoiceId == invoice.Id && p.Status == SupplierPaymentStatus.Active)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
        var prevCreditSettled = await GetCreditSettledForInvoiceAsync(invoice.Id, cancellationToken);
        var prevReturnCreditsIssued = await GetReturnOverpaymentCreditsIssuedForInvoiceAsync(invoice.Id, cancellationToken);
        var effectivePrevReturned = ComputeEffectiveReturnedPayableReduction(prevApprovedReturned, prevReturnCreditsIssued);

        var remainingPayableBeforeReturn = invoice.CalculateBalance(effectivePrevReturned, prevPaid + prevCreditSettled).RemainingBalance;
        var netReturnAmount = purchaseReturn.TotalReturnAmount;
        var payableReductionAmount = Math.Min(netReturnAmount, remainingPayableBeforeReturn);
        var supplierCreditAmount = MoneyValidation.Round2(netReturnAmount - payableReductionAmount);
        var grossReturnAmount = purchaseReturn.GrossTotalReturnAmount;
        var proratedDiscountAmount = purchaseReturn.TotalProratedDiscountAmount;

        purchaseReturn.Approve(timestampUtc, performedByUserId);

        // Over-returned amount creates an immutable SupplierCreditEntry — NEVER assumes a cash refund.
        if (supplierCreditAmount > 0m)
        {
            _dbContext.SupplierCreditEntries.Add(SupplierCreditEntry.CreateReturnCredit(
                purchaseReturn.SupplierId,
                supplierCreditAmount,
                purchaseReturn.Id,
                timestampUtc,
                performedByUserId,
                notes: $"Credit from purchase return {purchaseReturn.ReturnNumber}"));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        // Optional merged immediate supplier refund (reuses exact SupplierRefund + SupplierCreditEntry + JE posting rules).
        SupplierRefund? createdRefund = null;
        if (immediateRefund is not null && immediateRefund.Amount > 0m)
        {
            var creditBalanceAfterReturn = await CalculateSupplierCreditBalanceAsync(purchaseReturn.SupplierId, cancellationToken);
            if (immediateRefund.Amount > creditBalanceAfterReturn)
            {
                return PurchasingResult.Validation(new PurchasingError(
                    "RefundExceedsSupplierCredit",
                    "RefundAmount",
                    $"Refund exceeds available supplier credit ({creditBalanceAfterReturn:F2} EGP).",
                    RemainingBalance: creditBalanceAfterReturn));
            }

            var refundId = Guid.NewGuid();
            var refundNumber = SupplierRefund.GenerateRefundNumber(refundId, timestampUtc);
            var refundDate = immediateRefund.RefundDate.HasValue && immediateRefund.RefundDate.Value != default
                ? immediateRefund.RefundDate.Value
                : purchaseReturn.ReturnDate;

            createdRefund = SupplierRefund.Create(
                refundId,
                refundNumber,
                purchaseReturn.SupplierId,
                immediateRefund.Amount,
                refundDate,
                immediateRefund.PaymentMethod,
                timestampUtc,
                performedByUserId,
                purchaseReturn.Id,
                immediateRefund.ReferenceNumber,
                immediateRefund.Notes ?? $"Refund for purchase return {purchaseReturn.ReturnNumber}");

            var payoutEntry = SupplierCreditEntry.CreateRefundPayout(
                purchaseReturn.SupplierId,
                immediateRefund.Amount,
                createdRefund.Id,
                timestampUtc,
                performedByUserId,
                notes: $"Refund payout {createdRefund.RefundNumber}");

            _dbContext.SupplierRefunds.Add(createdRefund);
            _dbContext.SupplierCreditEntries.Add(payoutEntry);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        // Phase 4 / INT-001 G-02: Centralized GL posting (fail closed if parent invoice JE is missing).
        if (await IsPurchasingAccountingActiveAsync(cancellationToken))
        {
            var recognitionJeId = await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.Status == JournalEntryStatus.Posted
                            && !e.IsReversal
                            && e.SourceModule == PurchasingPostingKeys.SourceModule
                            && e.SourceDocumentType == PurchasingPostingKeys.PurchaseInvoiceDocType
                            && e.SourceDocumentId == invoice.Id
                            && e.PostingKey == PurchasingPostingKeys.InvoiceApproval)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (invoice.Subtotal > 0m && !recognitionJeId.HasValue)
            {
                return PurchasingResult.Conflict(
                    "OriginalJournalEntryNotFound",
                    message: "Cannot approve purchase return because the original purchase invoice's posted journal entry was not found.");
            }

            var allocationJeId = await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.Status == JournalEntryStatus.Posted
                            && !e.IsReversal
                            && e.SourceModule == PurchasingPostingKeys.SourceModule
                            && e.SourceDocumentType == PurchasingPostingKeys.PurchaseInvoiceDocType
                            && e.SourceDocumentId == invoice.Id
                            && e.PostingKey == PurchasingPostingKeys.DiscountAllocation)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (proratedDiscountAmount > 0m && !allocationJeId.HasValue)
            {
                return PurchasingResult.Conflict(
                    "OriginalJournalEntryNotFound",
                    message: "Cannot approve purchase return because the original purchase invoice's discount allocation journal entry was not found.");
            }

            var jeARequest = PurchasingPostingBuilder.BuildReturnApprovalRequest(
                purchaseReturn,
                payableReductionAmount,
                supplierCreditAmount,
                proratedDiscountAmount,
                grossReturnAmount,
                recognitionJeId,
                timestampUtc,
                performedByUserId);

            if (jeARequest is not null)
            {
                var jeAResult = await _postingEngine.PostAsync(jeARequest, cancellationToken);
                if (!jeAResult.Succeeded)
                {
                    return MapPostingFailure(jeAResult);
                }
            }

            if (proratedDiscountAmount > 0m)
            {
                var jeBRequest = PurchasingPostingBuilder.BuildReturnDiscountAllocationReversalRequest(
                    purchaseReturn,
                    proratedDiscountAmount,
                    allocationJeId,
                    timestampUtc,
                    performedByUserId);

                var jeBResult = await _postingEngine.PostAsync(jeBRequest, cancellationToken);
                if (!jeBResult.Succeeded)
                {
                    return MapPostingFailure(jeBResult);
                }
            }

            if (createdRefund is not null)
            {
                var refundReq = PurchasingPostingBuilder.BuildSupplierRefundRequest(
                    createdRefund,
                    timestampUtc,
                    performedByUserId);
                var refundPostResult = await _postingEngine.PostAsync(refundReq, cancellationToken);
                if (!refundPostResult.Succeeded)
                {
                    return MapPostingFailure(refundPostResult);
                }
            }
        }

        return PurchasingResult.Success();
    }

    public async Task<PurchasingResult> CancelPurchaseReturnAsync(
        Guid returnId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var purchaseReturn = await _dbContext.PurchaseReturns
                .SingleOrDefaultAsync(r => r.Id == returnId, cancellationToken);

            if (purchaseReturn is null)
            {
                return PurchasingResult.NotFound("ReturnNotFound");
            }

            if (purchaseReturn.Status != PurchaseReturnStatus.Draft)
            {
                return PurchasingResult.Conflict("InvalidReturnStatus", null, "Only Draft returns can be cancelled.");
            }

            purchaseReturn.Cancel(timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return PurchasingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return PurchasingResult.Conflict("ConcurrencyConflict", null, "The return changed concurrently. Please retry.");
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("CancelPurchaseReturn", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CancelPurchaseReturn", exception);
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }
    }

    // --- Helpers ---

    private async Task<Dictionary<Guid, decimal>> GetApprovedReturnedQuantitiesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        return await (
            from rl in _dbContext.PurchaseReturnLines.AsNoTracking()
            join pr in _dbContext.PurchaseReturns.AsNoTracking() on rl.PurchaseReturnId equals pr.Id
            where pr.PurchaseInvoiceId == invoiceId && pr.Status == PurchaseReturnStatus.Approved
            group rl by rl.PurchaseInvoiceLineId into g
            select new { LineId = g.Key, Qty = g.Sum(x => x.ReturnQuantity) })
            .ToDictionaryAsync(x => x.LineId, x => x.Qty, cancellationToken);
    }

    private async Task<Guid?> ResolveDefaultWarehouseIdAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.Warehouses
            .AsNoTracking()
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

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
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

    private async Task<Dictionary<Guid, VariantMetadata>> LoadVariantsMetadataAsync(
        IReadOnlyCollection<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariants
            .AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new VariantMetadata(
                v.Id,
                EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                v.Sku))
            .ToDictionaryAsync(v => v.VariantId, cancellationToken);
    }

    private async Task<PurchasingResult> AcquireAppLockAsync(
        IDbContextTransaction transaction,
        string resource,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return PurchasingResult.Failure("LockFailed", "SQL Server transaction is required for locking.");
        }

        await using var command = sqlConnection.CreateCommand();
        command.Transaction = sqlTransaction;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @lockTimeout;
            SELECT @result;
            """;
        command.Parameters.Add(new SqlParameter("@resource", resource));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        var code = rawResult is int intCode ? intCode : Convert.ToInt32(rawResult);
        return code >= 0
            ? PurchasingResult.Success()
            : PurchasingResult.Conflict("LockTimeout", null, "Could not acquire lock due to concurrent activity. Please retry.");
    }

    private async Task<IDbContextTransaction?> TryBeginTransactionAsync(string operation, CancellationToken cancellationToken)
    {
        try
        {
            return await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure($"{operation}.BeginTransaction", exception);
            return null;
        }
    }

    private async Task RollbackSafelyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Failed to roll back purchasing transaction cleanly.");
        }
    }

    internal PurchasingResult MapDbUpdateException(string operation, DbUpdateException exception)
    {
        if (exception.InnerException is SqlException sqlException)
        {
            var message = sqlException.Message;
            if (sqlException.Number is 2601 or 2627)
            {
                if (message.Contains(PurchasingModelConstants.SupplierNameUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return PurchasingResult.Conflict("DuplicateSupplierName", "Name");
                }

                if (message.Contains(PurchasingModelConstants.PurchaseInvoiceSupplierNumberUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return PurchasingResult.Conflict("DuplicateSupplierInvoiceNumber", "SupplierInvoiceNumber");
                }

                if (message.Contains(InventoryModelConstants.StockMovementPurchaseInvoiceUniqueIndex, StringComparison.OrdinalIgnoreCase)
                    || message.Contains(InventoryModelConstants.StockMovementPurchaseReturnUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return PurchasingResult.Conflict("DuplicateStockMovement");
                }

                return PurchasingResult.Conflict("DuplicateRecord");
            }

            if (sqlException.Number == 547)
            {
                return PurchasingResult.Conflict("ConstraintViolation");
            }
        }

        LogPersistenceFailure(operation, exception);
        return PurchasingResult.Failure("PurchasingPersistenceFailure");
    }

    // --- Supplier Credits & Refunds (Phase 4 / ACC-OQ-06) ---

    public async Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        try
        {
            var exists = await _dbContext.Suppliers
                .AsNoTracking()
                .AnyAsync(s => s.Id == supplierId, cancellationToken);

            if (!exists)
            {
                return PurchasingResult<decimal>.NotFound("SupplierNotFound", nameof(supplierId));
            }

            var balance = await CalculateSupplierCreditBalanceAsync(supplierId, cancellationToken);
            return PurchasingResult<decimal>.Success(balance);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<decimal>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetSupplierCreditBalance", exception);
            return PurchasingResult<decimal>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        try
        {
            var entries = await _dbContext.SupplierCreditEntries
                .AsNoTracking()
                .Where(e => e.SupplierId == supplierId)
                .OrderByDescending(e => e.OccurredAtUtc)
                .ThenByDescending(e => e.Id)
                .Select(e => new SupplierCreditEntryResult(
                    e.Id,
                    e.SupplierId,
                    e.EntryType,
                    e.Direction,
                    e.Amount,
                    e.PurchaseReturnId,
                    e.PurchaseInvoiceId,
                    e.SupplierRefundId,
                    e.Notes,
                    e.OccurredAtUtc,
                    e.PerformedByUserId))
                .ToListAsync(cancellationToken);

            return PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.Success(entries);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetSupplierCreditEntries", exception);
            return PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(
        SupplierCreditEntrySearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var filtered = _dbContext.SupplierCreditEntries
                .AsNoTracking()
                .Where(e => e.SupplierId == criteria.SupplierId);

            if (criteria.EntryType.HasValue)
            {
                var entryType = criteria.EntryType.Value;
                filtered = filtered.Where(e => e.EntryType == entryType);
            }

            if (criteria.Direction.HasValue)
            {
                var direction = criteria.Direction.Value;
                filtered = filtered.Where(e => e.Direction == direction);
            }

            if (criteria.FromDate.HasValue)
            {
                var fromStartUtc = new DateTimeOffset(criteria.FromDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                filtered = filtered.Where(e => e.OccurredAtUtc >= fromStartUtc);
            }

            if (criteria.ToDate.HasValue)
            {
                var toEndExclusiveUtc = new DateTimeOffset(criteria.ToDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                filtered = filtered.Where(e => e.OccurredAtUtc < toEndExclusiveUtc);
            }

            var totalCount = await filtered.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await filtered
                .OrderByDescending(e => e.OccurredAtUtc)
                .ThenByDescending(e => e.Id)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(e => new SupplierCreditEntryResult(
                    e.Id,
                    e.SupplierId,
                    e.EntryType,
                    e.Direction,
                    e.Amount,
                    e.PurchaseReturnId,
                    e.PurchaseInvoiceId,
                    e.SupplierRefundId,
                    e.Notes,
                    e.OccurredAtUtc,
                    e.PerformedByUserId))
                .ToListAsync(cancellationToken);

            return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(
                new PagedResult<SupplierCreditEntryResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchSupplierCreditEntries", exception);
            return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(
        SettleSupplierCreditInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("SettleSupplierCredit", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var invoiceHeader = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .Where(i => i.Id == input.PurchaseInvoiceId)
                    .Select(i => new { i.Id, i.SupplierId, i.Status, i.InvoiceNumber })
                    .SingleOrDefaultAsync(cancellationToken);

                if (invoiceHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.NotFound("InvoiceNotFound", nameof(input.PurchaseInvoiceId));
                }

                if (input.ExpectedSupplierId.HasValue && invoiceHeader.SupplierId != input.ExpectedSupplierId.Value)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "InvoiceSupplierMismatch",
                        nameof(input.PurchaseInvoiceId),
                        "Selected invoice does not belong to the specified supplier."));
                }

                // Consistent lock order: Supplier -> Invoice -> Accounting Sequence.
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{invoiceHeader.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(supplierLock);
                }

                var invoiceLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Invoice:{invoiceHeader.Id:N}",
                    cancellationToken);
                if (invoiceLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(invoiceLock);
                }

                var invoice = await _dbContext.PurchaseInvoices
                    .AsNoTracking()
                    .SingleOrDefaultAsync(i => i.Id == input.PurchaseInvoiceId, cancellationToken);

                if (invoice is null || invoice.Status != PurchaseInvoiceStatus.Approved)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceNotApproved", nameof(input.PurchaseInvoiceId)));
                }

                var creditBalance = await CalculateSupplierCreditBalanceAsync(invoice.SupplierId, cancellationToken);
                if (input.Amount > creditBalance)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "InsufficientSupplierCredit",
                        nameof(input.Amount),
                        $"Amount exceeds available supplier credit ({creditBalance:F2} EGP).",
                        RemainingBalance: creditBalance));
                }

                var totalReturned = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => r.PurchaseInvoiceId == invoice.Id && r.Status == PurchaseReturnStatus.Approved)
                    .SumAsync(r => (decimal?)r.TotalReturnAmount, cancellationToken) ?? 0m;
                var totalPaid = await _dbContext.SupplierPayments
                    .AsNoTracking()
                    .Where(p => p.PurchaseInvoiceId == invoice.Id && p.Status == SupplierPaymentStatus.Active)
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                var totalSettled = await GetCreditSettledForInvoiceAsync(invoice.Id, cancellationToken);
                var returnCreditsIssued = await GetReturnOverpaymentCreditsIssuedForInvoiceAsync(invoice.Id, cancellationToken);
                var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnCreditsIssued);

                var remaining = invoice.CalculateBalance(effectiveReturned, totalPaid + totalSettled).RemainingBalance;
                if (input.Amount > remaining)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "PaymentExceedsOutstanding",
                        nameof(input.Amount),
                        $"Settlement exceeds remaining invoice balance ({remaining:F2} EGP).",
                        RemainingBalance: remaining));
                }

                var entry = SupplierCreditEntry.CreateInvoiceSettlement(
                    invoice.SupplierId,
                    input.Amount,
                    invoice.Id,
                    timestampUtc,
                    performedByUserId,
                    input.Notes);

                _dbContext.SupplierCreditEntries.Add(entry);
                await _dbContext.SaveChangesAsync(cancellationToken);

                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var req = PurchasingPostingBuilder.BuildSupplierCreditSettlementRequest(
                        entry,
                        invoice.InvoiceNumber,
                        input.SettlementDate,
                        timestampUtc,
                        performedByUserId);
                    var postResult = await _postingEngine.PostAsync(req, cancellationToken);
                    if (!postResult.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapPostingFailure<Guid>(postResult);
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult<Guid>.Success(entry.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Conflict("ConcurrencyConflict", null, "The invoice or supplier credit changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("SettleSupplierCredit", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("SettleSupplierCredit", exception);
                return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(
        RecordSupplierRefundInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("RecordSupplierRefund", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{input.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return MapNonSuccessResult<Guid>(supplierLock);
                }

                var supplierExists = await _dbContext.Suppliers
                    .AsNoTracking()
                    .AnyAsync(s => s.Id == input.SupplierId, cancellationToken);

                if (!supplierExists)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.NotFound("SupplierNotFound", nameof(input.SupplierId));
                }

                if (input.PurchaseReturnId.HasValue)
                {
                    var validReturn = await _dbContext.PurchaseReturns
                        .AsNoTracking()
                        .AnyAsync(
                            r => r.Id == input.PurchaseReturnId.Value
                                 && r.SupplierId == input.SupplierId
                                 && r.Status == PurchaseReturnStatus.Approved,
                            cancellationToken);

                    if (!validReturn)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult<Guid>.Validation(new PurchasingError(
                            "InvalidReturnForRefund",
                            nameof(input.PurchaseReturnId),
                            "Referenced purchase return must be approved and belong to this supplier."));
                    }
                }

                var creditBalance = await CalculateSupplierCreditBalanceAsync(input.SupplierId, cancellationToken);
                if (input.Amount > creditBalance)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult<Guid>.Validation(new PurchasingError(
                        "RefundExceedsSupplierCredit",
                        nameof(input.Amount),
                        $"Refund exceeds available supplier credit ({creditBalance:F2} EGP).",
                        RemainingBalance: creditBalance));
                }

                var refundId = Guid.NewGuid();
                var refundNumber = SupplierRefund.GenerateRefundNumber(refundId, timestampUtc);
                var refund = SupplierRefund.Create(
                    refundId,
                    refundNumber,
                    input.SupplierId,
                    input.Amount,
                    input.RefundDate,
                    input.PaymentMethod,
                    timestampUtc,
                    performedByUserId,
                    input.PurchaseReturnId,
                    input.ReferenceNumber,
                    input.Notes);

                var payoutEntry = SupplierCreditEntry.CreateRefundPayout(
                    input.SupplierId,
                    input.Amount,
                    refund.Id,
                    timestampUtc,
                    performedByUserId,
                    notes: $"Refund payout {refund.RefundNumber}");

                _dbContext.SupplierRefunds.Add(refund);
                _dbContext.SupplierCreditEntries.Add(payoutEntry);
                await _dbContext.SaveChangesAsync(cancellationToken);

                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var req = PurchasingPostingBuilder.BuildSupplierRefundRequest(
                        refund,
                        timestampUtc,
                        performedByUserId);
                    var postResult = await _postingEngine.PostAsync(req, cancellationToken);
                    if (!postResult.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapPostingFailure<Guid>(postResult);
                    }
                }

                await transaction.CommitAsync(cancellationToken);
                return PurchasingResult<Guid>.Success(refund.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult<Guid>.Conflict("ConcurrencyConflict", null, "The supplier credit or refund changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("RecordSupplierRefund", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("RecordSupplierRefund", exception);
                return PurchasingResult<Guid>.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult> VoidSupplierRefundAsync(
        VoidSupplierRefundInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("VoidSupplierRefund", cancellationToken);
        if (transaction is null)
        {
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var refundHeader = await _dbContext.SupplierRefunds
                    .AsNoTracking()
                    .Where(r => r.Id == input.RefundId)
                    .Select(r => new { r.Id, r.SupplierId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (refundHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("RefundNotFound");
                }

                // Consistent lock order: Supplier -> Accounting Sequence.
                var supplierLock = await AcquireAppLockAsync(
                    transaction,
                    $"ClothingStoreERP:Purchasing:Supplier:{refundHeader.SupplierId:N}",
                    cancellationToken);
                if (supplierLock.Outcome != PurchasingOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return supplierLock;
                }

                var refund = await _dbContext.SupplierRefunds
                    .SingleOrDefaultAsync(r => r.Id == input.RefundId, cancellationToken);

                if (refund is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("RefundNotFound");
                }

                if (refund.Status == SupplierRefundStatus.Voided)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("RefundAlreadyVoided", null, "This supplier refund has already been voided.");
                }

                refund.Void(input.Reason, timestampUtc, performedByUserId);

                var reversalEntry = SupplierCreditEntry.CreateRefundVoidReversal(
                    refund.SupplierId,
                    refund.Amount,
                    refund.Id,
                    timestampUtc,
                    performedByUserId,
                    notes: $"Refund void reversal {refund.RefundNumber}");

                _dbContext.SupplierCreditEntries.Add(reversalEntry);
                await _dbContext.SaveChangesAsync(cancellationToken);

                if (await IsPurchasingAccountingActiveAsync(cancellationToken))
                {
                    var originalJeId = await _dbContext.JournalEntries
                        .AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted
                                    && !e.IsReversal
                                    && e.SourceModule == PurchasingPostingKeys.SourceModule
                                    && e.SourceDocumentType == PurchasingPostingKeys.SupplierRefundDocType
                                    && e.SourceDocumentId == refund.Id
                                    && e.PostingKey == PurchasingPostingKeys.SupplierRefund)
                        .Select(e => (Guid?)e.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (!originalJeId.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Conflict(
                            "OriginalJournalEntryNotFound",
                            message: "Cannot void refund because its original posted journal entry was not found.");
                    }

                    // Reversal dated on cancellation date in an open accounting period (matching VoidSupplierPaymentAsync).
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
                return PurchasingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The supplier refund changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("VoidSupplierRefund", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("VoidSupplierRefund", exception);
                return PurchasingResult.Failure("PurchasingPersistenceFailure");
            }
        }
    }

    public async Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .AsNoTracking()
                .Where(s => s.Id == supplierId)
                .Select(s => new { s.Id, s.Name })
                .SingleOrDefaultAsync(cancellationToken);

            if (supplier is null)
            {
                return PurchasingResult<SupplierPayableSummaryResult>.NotFound("SupplierNotFound", nameof(supplierId));
            }

            var approvedInvoices = await _dbContext.PurchaseInvoices
                .AsNoTracking()
                .Where(i => i.SupplierId == supplierId && i.Status == PurchaseInvoiceStatus.Approved)
                .OrderByDescending(i => i.InvoiceDate)
                .ThenByDescending(i => i.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            if (approvedInvoices.Count == 0)
            {
                return PurchasingResult<SupplierPayableSummaryResult>.Success(
                    new SupplierPayableSummaryResult(0m, 0, []));
            }

            var returnedByInvoice = await _dbContext.PurchaseReturns
                .AsNoTracking()
                .Where(r => r.SupplierId == supplierId && r.Status == PurchaseReturnStatus.Approved)
                .GroupBy(r => r.PurchaseInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(r => r.TotalReturnAmount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var paidByInvoice = await _dbContext.SupplierPayments
                .AsNoTracking()
                .Where(p => p.SupplierId == supplierId && p.Status == SupplierPaymentStatus.Active)
                .GroupBy(p => p.PurchaseInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var creditSettledByInvoice = await _dbContext.SupplierCreditEntries
                .AsNoTracking()
                .Where(c => c.SupplierId == supplierId
                            && c.EntryType == SupplierCreditEntryType.InvoiceSettlement
                            && c.PurchaseInvoiceId != null)
                .GroupBy(c => c.PurchaseInvoiceId!.Value)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(c => c.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var returnCreditsByInvoice = await (
                from entry in _dbContext.SupplierCreditEntries.AsNoTracking()
                join ret in _dbContext.PurchaseReturns.AsNoTracking()
                    on entry.PurchaseReturnId equals ret.Id
                where entry.SupplierId == supplierId
                      && entry.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit
                      && ret.SupplierId == supplierId
                      && ret.Status == PurchaseReturnStatus.Approved
                group entry by ret.PurchaseInvoiceId into g
                select new { InvoiceId = g.Key, Total = g.Sum(c => c.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var lineCountByInvoice = await _dbContext.PurchaseInvoiceLines
                .AsNoTracking()
                .Where(l => _dbContext.PurchaseInvoices.Any(i =>
                    i.Id == l.PurchaseInvoiceId
                    && i.SupplierId == supplierId
                    && i.Status == PurchaseInvoiceStatus.Approved))
                .GroupBy(l => l.PurchaseInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Count, cancellationToken);

            var warehouseIds = approvedInvoices
                .Select(i => i.WarehouseId)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();
            var warehousesById = warehouseIds.Count == 0
                ? new Dictionary<Guid, (string Code, string Name)>()
                : (await _dbContext.Warehouses
                    .AsNoTracking()
                    .Where(w => warehouseIds.Contains(w.Id))
                    .Select(w => new { w.Id, w.Code, w.Name })
                    .ToListAsync(cancellationToken))
                    .ToDictionary(w => w.Id, w => (w.Code, w.Name));

            var openInvoices = new List<PurchaseInvoiceSummaryResult>();
            var unpaidTotal = 0m;

            foreach (var inv in approvedInvoices)
            {
                var totalReturned = returnedByInvoice.GetValueOrDefault(inv.Id);
                var totalPaid = paidByInvoice.GetValueOrDefault(inv.Id);
                var totalSettled = creditSettledByInvoice.GetValueOrDefault(inv.Id);
                var returnCreditsIssued = returnCreditsByInvoice.GetValueOrDefault(inv.Id);

                var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnCreditsIssued);
                var balance = inv.CalculateBalance(effectiveReturned, totalPaid + totalSettled);

                if (balance.RemainingBalance > 0m)
                {
                    unpaidTotal = MoneyValidation.Round2(unpaidTotal + balance.RemainingBalance);
                    string? warehouseCode = null;
                    string? warehouseName = null;
                    if (warehousesById.TryGetValue(inv.WarehouseId, out var wh))
                    {
                        warehouseCode = wh.Code;
                        warehouseName = wh.Name;
                    }

                    openInvoices.Add(new PurchaseInvoiceSummaryResult(
                        inv.Id,
                        inv.InvoiceNumber,
                        inv.SupplierInvoiceNumber,
                        inv.SupplierId,
                        supplier.Name,
                        inv.InvoiceDate,
                        inv.Status,
                        inv.FinalTotal,
                        totalReturned,
                        totalPaid,
                        balance.RemainingBalance,
                        balance.CreditDueInformational,
                        ComputePaymentState(totalPaid + totalSettled, balance.RemainingBalance),
                        inv.Currency,
                        lineCountByInvoice.GetValueOrDefault(inv.Id),
                        inv.CreatedAtUtc,
                        inv.ApprovedAtUtc,
                        inv.WarehouseId,
                        warehouseCode,
                        warehouseName,
                        totalSettled));
                }
            }

            return PurchasingResult<SupplierPayableSummaryResult>.Success(
                new SupplierPayableSummaryResult(unpaidTotal, openInvoices.Count, openInvoices));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierPayableSummaryResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetSupplierPayableSummary", exception);
            return PurchasingResult<SupplierPayableSummaryResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    public async Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(
        SupplierRefundSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var filtered = FilterSupplierRefunds(_dbContext, criteria);
            var totalCount = await filtered.CountAsync(cancellationToken);
            var items = await BuildSupplierRefundsQuery(_dbContext, criteria)
                .ToListAsync(cancellationToken);

            return PurchasingResult<PagedResult<SupplierRefundResult>>.Success(
                new PagedResult<SupplierRefundResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierRefundResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchSupplierRefunds", exception);
            return PurchasingResult<PagedResult<SupplierRefundResult>>.Failure("PurchasingPersistenceFailure");
        }
    }

    private static IQueryable<SupplierRefund> FilterSupplierRefunds(
        ApplicationDbContext dbContext,
        SupplierRefundSearchCriteria criteria)
    {
        var query = dbContext.SupplierRefunds.AsNoTracking();
        if (criteria.SupplierId.HasValue)
        {
            query = query.Where(r => r.SupplierId == criteria.SupplierId.Value);
        }

        if (criteria.FromDate.HasValue)
        {
            query = query.Where(r => r.RefundDate >= criteria.FromDate.Value);
        }

        if (criteria.ToDate.HasValue)
        {
            query = query.Where(r => r.RefundDate <= criteria.ToDate.Value);
        }

        if (criteria.PaymentMethod.HasValue)
        {
            var paymentMethod = criteria.PaymentMethod.Value;
            query = query.Where(r => r.PaymentMethod == paymentMethod);
        }

        if (criteria.Status.HasValue)
        {
            var status = criteria.Status.Value;
            query = query.Where(r => r.Status == status);
        }

        return query;
    }

    internal static IQueryable<SupplierRefundResult> BuildSupplierRefundsQuery(
        ApplicationDbContext dbContext,
        SupplierRefundSearchCriteria criteria)
    {
        var skip = (criteria.PageNumber - 1) * criteria.PageSize;

        return FilterSupplierRefunds(dbContext, criteria)
            .Join(
                dbContext.Suppliers.AsNoTracking(),
                r => r.SupplierId,
                s => s.Id,
                (r, s) => new { r, SupplierName = s.Name })
            .OrderByDescending(x => x.r.RefundDate)
            .ThenByDescending(x => x.r.CreatedAtUtc)
            .ThenByDescending(x => x.r.Id)
            .Skip(skip)
            .Take(criteria.PageSize)
            .Select(x => new SupplierRefundResult(
                x.r.Id,
                x.r.RefundNumber,
                x.r.SupplierId,
                x.SupplierName,
                x.r.PurchaseReturnId,
                x.r.Amount,
                x.r.Currency,
                x.r.RefundDate,
                x.r.PaymentMethod,
                x.r.ReferenceNumber,
                x.r.Notes,
                x.r.CreatedAtUtc,
                x.r.CreatedByUserId,
                x.r.Status,
                x.r.VoidedAtUtc,
                x.r.VoidedByUserId,
                x.r.VoidReason));
    }

    public async Task<PurchasingResult<SupplierStatementResult>> GetSupplierStatementAsync(
        SupplierStatementCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var supplier = await _dbContext.Suppliers
                .AsNoTracking()
                .Where(s => s.Id == criteria.SupplierId)
                .Select(s => new { s.Id, s.Name })
                .SingleOrDefaultAsync(cancellationToken);

            if (supplier is null)
            {
                return PurchasingResult<SupplierStatementResult>.NotFound("SupplierNotFound", nameof(criteria.SupplierId));
            }

            var approvedInvoices = await _dbContext.PurchaseInvoices
                .AsNoTracking()
                .Where(i => i.SupplierId == supplier.Id && i.Status == PurchaseInvoiceStatus.Approved)
                .ToListAsync(cancellationToken);

            var payments = await _dbContext.SupplierPayments
                .AsNoTracking()
                .Where(p => p.SupplierId == supplier.Id)
                .ToListAsync(cancellationToken);

            var approvedReturns = await _dbContext.PurchaseReturns
                .AsNoTracking()
                .Where(r => r.SupplierId == supplier.Id && r.Status == PurchaseReturnStatus.Approved)
                .ToListAsync(cancellationToken);

            var refunds = await _dbContext.SupplierRefunds
                .AsNoTracking()
                .Where(r => r.SupplierId == supplier.Id)
                .ToListAsync(cancellationToken);

            var creditEntries = await _dbContext.SupplierCreditEntries
                .AsNoTracking()
                .Where(e => e.SupplierId == supplier.Id)
                .OrderBy(e => e.OccurredAtUtc)
                .ThenBy(e => e.Id)
                .ToListAsync(cancellationToken);

            var statement = BuildSupplierStatement(
                supplier.Id,
                supplier.Name,
                criteria,
                approvedInvoices,
                payments,
                approvedReturns,
                refunds,
                creditEntries);

            return PurchasingResult<SupplierStatementResult>.Success(statement);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierStatementResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetSupplierStatement", exception);
            return PurchasingResult<SupplierStatementResult>.Failure("PurchasingPersistenceFailure");
        }
    }

    internal static SupplierStatementResult BuildSupplierStatement(
        Guid supplierId,
        string supplierName,
        SupplierStatementCriteria criteria,
        IReadOnlyList<PurchaseInvoice> approvedInvoices,
        IReadOnlyList<SupplierPayment> payments,
        IReadOnlyList<PurchaseReturn> approvedReturns,
        IReadOnlyList<SupplierRefund> refunds,
        IReadOnlyList<SupplierCreditEntry> creditEntries)
    {
        var invoiceNumbersById = approvedInvoices.ToDictionary(i => i.Id, i => i.InvoiceNumber);
        var returnInvoiceIdByReturnId = approvedReturns.ToDictionary(r => r.Id, r => r.PurchaseInvoiceId);

        var timeline = new List<(
            DateOnly Date,
            DateTimeOffset At,
            string DocNo,
            SupplierStatementEntryType Type,
            string Status,
            bool IsVoided,
            decimal Debit,
            decimal Credit,
            decimal? ReferenceAmount,
            string? Notes,
            Guid? TargetId)>();

        foreach (var inv in approvedInvoices)
        {
            timeline.Add((
                inv.InvoiceDate,
                inv.ApprovedAtUtc ?? inv.CreatedAtUtc,
                inv.InvoiceNumber,
                SupplierStatementEntryType.PurchaseInvoice,
                "Approved",
                false,
                0m,
                inv.FinalTotal,
                null,
                inv.Notes,
                inv.Id));
        }

        foreach (var pay in payments)
        {
            var isVoided = pay.Status == SupplierPaymentStatus.Voided;
            var statusLabel = isVoided ? "Voided" : "Active";
            var note = isVoided && !string.IsNullOrWhiteSpace(pay.VoidReason)
                ? $"Voided: {pay.VoidReason}"
                : pay.Notes;

            timeline.Add((
                pay.PaymentDate,
                pay.CreatedAtUtc,
                pay.PaymentNumber,
                SupplierStatementEntryType.SupplierPayment,
                statusLabel,
                isVoided,
                pay.Amount,
                0m,
                null,
                note,
                pay.Id));
        }

        foreach (var ret in approvedReturns)
        {
            if (ret.TotalReturnAmount > 0m)
            {
                timeline.Add((
                    ret.ReturnDate,
                    ret.ApprovedAtUtc ?? ret.CreatedAtUtc,
                    ret.ReturnNumber,
                    SupplierStatementEntryType.PurchaseReturn,
                    "Approved",
                    false,
                    ret.TotalReturnAmount,
                    0m,
                    null,
                    ret.Reason,
                    ret.Id));
            }
        }

        foreach (var refund in refunds)
        {
            var isVoided = refund.Status == SupplierRefundStatus.Voided;
            var statusLabel = isVoided ? "Voided" : "Active";
            var note = isVoided && !string.IsNullOrWhiteSpace(refund.VoidReason)
                ? $"Voided: {refund.VoidReason}"
                : refund.Notes;

            timeline.Add((
                refund.RefundDate,
                refund.CreatedAtUtc,
                refund.RefundNumber,
                SupplierStatementEntryType.SupplierRefund,
                statusLabel,
                isVoided,
                0m,
                refund.Amount,
                null,
                note,
                refund.Id));
        }

        foreach (var entry in creditEntries)
        {
            var entryDate = DateOnly.FromDateTime(entry.OccurredAtUtc.UtcDateTime);

            if (entry.EntryType == SupplierCreditEntryType.InvoiceSettlement)
            {
                // Internal reallocation from Supplier Credit to Invoice Payable: zero net balance impact.
                var invoiceNo = entry.PurchaseInvoiceId.HasValue
                    ? invoiceNumbersById.GetValueOrDefault(entry.PurchaseInvoiceId.Value, "—")
                    : "—";
                timeline.Add((
                    entryDate,
                    entry.OccurredAtUtc,
                    invoiceNo,
                    SupplierStatementEntryType.CreditSettlement,
                    "Applied",
                    false,
                    0m,
                    0m,
                    entry.Amount,
                    entry.Notes,
                    entry.PurchaseInvoiceId));
            }
            else if (entry.EntryType == SupplierCreditEntryType.OpeningBalance)
            {
                var isCredit = entry.Direction == SupplierCreditDirection.Credit;
                timeline.Add((
                    entryDate,
                    entry.OccurredAtUtc,
                    "—",
                    SupplierStatementEntryType.OpeningBalance,
                    "Posted",
                    false,
                    isCredit ? entry.Amount : 0m,
                    isCredit ? 0m : entry.Amount,
                    null,
                    entry.Notes,
                    null));
            }
        }

        var ordered = timeline
            .OrderBy(x => x.Date)
            .ThenBy(x => x.At)
            .ThenBy(x => x.DocNo)
            .ToList();

        decimal openingBalance = 0m;
        decimal runningBalance = 0m;
        decimal totalPeriodDebit = 0m;
        decimal totalPeriodCredit = 0m;
        var rows = new List<SupplierStatementRow>();

        foreach (var item in ordered)
        {
            // AP liability convention: Credit (invoice/refund) increases net payable; Debit (payment/return) decreases it.
            var delta = item.IsVoided ? 0m : MoneyValidation.Round2(item.Credit - item.Debit);

            if (criteria.FromDate.HasValue && item.Date < criteria.FromDate.Value)
            {
                openingBalance = MoneyValidation.Round2(openingBalance + delta);
                runningBalance = openingBalance;
                continue;
            }

            if (criteria.ToDate.HasValue && item.Date > criteria.ToDate.Value)
            {
                continue;
            }

            if (!item.IsVoided)
            {
                totalPeriodDebit = MoneyValidation.Round2(totalPeriodDebit + item.Debit);
                totalPeriodCredit = MoneyValidation.Round2(totalPeriodCredit + item.Credit);
            }

            runningBalance = MoneyValidation.Round2(runningBalance + delta);
            rows.Add(new SupplierStatementRow(
                item.Date,
                item.At,
                item.DocNo,
                item.Type,
                item.Status,
                item.IsVoided,
                item.Debit,
                item.Credit,
                runningBalance,
                item.ReferenceAmount,
                item.Notes,
                item.TargetId));
        }

        var closingBalance = runningBalance;

        // Compute current UnpaidPayableBalance with the exact same logic as GetSupplierPayableSummaryAsync.
        var returnedByInvoice = approvedReturns
            .GroupBy(r => r.PurchaseInvoiceId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.TotalReturnAmount));

        var paidByInvoice = payments
            .Where(p => p.Status == SupplierPaymentStatus.Active)
            .GroupBy(p => p.PurchaseInvoiceId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));

        var creditSettledByInvoice = creditEntries
            .Where(c => c.EntryType == SupplierCreditEntryType.InvoiceSettlement && c.PurchaseInvoiceId.HasValue)
            .GroupBy(c => c.PurchaseInvoiceId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Amount));

        var returnCreditsByInvoice = creditEntries
            .Where(c => c.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit
                        && c.PurchaseReturnId.HasValue
                        && returnInvoiceIdByReturnId.ContainsKey(c.PurchaseReturnId.Value))
            .GroupBy(c => returnInvoiceIdByReturnId[c.PurchaseReturnId!.Value])
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Amount));

        var unpaidPayable = 0m;
        foreach (var inv in approvedInvoices)
        {
            var totalReturned = returnedByInvoice.GetValueOrDefault(inv.Id);
            var totalPaid = paidByInvoice.GetValueOrDefault(inv.Id);
            var totalSettled = creditSettledByInvoice.GetValueOrDefault(inv.Id);
            var returnCreditsIssued = returnCreditsByInvoice.GetValueOrDefault(inv.Id);

            var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnCreditsIssued);
            var balance = inv.CalculateBalance(effectiveReturned, totalPaid + totalSettled);
            if (balance.RemainingBalance > 0m)
            {
                unpaidPayable = MoneyValidation.Round2(unpaidPayable + balance.RemainingBalance);
            }
        }

        var supplierCreditBalance = MoneyValidation.Round2(creditEntries.Sum(e => e.SignedAmount));
        var netBalance = MoneyValidation.Round2(unpaidPayable - supplierCreditBalance);

        var creditResults = creditEntries.Select(e => new SupplierCreditEntryResult(
            e.Id,
            e.SupplierId,
            e.EntryType,
            e.Direction,
            e.Amount,
            e.PurchaseReturnId,
            e.PurchaseInvoiceId,
            e.SupplierRefundId,
            e.Notes,
            e.OccurredAtUtc,
            e.PerformedByUserId)).ToList();

        return new SupplierStatementResult(
            supplierId,
            supplierName,
            criteria.FromDate,
            criteria.ToDate,
            openingBalance,
            totalPeriodDebit,
            totalPeriodCredit,
            closingBalance,
            unpaidPayable,
            supplierCreditBalance,
            netBalance,
            rows,
            creditResults);
    }

    private async Task<bool> IsPurchasingAccountingActiveAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.AccountingSettings
            .AsNoTracking()
            .AnyAsync(s => s.Id == AccountingSettings.SingletonId && s.CutoverDate != null, cancellationToken);
    }

    private async Task<decimal> GetCreditSettledForInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(c => c.PurchaseInvoiceId == invoiceId && c.EntryType == SupplierCreditEntryType.InvoiceSettlement)
            .SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0m;
    }

    private async Task<decimal> GetReturnOverpaymentCreditsIssuedForInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(c => c.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit
                        && c.PurchaseReturnId != null
                        && _dbContext.PurchaseReturns.Any(r =>
                            r.Id == c.PurchaseReturnId.Value
                            && r.PurchaseInvoiceId == invoiceId
                            && r.Status == PurchaseReturnStatus.Approved))
            .SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0m;
    }

    internal static decimal ComputeEffectiveReturnedPayableReduction(
        decimal totalApprovedReturned,
        decimal returnOverpaymentCreditsIssued)
    {
        var effective = MoneyValidation.Round2(totalApprovedReturned - returnOverpaymentCreditsIssued);
        return Math.Max(0m, effective);
    }

    internal readonly record struct InvoiceSummaryBalance(
        decimal NetPayable,
        decimal RemainingBalance,
        decimal CreditDueInformational,
        InvoicePaymentState PaymentState);

    internal static InvoiceSummaryBalance ComputeInvoiceSummaryBalance(
        decimal finalTotal,
        decimal totalReturned,
        decimal totalPaid,
        decimal totalCreditSettled,
        decimal returnOverpaymentCreditsIssued)
    {
        var effectiveReturned = ComputeEffectiveReturnedPayableReduction(totalReturned, returnOverpaymentCreditsIssued);
        var totalApplied = MoneyValidation.Round2(totalPaid + totalCreditSettled);
        MoneyValidation.EnsureNonNegative(effectiveReturned, nameof(totalReturned));
        MoneyValidation.EnsureNonNegative(totalApplied, nameof(totalPaid));

        var netPayable = Math.Max(0m, finalTotal - effectiveReturned);
        var remainingBalance = Math.Max(0m, finalTotal - effectiveReturned - totalApplied);
        var creditDueInformational = Math.Max(0m, effectiveReturned + totalApplied - finalTotal);
        var paymentState = ComputePaymentState(totalApplied, remainingBalance);

        return new InvoiceSummaryBalance(netPayable, remainingBalance, creditDueInformational, paymentState);
    }

    private async Task<decimal> CalculateSupplierCreditBalanceAsync(Guid supplierId, CancellationToken cancellationToken)
    {
        var net = await _dbContext.SupplierCreditEntries
            .AsNoTracking()
            .Where(e => e.SupplierId == supplierId)
            .SumAsync(
                e => (decimal?)(e.Direction == SupplierCreditDirection.Credit ? e.Amount : -e.Amount),
                cancellationToken) ?? 0m;

        return MoneyValidation.Round2(net);
    }

    private static PurchasingResult MapPostingFailure(PostingResult postingResult)
    {
        if (postingResult.Outcome == PostingOutcome.Cancelled)
        {
            return PurchasingResult.Cancelled();
        }

        var errors = (postingResult.Errors ?? [])
            .Select(e => new PurchasingError(e.Code, e.Field, e.Message))
            .ToArray();

        return postingResult.Outcome switch
        {
            PostingOutcome.ValidationFailed => PurchasingResult.Validation(errors),
            PostingOutcome.NotFound => new PurchasingResult(PurchasingOutcome.NotFound, errors),
            PostingOutcome.PeriodClosed or
            PostingOutcome.BeforeCutoverDate or
            PostingOutcome.DuplicatePosting or
            PostingOutcome.AccountMappingMissing or
            PostingOutcome.AccountInactiveOrNonPostable or
            PostingOutcome.AlreadyReversed or
            PostingOutcome.Conflict => new PurchasingResult(PurchasingOutcome.Conflict, errors),
            _ => new PurchasingResult(PurchasingOutcome.Failure, errors)
        };
    }

    private static PurchasingResult<T> MapPostingFailure<T>(PostingResult postingResult)
    {
        var nonGeneric = MapPostingFailure(postingResult);
        return MapNonSuccessResult<T>(nonGeneric);
    }

    private static PurchasingResult<T> MapNonSuccessResult<T>(PurchasingResult result)
    {
        return new PurchasingResult<T>(result.Outcome, default, result.Errors);
    }

    private static InvoicePaymentState ComputePaymentState(decimal totalPaid, decimal remainingBalance)
    {
        if (remainingBalance == 0m)
        {
            return InvoicePaymentState.Paid;
        }

        return totalPaid > 0m ? InvoicePaymentState.PartiallyPaid : InvoicePaymentState.Unpaid;
    }

    private void LogPersistenceFailure(string operation, Exception exception)
    {
        _logger.LogError(exception, "Purchasing persistence operation '{Operation}' failed.", operation);
    }

    private async Task<Dictionary<(Guid ProductVariantId, Guid UnitOfMeasureId), ActiveVariantUnitMetadata>> LoadActiveVariantUnitsMapAsync(
        IReadOnlyList<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from vu in _dbContext.ProductVariantUnits.AsNoTracking()
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
            where variantIds.Contains(vu.ProductVariantId) && vu.IsActive && u.IsActive
            select new ActiveVariantUnitMetadata(
                vu.ProductVariantId,
                vu.UnitOfMeasureId,
                u.Name,
                vu.ConversionFactor,
                u.AllowFractions))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => (r.ProductVariantId, r.UnitOfMeasureId));
    }

    private sealed record VariantMetadata(Guid VariantId, Guid ProductId, string Sku);

    private sealed record ActiveVariantUnitMetadata(
        Guid ProductVariantId,
        Guid UnitOfMeasureId,
        string UnitName,
        decimal ConversionFactor,
        bool AllowFractions);
}
