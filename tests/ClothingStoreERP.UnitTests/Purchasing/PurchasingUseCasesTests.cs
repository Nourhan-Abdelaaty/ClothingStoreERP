using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class PurchasingUseCasesTests
{
    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 12, 20);
    private const string AdminUserId = "admin-user-1";

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakePurchasingStore : IPurchasingStore
    {
        public DateTimeOffset? LastTimestamp { get; private set; }
        public CreateSupplierInput? LastCreateSupplierInput { get; private set; }
        public CreatePurchaseInvoiceInput? LastCreateInvoiceInput { get; private set; }
        public UpdatePurchaseInvoiceInput? LastUpdateInvoiceInput { get; private set; }
        public CreatePurchaseReturnInput? LastCreateReturnInput { get; private set; }
        public UpdatePurchaseReturnInput? LastUpdateReturnInput { get; private set; }
        public RecordSupplierPaymentInput? LastPaymentInput { get; private set; }
        public bool ThrowCanceled { get; set; }

        public Dictionary<Guid, Supplier> Suppliers { get; } = [];
        public Dictionary<Guid, PurchaseInvoice> Invoices { get; } = [];
        public Dictionary<Guid, SupplierPayment> Payments { get; } = [];
        public Dictionary<Guid, PurchaseReturn> Returns { get; } = [];
        public Dictionary<Guid, decimal> StockByVariant { get; } = [];

        public Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(Guid supplierId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<SupplierPayableSummaryResult>.Success(new SupplierPayableSummaryResult(0m, 0, [])));

        public Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(
            SupplierSearchCriteria criteria,
            CancellationToken cancellationToken)
        {
            if (ThrowCanceled) throw new OperationCanceledException();
            var items = Suppliers.Values
                .Where(s => string.IsNullOrEmpty(criteria.Name) || s.Name.Contains(criteria.Name, StringComparison.OrdinalIgnoreCase))
                .Where(s => !criteria.IsActive.HasValue || s.IsActive == criteria.IsActive.Value)
                .Select(s => new SupplierResult(s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes, s.IsActive, s.CreatedAtUtc, s.CreatedByUserId, s.UpdatedAtUtc, s.UpdatedByUserId))
                .ToList();
            return Task.FromResult(PurchasingResult<PagedResult<SupplierResult>>.Success(
                new PagedResult<SupplierResult>(items, criteria.PageNumber, criteria.PageSize, items.Count)));
        }

        public Task<PurchasingResult<SupplierResult>> GetSupplierAsync(Guid supplierId, CancellationToken cancellationToken)
        {
            if (!Suppliers.TryGetValue(supplierId, out var s))
            {
                return Task.FromResult(PurchasingResult<SupplierResult>.NotFound("SupplierNotFound"));
            }

            return Task.FromResult(PurchasingResult<SupplierResult>.Success(
                new SupplierResult(s.Id, s.Name, s.Phone, s.Email, s.Address, s.Notes, s.IsActive, s.CreatedAtUtc, s.CreatedByUserId, s.UpdatedAtUtc, s.UpdatedByUserId)));
        }

        public Task<PurchasingResult<Guid>> CreateSupplierAsync(
            CreateSupplierInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            if (ThrowCanceled) throw new OperationCanceledException();
            LastTimestamp = timestampUtc;
            LastCreateSupplierInput = input;

            var key = input.Name.Trim().ToUpperInvariant();
            if (Suppliers.Values.Any(s => s.GetNameComparisonKey() == key))
            {
                return Task.FromResult(PurchasingResult<Guid>.Conflict("DuplicateSupplierName", nameof(input.Name)));
            }

            var supplier = Supplier.Create(input.Name, timestampUtc, performedByUserId, input.Phone, input.Email, input.Address, input.Notes);
            Suppliers[supplier.Id] = supplier;
            return Task.FromResult(PurchasingResult<Guid>.Success(supplier.Id));
        }

        public Task<PurchasingResult> UpdateSupplierAsync(
            UpdateSupplierInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastTimestamp = timestampUtc;
            if (!Suppliers.TryGetValue(input.SupplierId, out var supplier))
            {
                return Task.FromResult(PurchasingResult.NotFound("SupplierNotFound"));
            }

            supplier.UpdateDetails(input.Name, timestampUtc, performedByUserId, input.Phone, input.Email, input.Address, input.Notes);
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult> SetSupplierActiveStateAsync(
            Guid supplierId,
            bool isActive,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastTimestamp = timestampUtc;
            if (!Suppliers.TryGetValue(supplierId, out var supplier))
            {
                return Task.FromResult(PurchasingResult.NotFound("SupplierNotFound"));
            }

            if (isActive) supplier.Activate(timestampUtc, performedByUserId);
            else supplier.Deactivate(timestampUtc, performedByUserId);
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(
            PurchaseInvoiceSearchCriteria criteria,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Success(
                new PagedResult<PurchaseInvoiceSummaryResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken)
        {
            if (!Invoices.TryGetValue(invoiceId, out var inv))
            {
                return Task.FromResult(PurchasingResult<PurchaseInvoiceDetailResult>.NotFound("InvoiceNotFound"));
            }

            var totalReturned = Returns.Values
                .Where(r => r.PurchaseInvoiceId == inv.Id && r.Status == PurchaseReturnStatus.Approved)
                .Sum(r => r.TotalReturnAmount);
            var totalPaid = Payments.Values
                .Where(p => p.PurchaseInvoiceId == inv.Id && p.Status == SupplierPaymentStatus.Active)
                .Sum(p => p.Amount);
            var balance = inv.CalculateBalance(totalReturned, totalPaid);
            var paymentState = balance.RemainingBalance == 0m
                ? InvoicePaymentState.Paid
                : totalPaid > 0m ? InvoicePaymentState.PartiallyPaid : InvoicePaymentState.Unpaid;

            var detail = new PurchaseInvoiceDetailResult(
                inv.Id,
                inv.InvoiceNumber,
                inv.SupplierInvoiceNumber,
                inv.SupplierId,
                Suppliers[inv.SupplierId].Name,
                Suppliers[inv.SupplierId].IsActive,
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
                paymentState,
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
                inv.Lines.Select(l => new PurchaseInvoiceLineResult(
                    l.Id, l.ProductId, "Product", l.ProductVariantId, l.SkuSnapshot, l.SkuSnapshot,
                    l.Quantity, l.AcceptedQuantity, l.RejectedQuantity, l.UnitPurchasePrice, l.LineTotal,
                    l.RejectionReason, 0m, l.AcceptedQuantity)).ToList(),
                [],
                [],
                inv.InitialPaidAmount,
                inv.InitialPaymentMethod,
                inv.InitialPaymentReferenceNumber);
            return Task.FromResult(PurchasingResult<PurchaseInvoiceDetailResult>.Success(detail));
        }

        public Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(
            CreatePurchaseInvoiceInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastTimestamp = timestampUtc;
            LastCreateInvoiceInput = input;

            if (!Suppliers.TryGetValue(input.SupplierId, out var supplier))
            {
                return Task.FromResult(PurchasingResult<Guid>.NotFound("SupplierNotFound"));
            }

            if (!supplier.IsActive)
            {
                return Task.FromResult(PurchasingResult<Guid>.Validation(new PurchasingError("SupplierInactive", nameof(input.SupplierId))));
            }

            if (input.SupplierInvoiceNumber is not null)
            {
                var key = input.SupplierInvoiceNumber.Trim().ToUpperInvariant();
                if (Invoices.Values.Any(i => i.SupplierId == input.SupplierId
                    && i.Status != PurchaseInvoiceStatus.Cancelled
                    && i.GetSupplierInvoiceNumberComparisonKey() == key))
                {
                    return Task.FromResult(PurchasingResult<Guid>.Conflict("DuplicateSupplierInvoiceNumber", nameof(input.SupplierInvoiceNumber)));
                }
            }

            var invoiceId = Guid.NewGuid();
            var lines = input.Lines.Select(l => PurchaseInvoiceLine.Create(
                invoiceId, l.ProductId ?? Guid.NewGuid(), l.ProductVariantId, "SKU",
                l.Quantity, l.AcceptedQuantity, l.RejectedQuantity, l.UnitPurchasePrice, l.RejectionReason)).ToList();

            var invoice = PurchaseInvoice.CreateDraft(
                invoiceId,
                PurchaseInvoice.GenerateInvoiceNumber(invoiceId, timestampUtc),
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
            Invoices[invoice.Id] = invoice;
            return Task.FromResult(PurchasingResult<Guid>.Success(invoice.Id));
        }

        public Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(UpdatePurchaseInvoiceInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            LastUpdateInvoiceInput = input;
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult> ApprovePurchaseInvoiceAsync(Guid invoiceId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            if (!Invoices.TryGetValue(invoiceId, out var inv))
            {
                return Task.FromResult(PurchasingResult.NotFound("InvoiceNotFound"));
            }

            if (inv.Status != PurchaseInvoiceStatus.Draft)
            {
                return Task.FromResult(PurchasingResult.Conflict("InvalidInvoiceStatus"));
            }

            inv.Approve(timestampUtc, performedByUserId);
            foreach (var line in inv.Lines.Where(l => l.AcceptedQuantity > 0m))
            {
                StockByVariant[line.ProductVariantId] = StockByVariant.GetValueOrDefault(line.ProductVariantId) + line.AcceptedQuantity;
            }

            if (inv.InitialPaidAmount > 0m)
            {
                if (Payments.Values.Any(p => p.PurchaseInvoiceId == inv.Id))
                {
                    return Task.FromResult(PurchasingResult.Conflict("DuplicateInitialPayment"));
                }

                var paymentId = Guid.NewGuid();
                var payment = SupplierPayment.Create(
                    paymentId,
                    SupplierPayment.GeneratePaymentNumber(paymentId, timestampUtc),
                    inv.Id,
                    inv.SupplierId,
                    inv.InitialPaidAmount,
                    inv.InvoiceDate,
                    inv.InitialPaymentMethod!.Value,
                    timestampUtc,
                    performedByUserId,
                    inv.InitialPaymentMethod.Value == PaymentMethod.Cash ? null : inv.InitialPaymentReferenceNumber);
                Payments[payment.Id] = payment;
            }

            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult> CancelPurchaseInvoiceAsync(Guid invoiceId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            if (!Invoices.TryGetValue(invoiceId, out var inv))
            {
                return Task.FromResult(PurchasingResult.NotFound("InvoiceNotFound"));
            }

            inv.Cancel(timestampUtc, performedByUserId);
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(SupplierPaymentSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<PagedResult<SupplierPaymentResult>>.Success(new PagedResult<SupplierPaymentResult>([], criteria.PageNumber, criteria.PageSize, 0)));

        public Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<SupplierPaymentResult>.NotFound("PaymentNotFound"));

        public Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(
            RecordSupplierPaymentInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastTimestamp = timestampUtc;
            LastPaymentInput = input;

            if (!Invoices.TryGetValue(input.PurchaseInvoiceId, out var inv))
            {
                return Task.FromResult(PurchasingResult<Guid>.NotFound("InvoiceNotFound"));
            }

            if (inv.Status != PurchaseInvoiceStatus.Approved)
            {
                return Task.FromResult(PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceNotApproved", nameof(input.PurchaseInvoiceId))));
            }

            var totalReturned = Returns.Values
                .Where(r => r.PurchaseInvoiceId == inv.Id && r.Status == PurchaseReturnStatus.Approved)
                .Sum(r => r.TotalReturnAmount);
            var totalPaid = Payments.Values
                .Where(p => p.PurchaseInvoiceId == inv.Id && p.Status == SupplierPaymentStatus.Active)
                .Sum(p => p.Amount);
            var balance = inv.CalculateBalance(totalReturned, totalPaid);

            if (input.Amount > balance.RemainingBalance)
            {
                return Task.FromResult(PurchasingResult<Guid>.Validation(new PurchasingError(
                    "PaymentExceedsOutstanding",
                    nameof(input.Amount),
                    RemainingBalance: balance.RemainingBalance)));
            }

            var paymentId = Guid.NewGuid();
            var payment = SupplierPayment.Create(
                paymentId, SupplierPayment.GeneratePaymentNumber(paymentId, timestampUtc),
                inv.Id, inv.SupplierId, input.Amount, input.PaymentDate, input.PaymentMethod,
                timestampUtc, performedByUserId, input.ReferenceNumber, input.Notes);
            Payments[payment.Id] = payment;
            return Task.FromResult(PurchasingResult<Guid>.Success(payment.Id));
        }

        public Task<PurchasingResult> VoidSupplierPaymentAsync(
            VoidSupplierPaymentInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            if (!Payments.TryGetValue(input.PaymentId, out var p))
            {
                return Task.FromResult(PurchasingResult.NotFound("PaymentNotFound"));
            }

            p.Void(input.Reason, timestampUtc, performedByUserId);
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(PurchaseReturnSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Success(new PagedResult<PurchaseReturnSummaryResult>([], criteria.PageNumber, criteria.PageSize, 0)));

        public Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(Guid returnId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<PurchaseReturnDetailResult>.NotFound("ReturnNotFound"));

        public Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(Guid invoiceId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Success([]));

        public Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(
            CreatePurchaseReturnInput input,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastCreateReturnInput = input;
            if (!Invoices.TryGetValue(input.PurchaseInvoiceId, out var inv))
            {
                return Task.FromResult(PurchasingResult<Guid>.NotFound("InvoiceNotFound"));
            }

            if (inv.Status != PurchaseInvoiceStatus.Approved)
            {
                return Task.FromResult(PurchasingResult<Guid>.Validation(new PurchasingError("InvoiceNotApproved")));
            }

            var returnId = Guid.NewGuid();
            var lines = new List<PurchaseReturnLine>();
            foreach (var l in input.Lines)
            {
                var orig = inv.Lines.Single(ol => ol.Id == l.PurchaseInvoiceLineId);
                lines.Add(PurchaseReturnLine.Create(
                    returnId, orig.Id, orig.ProductId, orig.ProductVariantId, orig.SkuSnapshot,
                    l.ReturnQuantity, orig.UnitPurchasePrice, l.Notes));
            }

            var pr = PurchaseReturn.CreateDraft(
                returnId, PurchaseReturn.GenerateReturnNumber(returnId, timestampUtc),
                inv.Id, inv.SupplierId, input.ReturnDate, input.Reason, timestampUtc, performedByUserId, lines, input.Notes);
            Returns[pr.Id] = pr;
            return Task.FromResult(PurchasingResult<Guid>.Success(pr.Id));
        }

        public Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(UpdatePurchaseReturnInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            LastUpdateReturnInput = input;
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult> ApprovePurchaseReturnAsync(Guid returnId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            if (!Returns.TryGetValue(returnId, out var pr))
            {
                return Task.FromResult(PurchasingResult.NotFound("ReturnNotFound"));
            }

            var inv = Invoices[pr.PurchaseInvoiceId];
            foreach (var line in pr.Lines)
            {
                var orig = inv.Lines.Single(ol => ol.Id == line.PurchaseInvoiceLineId);
                var alreadyReturned = Returns.Values
                    .Where(r => r.PurchaseInvoiceId == inv.Id && r.Status == PurchaseReturnStatus.Approved)
                    .SelectMany(r => r.Lines)
                    .Where(rl => rl.PurchaseInvoiceLineId == orig.Id)
                    .Sum(rl => rl.ReturnQuantity);

                if (line.ReturnQuantity > orig.AcceptedQuantity - alreadyReturned)
                {
                    return Task.FromResult(PurchasingResult.Validation(new PurchasingError("ReturnExceedsReturnableQuantity")));
                }

                var available = StockByVariant.GetValueOrDefault(line.ProductVariantId);
                if (line.ReturnQuantity > available)
                {
                    return Task.FromResult(PurchasingResult.InsufficientStock(line.SkuSnapshot, line.ReturnQuantity, available));
                }
            }

            foreach (var line in pr.Lines)
            {
                StockByVariant[line.ProductVariantId] -= line.ReturnQuantity;
            }

            pr.Approve(timestampUtc, performedByUserId);
            return Task.FromResult(PurchasingResult.Success());
        }

        public ImmediateSupplierRefundInput? LastImmediateRefundInput { get; private set; }

        public Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(
            CreatePurchaseReturnInput input,
            ImmediateSupplierRefundInput? immediateRefund,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastCreateReturnInput = input;
            LastImmediateRefundInput = immediateRefund;
            return Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(
            UpdatePurchaseReturnInput input,
            ImmediateSupplierRefundInput? immediateRefund,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastUpdateReturnInput = input;
            LastImmediateRefundInput = immediateRefund;
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(
            Guid returnId,
            ImmediateSupplierRefundInput? immediateRefund,
            DateTimeOffset timestampUtc,
            string performedByUserId,
            CancellationToken cancellationToken)
        {
            LastImmediateRefundInput = immediateRefund;
            return ApprovePurchaseReturnAsync(returnId, timestampUtc, performedByUserId, cancellationToken);
        }

        public Task<PurchasingResult> CancelPurchaseReturnAsync(Guid returnId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult.Success());

        public Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(Guid supplierId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<decimal>.Success(0m));

        public Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(Guid supplierId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.Success([]));

        public Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(SupplierCreditEntrySearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Success(new PagedResult<SupplierCreditEntryResult>([], criteria.PageNumber, criteria.PageSize, 0)));

        public Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(SettleSupplierCreditInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));

        public Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(RecordSupplierRefundInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));

        public VoidSupplierRefundInput? LastVoidRefundInput { get; private set; }

        public Task<PurchasingResult> VoidSupplierRefundAsync(VoidSupplierRefundInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            if (ThrowCanceled) throw new OperationCanceledException();
            LastTimestamp = timestampUtc;
            LastVoidRefundInput = input;
            return Task.FromResult(PurchasingResult.Success());
        }

        public Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(SupplierRefundSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(PurchasingResult<PagedResult<SupplierRefundResult>>.Success(new PagedResult<SupplierRefundResult>([], 1, 25, 0)));
    }

    private static (PurchasingUseCases UseCases, FakePurchasingStore Store) CreateSut()
    {
        var store = new FakePurchasingStore();
        var useCases = new PurchasingUseCases(store, new FixedTimeProvider(FixedNow));
        return (useCases, store);
    }

    [Fact]
    public async Task CreateSupplier_TrimsOuterWhitespaceAndPropagatesTimestamp()
    {
        var (sut, store) = CreateSut();

        var result = await sut.CreateSupplierAsync(new CreateSupplierInput("  Al  Nour  "), AdminUserId);

        Assert.Equal(PurchasingOutcome.Succeeded, result.Outcome);
        Assert.Equal("Al  Nour", store.LastCreateSupplierInput!.Name);
        Assert.Equal(FixedNow, store.LastTimestamp);
    }

    [Fact]
    public async Task SearchSuppliers_ReturnsCancelledWhenOperationCanceled()
    {
        var (sut, store) = CreateSut();
        store.ThrowCanceled = true;

        var result = await sut.SearchSuppliersAsync(new SupplierSearchCriteria());

        Assert.Equal(PurchasingOutcome.Cancelled, result.Outcome);
    }

    [Fact]
    public async Task CreateInvoice_RejectsFixedDiscountExceedingAcceptedOnlySubtotal()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;

        // Quantity 10, Accepted 6, Rejected 4, Price 100 => Accepted subtotal = 600 (NOT 1000!)
        var result = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 10m, 6m, 4m, 100m, "Damaged")],
                DiscountType: DiscountType.FixedAmount,
                DiscountValue: 700m),
            AdminUserId);

        Assert.Equal(PurchasingOutcome.ValidationFailed, result.Outcome);
        Assert.Contains(result.Errors!, e => e.Code == "DiscountExceedsSubtotal");
    }

    [Fact]
    public async Task CreateInvoice_OptionalSupplierInvoiceNumber_TrimmedAndUniquePerSupplier()
    {
        var (sut, _) = CreateSut();
        var supplierA = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor A"), AdminUserId)).Value;
        var supplierB = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor B"), AdminUserId)).Value;
        var line = new PurchaseInvoiceLineInput(Guid.NewGuid(), 2m, 2m, 0m, 50m);

        var first = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: "  inv-77  "),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, first.Outcome);

        // Duplicate for same supplier (case-insensitive) => Conflict
        var dupSame = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: "INV-77"),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, dupSame.Outcome);

        // Same supplier invoice number for DIFFERENT supplier => Allowed
        var otherSupplier = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierB, Today, [line], SupplierInvoiceNumber: "INV-77"),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, otherSupplier.Outcome);
    }

    [Fact]
    public async Task Payment_RejectedBeforeInvoiceApproval()
    {
        var (sut, _) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [new PurchaseInvoiceLineInput(Guid.NewGuid(), 5m, 5m, 0m, 100m)]),
            AdminUserId)).Value;

        var paymentResult = await sut.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 100m, Today, PaymentMethod.Cash),
            AdminUserId);

        Assert.Equal(PurchasingOutcome.ValidationFailed, paymentResult.Outcome);
        Assert.Contains(paymentResult.Errors!, e => e.Code == "InvoiceNotApproved");
    }

    [Fact]
    public async Task MultiplePartialPaymentsAndReturns_ProduceAccurateBalancesAndCreditDueInformational()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var variantId = Guid.NewGuid();

        // Accepted 10 * 100 = 1000
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [new PurchaseInvoiceLineInput(variantId, 10m, 10m, 0m, 100m)]),
            AdminUserId)).Value;
        await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId);

        var lineId = store.Invoices[invoiceId].Lines.Single().Id;

        // First partial payment: 400
        var p1 = await sut.RecordSupplierPaymentAsync(new RecordSupplierPaymentInput(invoiceId, 400m, Today, PaymentMethod.Cash), AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, p1.Outcome);

        // Second partial payment: 600 (now fully paid: 1000)
        var p2 = await sut.RecordSupplierPaymentAsync(new RecordSupplierPaymentInput(invoiceId, 600m, Today, PaymentMethod.BankTransfer), AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, p2.Outcome);

        // Any further payment exceeds remaining balance (0) => rejected
        var pOver = await sut.RecordSupplierPaymentAsync(new RecordSupplierPaymentInput(invoiceId, 1m, Today, PaymentMethod.VodafoneCash), AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, pOver.Outcome);
        Assert.Contains(pOver.Errors!, e => e.Code == "PaymentExceedsOutstanding");

        // Return 2 units (200) after full payment => combined TotalReturned(200) + TotalPaid(1000) > InvoiceTotal(1000)
        var r1 = await sut.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Defective", [new PurchaseReturnLineInput(lineId, 2m)]),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, r1.Outcome);
        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseReturnAsync(r1.Value, AdminUserId)).Outcome);

        var detail = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(200m, detail.TotalReturned);
        Assert.Equal(1000m, detail.TotalPaid);
        Assert.Equal(800m, detail.NetPayable);
        Assert.Equal(0m, detail.RemainingBalance);
        Assert.Equal(200m, detail.CreditDueInformational);
        Assert.Equal(8m, store.StockByVariant[variantId]);
    }

    [Fact]
    public async Task ApproveReturn_RejectsWhenExceedingAvailableStock()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var variantId = Guid.NewGuid();

        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [new PurchaseInvoiceLineInput(variantId, 10m, 10m, 0m, 100m)]),
            AdminUserId)).Value;
        await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId);

        // Simulate 7 units already sold/moved out, leaving only 3 in stock
        store.StockByVariant[variantId] = 3m;

        var lineId = store.Invoices[invoiceId].Lines.Single().Id;
        var r1 = await sut.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Damaged", [new PurchaseReturnLineInput(lineId, 5m)]),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, r1.Outcome);

        var approveResult = await sut.ApprovePurchaseReturnAsync(r1.Value, AdminUserId);
        Assert.Equal(PurchasingOutcome.InsufficientStock, approveResult.Outcome);
        Assert.Equal(3m, store.StockByVariant[variantId]);
    }

    [Fact]
    public async Task VoidPayment_RequiresReasonAndExcludesFromTotalPaid()
    {
        var (sut, _) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [new PurchaseInvoiceLineInput(Guid.NewGuid(), 10m, 10m, 0m, 100m)]),
            AdminUserId)).Value;
        await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId);

        var paymentId = (await sut.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 400m, Today, PaymentMethod.Cash),
            AdminUserId)).Value;

        var missingReason = await sut.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(paymentId, "  "), AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, missingReason.Outcome);

        var voided = await sut.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(paymentId, "Duplicate entry"), AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, voided.Outcome);

        var detail = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(0m, detail.TotalPaid);
        Assert.Equal(1000m, detail.RemainingBalance);
    }

    [Fact]
    public async Task InitialPayment_ZeroCreatesNoPaymentAndLeavesInvoiceUnpaid()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 0m,
                InitialPaymentMethod: null),
            AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId)).Outcome);
        Assert.Empty(store.Payments);

        var detail = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(0m, detail.TotalPaid);
        Assert.Equal(500m, detail.RemainingBalance);
        Assert.Equal(InvoicePaymentState.Unpaid, detail.PaymentState);
    }

    [Fact]
    public async Task InitialPayment_PartialAndFull_CreateRealSupplierPaymentWithInvoiceDateAndPreventDuplicates()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceDate = new DateOnly(2026, 12, 15);

        // Partial initial payment (300 of 1000)
        var partialId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 10m, 10m, 0m, 100m)],
                InitialPaidAmount: 300m,
                InitialPaymentMethod: PaymentMethod.VodafoneCash),
            AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(partialId, AdminUserId)).Outcome);
        var payment = Assert.Single(store.Payments.Values, p => p.PurchaseInvoiceId == partialId);
        Assert.Equal(300m, payment.Amount);
        Assert.Equal(PaymentMethod.VodafoneCash, payment.PaymentMethod);
        Assert.Equal(invoiceDate, payment.PaymentDate);
        Assert.StartsWith("PAY-", payment.PaymentNumber);

        var partialDetail = (await sut.GetInvoiceAsync(partialId)).Value!;
        Assert.Equal(300m, partialDetail.TotalPaid);
        Assert.Equal(700m, partialDetail.RemainingBalance);
        Assert.Equal(InvoicePaymentState.PartiallyPaid, partialDetail.PaymentState);

        // Repeated approval does not create a duplicate payment
        var secondApprove = await sut.ApprovePurchaseInvoiceAsync(partialId, AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, secondApprove.Outcome);
        Assert.Single(store.Payments.Values, p => p.PurchaseInvoiceId == partialId);

        // Full initial payment (500 of 500)
        var fullId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 500m,
                InitialPaymentMethod: PaymentMethod.BankTransfer),
            AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(fullId, AdminUserId)).Outcome);
        var fullDetail = (await sut.GetInvoiceAsync(fullId)).Value!;
        Assert.Equal(500m, fullDetail.TotalPaid);
        Assert.Equal(0m, fullDetail.RemainingBalance);
        Assert.Equal(InvoicePaymentState.Paid, fullDetail.PaymentState);
    }

    [Fact]
    public async Task InitialPayment_RejectsNegativeExceedingTotalOrMissingMethod()
    {
        var (sut, _) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var line = new PurchaseInvoiceLineInput(Guid.NewGuid(), 5m, 5m, 0m, 100m); // total 500

        var negative = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [line], InitialPaidAmount: -10m, InitialPaymentMethod: PaymentMethod.Cash),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, negative.Outcome);
        Assert.Contains(negative.Errors!, e => e.Code == "InitialPaidAmountNegative");

        var exceeds = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [line], InitialPaidAmount: 500.01m, InitialPaymentMethod: PaymentMethod.Cash),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, exceeds.Outcome);
        Assert.Contains(exceeds.Errors!, e => e.Code == "InitialPaidAmountExceedsTotal");

        var missingMethod = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierId, Today, [line], InitialPaidAmount: 100m, InitialPaymentMethod: null),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, missingMethod.Outcome);
        Assert.Contains(missingMethod.Errors!, e => e.Code == "PaymentMethodRequired");
    }

    [Fact]
    public async Task InitialPayment_VoidRecalculatesBalanceAndAllowsRepayment()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 10m, 10m, 0m, 100m)],
                InitialPaidAmount: 400m,
                InitialPaymentMethod: PaymentMethod.Cash),
            AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId)).Outcome);
        var initialPayment = Assert.Single(store.Payments.Values, p => p.PurchaseInvoiceId == invoiceId);

        // Void the initial payment
        Assert.Equal(PurchasingOutcome.Succeeded,
            (await sut.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(initialPayment.Id, "Wrong method"), AdminUserId)).Outcome);

        var afterVoid = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(0m, afterVoid.TotalPaid);
        Assert.Equal(1000m, afterVoid.RemainingBalance);
        Assert.Equal(InvoicePaymentState.Unpaid, afterVoid.PaymentState);

        // Re-pay via independent RecordSupplierPaymentAsync workflow
        var repay = await sut.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 1000m, Today, PaymentMethod.BankTransfer, ReferenceNumber: "BT-999"),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, repay.Outcome);

        var afterRepay = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(1000m, afterRepay.TotalPaid);
        Assert.Equal(0m, afterRepay.RemainingBalance);
        Assert.Equal(InvoicePaymentState.Paid, afterRepay.PaymentState);
    }

    [Fact]
    public async Task InitialPaymentReferenceNumber_PersistsOnDraftAndCopiesToSupplierPaymentOnApproval()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var invoiceId = (await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(Guid.NewGuid(), 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 250m,
                InitialPaymentMethod: PaymentMethod.VodafoneCash,
                InitialPaymentReferenceNumber: "  VF  9988  "),
            AdminUserId)).Value;

        var draft = (await sut.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal("VF  9988", draft.InitialPaymentReferenceNumber);

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(invoiceId, AdminUserId)).Outcome);
        var payment = Assert.Single(store.Payments.Values, p => p.PurchaseInvoiceId == invoiceId);
        Assert.Equal("VF  9988", payment.ReferenceNumber);
    }

    [Fact]
    public async Task WarehouseId_IsForwardedForInvoiceAndReturnCreateAndUpdate()
    {
        var (sut, store) = CreateSut();
        var supplierId = (await sut.CreateSupplierAsync(new CreateSupplierInput("Vendor"), AdminUserId)).Value;
        var warehouseA = Guid.NewGuid();
        var warehouseB = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        var invoiceResult = await sut.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(variantId, 5m, 5m, 0m, 100m)],
                WarehouseId: warehouseA),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, invoiceResult.Outcome);
        Assert.Equal(warehouseA, store.LastCreateInvoiceInput?.WarehouseId);

        var updateInvoiceResult = await sut.UpdatePurchaseInvoiceDraftAsync(
            new UpdatePurchaseInvoiceInput(
                invoiceResult.Value,
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(variantId, 5m, 5m, 0m, 100m)],
                WarehouseId: warehouseB),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, updateInvoiceResult.Outcome);
        Assert.Equal(warehouseB, store.LastUpdateInvoiceInput?.WarehouseId);

        Assert.Equal(PurchasingOutcome.Succeeded, (await sut.ApprovePurchaseInvoiceAsync(invoiceResult.Value, AdminUserId)).Outcome);
        var lineId = store.Invoices[invoiceResult.Value].Lines.Single().Id;

        var returnResult = await sut.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(
                invoiceResult.Value,
                Today,
                "Damaged",
                [new PurchaseReturnLineInput(lineId, 1m)],
                WarehouseId: warehouseA),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, returnResult.Outcome);
        Assert.Equal(warehouseA, store.LastCreateReturnInput?.WarehouseId);

        var updateReturnResult = await sut.UpdatePurchaseReturnDraftAsync(
            new UpdatePurchaseReturnInput(
                returnResult.Value,
                Today,
                "Damaged",
                [new PurchaseReturnLineInput(lineId, 1m)],
                WarehouseId: warehouseB),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, updateReturnResult.Outcome);
        Assert.Equal(warehouseB, store.LastUpdateReturnInput?.WarehouseId);
    }

    [Fact]
    public async Task CreateAndApprovePurchaseReturn_ValidatesImmediateRefundAndNormalizesCashReference()
    {
        var (sut, store) = CreateSut();
        var invoiceId = Guid.NewGuid();
        var lineId = Guid.NewGuid();

        var negativeRefund = await sut.CreateAndApprovePurchaseReturnAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Damaged", [new PurchaseReturnLineInput(lineId, 1m)]),
            new ImmediateSupplierRefundInput(-5m, PaymentMethod.Cash),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, negativeRefund.Outcome);
        Assert.Contains(negativeRefund.Errors!, e => e.Code == "InvalidRefundAmount");

        var cashRefund = await sut.CreateAndApprovePurchaseReturnAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Damaged", [new PurchaseReturnLineInput(lineId, 1m)]),
            new ImmediateSupplierRefundInput(120.50m, PaymentMethod.Cash, ReferenceNumber: "SHOULD-CLEAR"),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, cashRefund.Outcome);
        Assert.NotNull(store.LastImmediateRefundInput);
        Assert.Equal(120.50m, store.LastImmediateRefundInput!.Amount);
        Assert.Null(store.LastImmediateRefundInput.ReferenceNumber);

        var bankRefund = await sut.ApprovePurchaseReturnWithRefundAsync(
            Guid.NewGuid(),
            new ImmediateSupplierRefundInput(50m, PaymentMethod.BankTransfer, ReferenceNumber: " TRX-99 "),
            AdminUserId);
        Assert.Equal(PurchasingOutcome.NotFound, bankRefund.Outcome);
        Assert.Equal("TRX-99", store.LastImmediateRefundInput!.ReferenceNumber);
    }

    [Fact]
    public void SupplierRefund_Void_TransitionsToVoided_AndRejectsDoubleVoid()
    {
        var id = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var createdAt = FixedNow;
        var refund = SupplierRefund.Create(
            id,
            SupplierRefund.GenerateRefundNumber(id, createdAt),
            supplierId,
            250m,
            Today,
            PaymentMethod.BankTransfer,
            createdAt,
            AdminUserId,
            referenceNumber: "REF-100");

        Assert.Equal(SupplierRefundStatus.Active, refund.Status);
        refund.Void("  Recorded twice  ", createdAt.AddHours(1), AdminUserId);
        Assert.Equal(SupplierRefundStatus.Voided, refund.Status);
        Assert.Equal("Recorded twice", refund.VoidReason);
        Assert.Equal(AdminUserId, refund.VoidedByUserId);
        Assert.Equal(createdAt.AddHours(1), refund.VoidedAtUtc);

        Assert.Throws<InvalidOperationException>(() =>
            refund.Void("Again", createdAt.AddHours(2), AdminUserId));
    }

    [Fact]
    public void SupplierCreditEntry_CreateRefundVoidReversal_IsCreditWithPositiveSignedAmount()
    {
        var refundId = Guid.NewGuid();
        var entry = SupplierCreditEntry.CreateRefundVoidReversal(
            Guid.NewGuid(),
            175.50m,
            refundId,
            FixedNow,
            AdminUserId,
            "Refund void reversal SREF-1");

        Assert.Equal(SupplierCreditEntryType.RefundVoidReversal, entry.EntryType);
        Assert.Equal(SupplierCreditDirection.Credit, entry.Direction);
        Assert.Equal(175.50m, entry.SignedAmount);
        Assert.Equal(refundId, entry.SupplierRefundId);
    }

    [Fact]
    public void DashboardCalculations_SummarizeSupplierCreditMovements_SubtractsRefundVoidReversal()
    {
        var (settlements, refunds) = ClothingStoreERP.Application.Dashboard.DashboardCalculations.SummarizeSupplierCreditMovements(
        [
            (SupplierCreditEntryType.InvoiceSettlement, 100m),
            (SupplierCreditEntryType.RefundPayout, 300m),
            (SupplierCreditEntryType.RefundVoidReversal, 120m)
        ]);

        Assert.Equal(100m, settlements);
        Assert.Equal(180m, refunds);
    }

    [Fact]
    public async Task VoidSupplierRefundAsync_ValidatesRefundIdAndReason()
    {
        var (sut, _) = CreateSut();

        var invalid = await sut.VoidSupplierRefundAsync(new VoidSupplierRefundInput(Guid.Empty, "   "), AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, invalid.Outcome);
        Assert.Contains(invalid.Errors!, e => e.Code == "RefundNotFound");
        Assert.Contains(invalid.Errors!, e => e.Code == "VoidReasonRequired");

        var valid = await sut.VoidSupplierRefundAsync(new VoidSupplierRefundInput(Guid.NewGuid(), "Wrong amount"), AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, valid.Outcome);
    }

    [Fact]
    public async Task GetSupplierStatementAsync_ValidatesSupplierIdAndDateRange()
    {
        var (sut, _) = CreateSut();

        var emptySupplier = await sut.GetSupplierStatementAsync(new SupplierStatementCriteria(Guid.Empty));
        Assert.Equal(PurchasingOutcome.NotFound, emptySupplier.Outcome);
        Assert.Contains(emptySupplier.Errors!, e => e.Code == "SupplierNotFound");

        var invertedDates = await sut.GetSupplierStatementAsync(
            new SupplierStatementCriteria(Guid.NewGuid(), Today, Today.AddDays(-1)));
        Assert.Equal(PurchasingOutcome.ValidationFailed, invertedDates.Outcome);
        Assert.Contains(invertedDates.Errors!, e => e.Code == "InvalidDateRange");
    }

    [Fact]
    public async Task RecordSupplierPaymentAsync_ClearsReferenceNumberForCash()
    {
        var (sut, store) = CreateSut();
        var supplierId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-CASH-REF",
            quantity: 1m,
            acceptedQuantity: 1m,
            rejectedQuantity: 0m,
            unitPurchasePrice: 100m);
        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(invoiceId, FixedNow),
            supplierId,
            Today,
            DiscountType.None,
            0m,
            FixedNow,
            AdminUserId,
            [line]);
        invoice.Approve(FixedNow, AdminUserId);
        store.Invoices[invoiceId] = invoice;

        var result = await sut.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(
                invoiceId,
                50m,
                Today,
                PaymentMethod.Cash,
                ReferenceNumber: "STALE-REF-99"),
            AdminUserId);

        Assert.Equal(PurchasingOutcome.Succeeded, result.Outcome);
        Assert.NotNull(store.LastPaymentInput);
        Assert.Null(store.LastPaymentInput!.ReferenceNumber);
    }

    [Fact]
    public async Task VoidSupplierRefundAsync_TrimsReason_PassesTimestamp_AndMapsCancellation()
    {
        var (sut, store) = CreateSut();
        var refundId = Guid.NewGuid();

        var ok = await sut.VoidSupplierRefundAsync(new VoidSupplierRefundInput(refundId, "  Duplicate payout  "), AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, ok.Outcome);
        Assert.Equal(FixedNow, store.LastTimestamp);
        Assert.Equal("Duplicate payout", store.LastVoidRefundInput!.Reason);
        Assert.Equal(refundId, store.LastVoidRefundInput.RefundId);

        store.ThrowCanceled = true;
        var cancelled = await sut.VoidSupplierRefundAsync(new VoidSupplierRefundInput(refundId, "Cancel me"), AdminUserId);
        Assert.Equal(PurchasingOutcome.Cancelled, cancelled.Outcome);
    }
}
