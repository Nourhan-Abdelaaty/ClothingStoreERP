using System.Data.Common;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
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
    private readonly ILogger<PurchasingStore> _logger;

    public PurchasingStore(ApplicationDbContext dbContext, ILogger<PurchasingStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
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
                select new { invoice, supplier };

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
                    x.invoice.ApprovedAtUtc
                })
                .ToListAsync(cancellationToken);

            var invoiceIds = pageRows.Select(r => r.Id).ToList();
            var returnedByInvoice = await _dbContext.PurchaseReturns
                .AsNoTracking()
                .Where(r => invoiceIds.Contains(r.PurchaseInvoiceId) && r.Status == PurchaseReturnStatus.Approved)
                .GroupBy(r => r.PurchaseInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(r => r.TotalReturnAmount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var paidByInvoice = await _dbContext.SupplierPayments
                .AsNoTracking()
                .Where(p => invoiceIds.Contains(p.PurchaseInvoiceId) && p.Status == SupplierPaymentStatus.Active)
                .GroupBy(p => p.PurchaseInvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, cancellationToken);

            var items = pageRows.Select(r =>
            {
                var totalReturned = returnedByInvoice.GetValueOrDefault(r.Id);
                var totalPaid = paidByInvoice.GetValueOrDefault(r.Id);
                var remaining = Math.Max(0m, r.FinalTotal - totalReturned - totalPaid);
                var creditDue = Math.Max(0m, totalReturned + totalPaid - r.FinalTotal);
                var paymentState = ComputePaymentState(totalPaid, remaining);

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
                    remaining,
                    creditDue,
                    paymentState,
                    r.Currency,
                    r.LineCount,
                    r.CreatedAtUtc,
                    r.ApprovedAtUtc);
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
                where i.Id == invoiceId
                select new { Invoice = i, SupplierName = sup.Name, SupplierIsActive = sup.IsActive })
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

            var returns = await _dbContext.PurchaseReturns
                .AsNoTracking()
                .Where(r => r.PurchaseInvoiceId == invoiceId)
                .OrderByDescending(r => r.ReturnDate)
                .ThenByDescending(r => r.CreatedAtUtc)
                .Select(r => new PurchaseReturnSummaryResult(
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
                    r.ApprovedAtUtc))
                .ToListAsync(cancellationToken);

            var totalReturned = returns
                .Where(r => r.Status == PurchaseReturnStatus.Approved)
                .Sum(r => r.TotalReturnAmount);
            var totalPaid = payments
                .Where(p => p.Status == SupplierPaymentStatus.Active)
                .Sum(p => p.Amount);
            var balance = inv.CalculateBalance(totalReturned, totalPaid);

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
                    Math.Max(0m, r.Line.AcceptedQuantity - returnedQty));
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
                ComputePaymentState(totalPaid, balance.RemainingBalance),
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
                inv.InitialPaymentReferenceNumber);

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

                lines.Add(PurchaseInvoiceLine.Create(
                    invoiceId,
                    variant.ProductId,
                    variant.VariantId,
                    variant.Sku,
                    lineInput.Quantity,
                    lineInput.AcceptedQuantity,
                    lineInput.RejectedQuantity,
                    lineInput.UnitPurchasePrice,
                    lineInput.RejectionReason));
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

                    newLines.Add(PurchaseInvoiceLine.Create(
                        invoice.Id,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        lineInput.Quantity,
                        lineInput.AcceptedQuantity,
                        lineInput.RejectedQuantity,
                        lineInput.UnitPurchasePrice,
                        lineInput.RejectionReason));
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
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Failure("DefaultWarehouseMissing");
                }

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

                        var balanceAfter = balance.ApplyMovement(
                            StockMovementDirection.Increase,
                            line.AcceptedQuantity,
                            timestampUtc);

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
                            line.AcceptedQuantity,
                            balanceAfter,
                            invoice.Id,
                            timestampUtc,
                            performedByUserId,
                            reason: $"Purchase invoice {invoice.InvoiceNumber}");

                        _dbContext.StockMovements.Add(movement);
                    }
                }

                invoice.Approve(timestampUtc, performedByUserId);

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
                    var initialPayment = SupplierPayment.Create(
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

                var balance = invoice.CalculateBalance(totalReturned, totalPaid);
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
        try
        {
            var payment = await _dbContext.SupplierPayments
                .SingleOrDefaultAsync(p => p.Id == input.PaymentId, cancellationToken);

            if (payment is null)
            {
                return PurchasingResult.NotFound("PaymentNotFound");
            }

            if (payment.Status == SupplierPaymentStatus.Voided)
            {
                return PurchasingResult.Conflict("PaymentAlreadyVoided", null, "This payment has already been voided.");
            }

            payment.Void(input.Reason, timestampUtc, performedByUserId);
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
            return MapDbUpdateException("VoidSupplierPayment", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException or ArgumentException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("VoidSupplierPayment", exception);
            return PurchasingResult.Failure("PurchasingPersistenceFailure");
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
                select new { r, inv.InvoiceNumber, SupplierName = sup.Name };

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
                    x.r.ApprovedAtUtc))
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
                where r.Id == returnId
                select new { Return = r, inv.InvoiceNumber, SupplierName = sup.Name })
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
                    rl.Notes))
                .ToListAsync(cancellationToken);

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
                lines));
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

    public async Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Failure("DefaultWarehouseMissing");
            }

            var invoice = await _dbContext.PurchaseInvoices
                .AsNoTracking()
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

            var activeWarehouseId = warehouseId.Value;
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
                    AvailableStock = balance != null ? balance.QuantityOnHand : 0m
                })
                .ToListAsync(cancellationToken);

            var returnedByLine = await (
                from rl in _dbContext.PurchaseReturnLines.AsNoTracking()
                join pr in _dbContext.PurchaseReturns.AsNoTracking() on rl.PurchaseReturnId equals pr.Id
                where pr.PurchaseInvoiceId == invoiceId && pr.Status == PurchaseReturnStatus.Approved
                group rl by rl.PurchaseInvoiceLineId into g
                select new { LineId = g.Key, Qty = g.Sum(x => x.ReturnQuantity) })
                .ToDictionaryAsync(x => x.LineId, x => x.Qty, cancellationToken);

            var items = lineRows.Select(r =>
            {
                var returned = returnedByLine.GetValueOrDefault(r.Id);
                return new ReturnableInvoiceLineResult(
                    r.Id,
                    r.ProductId,
                    r.ProductName,
                    r.ProductVariantId,
                    r.Sku,
                    r.AcceptedQuantity,
                    returned,
                    Math.Max(0m, r.AcceptedQuantity - returned),
                    r.AvailableStock,
                    r.UnitPurchasePrice);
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

            var returnId = Guid.NewGuid();
            var lines = new List<PurchaseReturnLine>(input.Lines.Count);
            foreach (var lineInput in input.Lines)
            {
                if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                {
                    return PurchasingResult<Guid>.Validation(new PurchasingError("LineNotReturnable", nameof(lineInput.PurchaseInvoiceLineId)));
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

                lines.Add(PurchaseReturnLine.Create(
                    returnId,
                    origLine.Id,
                    origLine.ProductId,
                    origLine.ProductVariantId,
                    origLine.SkuSnapshot,
                    lineInput.ReturnQuantity,
                    origLine.UnitPurchasePrice,
                    lineInput.Notes));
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

                var newLines = new List<PurchaseReturnLine>(input.Lines.Count);
                foreach (var lineInput in input.Lines)
                {
                    if (!invoiceLinesById.TryGetValue(lineInput.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                    {
                        await RollbackSafelyAsync(transaction);
                        return PurchasingResult.Validation(new PurchasingError("LineNotReturnable"));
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

                    newLines.Add(PurchaseReturnLine.Create(
                        purchaseReturn.Id,
                        origLine.Id,
                        origLine.ProductId,
                        origLine.ProductVariantId,
                        origLine.SkuSnapshot,
                        lineInput.ReturnQuantity,
                        origLine.UnitPurchasePrice,
                        lineInput.Notes));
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

    public async Task<PurchasingResult> ApprovePurchaseReturnAsync(
        Guid returnId,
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
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Failure("DefaultWarehouseMissing");
                }

                var purchaseReturnHeader = await _dbContext.PurchaseReturns
                    .AsNoTracking()
                    .Where(r => r.Id == returnId)
                    .Select(r => new { r.Id, r.PurchaseInvoiceId })
                    .SingleOrDefaultAsync(cancellationToken);

                if (purchaseReturnHeader is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.NotFound("ReturnNotFound");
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

                if (purchaseReturn.Status != PurchaseReturnStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("InvalidReturnStatus", null, "Only Draft returns can be approved.");
                }

                var alreadyPosted = await _dbContext.StockMovements
                    .AsNoTracking()
                    .AnyAsync(m => m.PurchaseReturnId == returnId, cancellationToken);

                if (alreadyPosted)
                {
                    await RollbackSafelyAsync(transaction);
                    return PurchasingResult.Conflict("DuplicateStockMovement", null, "Inventory movements have already been posted for this return.");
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

                var variantIds = purchaseReturn.Lines.Select(l => l.ProductVariantId).Distinct().OrderBy(id => id).ToList();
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

                var invoiceLinesById = invoice.Lines.ToDictionary(l => l.Id);
                var returnedByLine = await GetApprovedReturnedQuantitiesAsync(invoice.Id, cancellationToken);
                var variants = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
                var balances = await _dbContext.StockBalances
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

                foreach (var line in purchaseReturn.Lines)
                {
                    if (!invoiceLinesById.TryGetValue(line.PurchaseInvoiceLineId, out var origLine) || origLine.AcceptedQuantity <= 0m)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.Validation(new PurchasingError("LineNotReturnable"));
                    }

                    var remaining = origLine.AcceptedQuantity - returnedByLine.GetValueOrDefault(origLine.Id);
                    if (line.ReturnQuantity > remaining)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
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
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.NotFound("VariantNotFound");
                    }

                    if (!balances.TryGetValue(line.ProductVariantId, out var balance))
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.InsufficientStock(variant.Sku, line.ReturnQuantity, 0m);
                    }

                    decimal balanceAfter;
                    try
                    {
                        balanceAfter = balance.ApplyMovement(
                            StockMovementDirection.Decrease,
                            line.ReturnQuantity,
                            timestampUtc);
                    }
                    catch (InsufficientStockException insufficient)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return PurchasingResult.InsufficientStock(
                            variant.Sku,
                            insufficient.RequestedQuantity,
                            insufficient.AvailableQuantity);
                    }

                    var movement = StockMovement.CreatePurchaseReturn(
                        warehouseId.Value,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        line.ReturnQuantity,
                        balanceAfter,
                        purchaseReturn.Id,
                        timestampUtc,
                        performedByUserId,
                        reason: purchaseReturn.Reason);

                    _dbContext.StockMovements.Add(movement);
                }

                purchaseReturn.Approve(timestampUtc, performedByUserId);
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
                return PurchasingResult.Conflict("ConcurrencyConflict", null, "The return or stock balance changed concurrently. Please retry.");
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

    private PurchasingResult MapDbUpdateException(string operation, DbUpdateException exception)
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

    private sealed record VariantMetadata(Guid VariantId, Guid ProductId, string Sku);
}
