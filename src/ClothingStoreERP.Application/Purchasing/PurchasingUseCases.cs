using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Purchasing;

public sealed class PurchasingUseCases : IPurchasingUseCases
{
    private readonly IPurchasingStore _store;
    private readonly TimeProvider _timeProvider;

    public PurchasingUseCases(IPurchasingStore store, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _store = store;
        _timeProvider = timeProvider;
    }

    // --- Suppliers ---

    public async Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(
        SupplierSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<SupplierResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria.Name is null
                ? criteria
                : criteria with { Name = criteria.Name.Trim() };

            var result = await _store.SearchSuppliersAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<SupplierResult>> GetSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (supplierId == Guid.Empty)
            {
                return PurchasingResult<SupplierResult>.NotFound("SupplierNotFound", nameof(supplierId));
            }

            var result = await _store.GetSupplierAsync(supplierId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierResult>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> CreateSupplierAsync(
        CreateSupplierInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);
            var normalizedName = ValidateRequiredText(
                input.Name,
                Supplier.NameMaxLength,
                nameof(input.Name),
                "SupplierNameRequired",
                "SupplierNameMaxLength",
                errors);
            var phone = ValidateOptionalText(input.Phone, Supplier.PhoneMaxLength, nameof(input.Phone), "PhoneMaxLength", errors);
            var email = ValidateOptionalText(input.Email, Supplier.EmailMaxLength, nameof(input.Email), "EmailMaxLength", errors);
            var address = ValidateOptionalText(input.Address, Supplier.AddressMaxLength, nameof(input.Address), "AddressMaxLength", errors);
            var notes = ValidateOptionalText(input.Notes, Supplier.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalizedInput = new CreateSupplierInput(normalizedName!, phone, email, address, notes);
            var result = await _store.CreateSupplierAsync(normalizedInput, _timeProvider.GetUtcNow(), userId!, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> UpdateSupplierAsync(
        UpdateSupplierInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.SupplierId == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierNotFound", nameof(input.SupplierId), "Supplier ID is required."));
            }

            var normalizedName = ValidateRequiredText(
                input.Name,
                Supplier.NameMaxLength,
                nameof(input.Name),
                "SupplierNameRequired",
                "SupplierNameMaxLength",
                errors);
            var phone = ValidateOptionalText(input.Phone, Supplier.PhoneMaxLength, nameof(input.Phone), "PhoneMaxLength", errors);
            var email = ValidateOptionalText(input.Email, Supplier.EmailMaxLength, nameof(input.Email), "EmailMaxLength", errors);
            var address = ValidateOptionalText(input.Address, Supplier.AddressMaxLength, nameof(input.Address), "AddressMaxLength", errors);
            var notes = ValidateOptionalText(input.Notes, Supplier.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new UpdateSupplierInput(input.SupplierId, normalizedName!, phone, email, address, notes);
            return await _store.UpdateSupplierAsync(normalizedInput, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public Task<PurchasingResult> ActivateSupplierAsync(
        Guid supplierId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        return SetSupplierActiveStateInternalAsync(supplierId, isActive: true, performedByUserId, cancellationToken);
    }

    public Task<PurchasingResult> DeactivateSupplierAsync(
        Guid supplierId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        return SetSupplierActiveStateInternalAsync(supplierId, isActive: false, performedByUserId, cancellationToken);
    }

    private async Task<PurchasingResult> SetSupplierActiveStateInternalAsync(
        Guid supplierId,
        bool isActive,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (supplierId == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierNotFound", nameof(supplierId), "Supplier ID is required."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.SetSupplierActiveStateAsync(supplierId, isActive, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    // --- Purchase Invoices ---

    public async Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(
        PurchaseInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.Status.HasValue && !Enum.IsDefined(criteria.Status.Value))
            {
                errors.Add(new PurchasingError("InvalidInvoiceStatus", nameof(criteria.Status), "Invalid purchase invoice status."));
            }

            if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
            {
                errors.Add(new PurchasingError("InvalidDateRange", nameof(criteria.FromDate), "Start date cannot be later than end date."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria with
            {
                InvoiceNumber = NormalizeFilter(criteria.InvoiceNumber),
                SupplierInvoiceNumber = NormalizeFilter(criteria.SupplierInvoiceNumber)
            };

            var result = await _store.SearchInvoicesAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (invoiceId == Guid.Empty)
            {
                return PurchasingResult<PurchaseInvoiceDetailResult>.NotFound("InvoiceNotFound", nameof(invoiceId));
            }

            var result = await _store.GetInvoiceAsync(invoiceId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PurchaseInvoiceDetailResult>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(
        CreatePurchaseInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.SupplierId == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierRequired", nameof(input.SupplierId), "Supplier is required."));
            }

            var supplierInvoiceNumber = ValidateOptionalText(
                input.SupplierInvoiceNumber,
                PurchaseInvoice.SupplierInvoiceNumberMaxLength,
                nameof(input.SupplierInvoiceNumber),
                "SupplierInvoiceNumberMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseInvoice.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateInvoiceLinesAndDiscount(
                input.Lines,
                input.DiscountType,
                input.DiscountValue,
                input.InitialPaidAmount,
                input.InitialPaymentMethod,
                errors);

            var initialPaymentRef = NormalizeInitialPaymentReferenceNumber(
                input.InitialPaidAmount,
                input.InitialPaymentMethod,
                input.InitialPaymentReferenceNumber,
                errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalizedInput = new CreatePurchaseInvoiceInput(
                input.SupplierId,
                input.InvoiceDate,
                normalizedLines,
                supplierInvoiceNumber,
                input.DiscountType,
                input.DiscountType == DiscountType.None ? 0m : input.DiscountValue,
                notes,
                input.InitialPaidAmount,
                input.InitialPaidAmount > 0m ? input.InitialPaymentMethod : null,
                initialPaymentRef,
                input.WarehouseId);

            var result = await _store.CreatePurchaseInvoiceDraftAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(
        UpdatePurchaseInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.InvoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceNotFound", nameof(input.InvoiceId), "Purchase Invoice ID is required."));
            }

            if (input.SupplierId == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierRequired", nameof(input.SupplierId), "Supplier is required."));
            }

            var supplierInvoiceNumber = ValidateOptionalText(
                input.SupplierInvoiceNumber,
                PurchaseInvoice.SupplierInvoiceNumberMaxLength,
                nameof(input.SupplierInvoiceNumber),
                "SupplierInvoiceNumberMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseInvoice.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateInvoiceLinesAndDiscount(
                input.Lines,
                input.DiscountType,
                input.DiscountValue,
                input.InitialPaidAmount,
                input.InitialPaymentMethod,
                errors);

            var initialPaymentRef = NormalizeInitialPaymentReferenceNumber(
                input.InitialPaidAmount,
                input.InitialPaymentMethod,
                input.InitialPaymentReferenceNumber,
                errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new UpdatePurchaseInvoiceInput(
                input.InvoiceId,
                input.SupplierId,
                input.InvoiceDate,
                normalizedLines,
                supplierInvoiceNumber,
                input.DiscountType,
                input.DiscountType == DiscountType.None ? 0m : input.DiscountValue,
                notes,
                input.InitialPaidAmount,
                input.InitialPaidAmount > 0m ? input.InitialPaymentMethod : null,
                initialPaymentRef,
                input.WarehouseId);

            return await _store.UpdatePurchaseInvoiceDraftAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult> ApprovePurchaseInvoiceAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (invoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceNotFound", nameof(invoiceId), "Purchase Invoice ID is required."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.ApprovePurchaseInvoiceAsync(invoiceId, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult> CancelPurchaseInvoiceAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (invoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceNotFound", nameof(invoiceId), "Purchase Invoice ID is required."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.CancelPurchaseInvoiceAsync(invoiceId, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    // --- Supplier Payments ---

    public async Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.PaymentMethod.HasValue && !Enum.IsDefined(criteria.PaymentMethod.Value))
            {
                errors.Add(new PurchasingError("InvalidPaymentMethod", nameof(criteria.PaymentMethod), "Invalid payment method."));
            }

            if (criteria.Status.HasValue && !Enum.IsDefined(criteria.Status.Value))
            {
                errors.Add(new PurchasingError("InvalidPaymentStatus", nameof(criteria.Status), "Invalid payment status."));
            }

            if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
            {
                errors.Add(new PurchasingError("InvalidDateRange", nameof(criteria.FromDate), "Start date cannot be later than end date."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<SupplierPaymentResult>>.Validation(errors.ToArray());
            }

            var result = await _store.SearchPaymentsAsync(criteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierPaymentResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(
        Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (paymentId == Guid.Empty)
            {
                return PurchasingResult<SupplierPaymentResult>.NotFound("PaymentNotFound", nameof(paymentId));
            }

            var result = await _store.GetPaymentAsync(paymentId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierPaymentResult>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(
        RecordSupplierPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.PurchaseInvoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceRequired", nameof(input.PurchaseInvoiceId), "Purchase Invoice is required."));
            }

            if (input.Amount <= 0m)
            {
                errors.Add(new PurchasingError("InvalidPaymentAmount", nameof(input.Amount), "Payment amount must be greater than zero."));
            }
            else if (!MoneyValidation.HasValidScale(input.Amount))
            {
                errors.Add(new PurchasingError("InvalidMoneyScale", nameof(input.Amount), "Monetary values support at most two decimal places."));
            }
            else if (input.Amount > MoneyValidation.MaxValue)
            {
                errors.Add(new PurchasingError("AmountOutOfRange", nameof(input.Amount), "Payment amount exceeds the maximum supported value."));
            }

            if (!Enum.IsDefined(input.PaymentMethod))
            {
                errors.Add(new PurchasingError("InvalidPaymentMethod", nameof(input.PaymentMethod), "Invalid payment method."));
            }

            var referenceNumber = input.PaymentMethod == PaymentMethod.Cash
                ? null
                : ValidateOptionalText(
                    input.ReferenceNumber,
                    SupplierPayment.ReferenceNumberMaxLength,
                    nameof(input.ReferenceNumber),
                    "ReferenceNumberMaxLength",
                    errors);

            var notes = ValidateOptionalText(
                input.Notes,
                SupplierPayment.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalizedInput = new RecordSupplierPaymentInput(
                input.PurchaseInvoiceId,
                input.Amount,
                input.PaymentDate,
                input.PaymentMethod,
                referenceNumber,
                notes);

            var result = await _store.RecordSupplierPaymentAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> VoidSupplierPaymentAsync(
        VoidSupplierPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.PaymentId == Guid.Empty)
            {
                errors.Add(new PurchasingError("PaymentNotFound", nameof(input.PaymentId), "Payment ID is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                SupplierPayment.VoidReasonMaxLength,
                nameof(input.Reason),
                "VoidReasonRequired",
                "VoidReasonMaxLength",
                errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new VoidSupplierPaymentInput(input.PaymentId, reason!);
            return await _store.VoidSupplierPaymentAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    // --- Purchase Returns ---

    public async Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(
        PurchaseReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.Status.HasValue && !Enum.IsDefined(criteria.Status.Value))
            {
                errors.Add(new PurchasingError("InvalidReturnStatus", nameof(criteria.Status), "Invalid purchase return status."));
            }

            if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
            {
                errors.Add(new PurchasingError("InvalidDateRange", nameof(criteria.FromDate), "Start date cannot be later than end date."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria with { ReturnNumber = NormalizeFilter(criteria.ReturnNumber) };
            var result = await _store.SearchReturnsAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (returnId == Guid.Empty)
            {
                return PurchasingResult<PurchaseReturnDetailResult>.NotFound("ReturnNotFound", nameof(returnId));
            }

            var result = await _store.GetReturnAsync(returnId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PurchaseReturnDetailResult>.Cancelled();
        }
    }

    public async Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        return await GetReturnableInvoiceLinesAsync(invoiceId, warehouseId: null, cancellationToken);
    }

    public async Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        Guid? warehouseId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (invoiceId == Guid.Empty)
            {
                return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.NotFound("InvoiceNotFound", nameof(invoiceId));
            }

            var result = await _store.GetReturnableInvoiceLinesAsync(invoiceId, warehouseId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(
        CreatePurchaseReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.PurchaseInvoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceRequired", nameof(input.PurchaseInvoiceId), "Purchase Invoice is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                PurchaseReturn.ReasonMaxLength,
                nameof(input.Reason),
                "ReturnReasonRequired",
                "ReturnReasonMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseReturn.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateReturnLines(input.Lines, errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalizedInput = new CreatePurchaseReturnInput(
                input.PurchaseInvoiceId,
                input.ReturnDate,
                reason!,
                normalizedLines,
                notes,
                input.WarehouseId);

            var result = await _store.CreatePurchaseReturnDraftAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(
        UpdatePurchaseReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.ReturnId == Guid.Empty)
            {
                errors.Add(new PurchasingError("ReturnNotFound", nameof(input.ReturnId), "Purchase Return ID is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                PurchaseReturn.ReasonMaxLength,
                nameof(input.Reason),
                "ReturnReasonRequired",
                "ReturnReasonMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseReturn.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateReturnLines(input.Lines, errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new UpdatePurchaseReturnInput(
                input.ReturnId,
                input.ReturnDate,
                reason!,
                normalizedLines,
                notes,
                input.WarehouseId);

            return await _store.UpdatePurchaseReturnDraftAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult> ApprovePurchaseReturnAsync(
        Guid returnId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (returnId == Guid.Empty)
            {
                errors.Add(new PurchasingError("ReturnNotFound", nameof(returnId), "Purchase Return ID is required."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.ApprovePurchaseReturnAsync(returnId, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(
        CreatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.PurchaseInvoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceRequired", nameof(input.PurchaseInvoiceId), "Purchase Invoice is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                PurchaseReturn.ReasonMaxLength,
                nameof(input.Reason),
                "ReturnReasonRequired",
                "ReturnReasonMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseReturn.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateReturnLines(input.Lines, errors);
            var normalizedRefund = NormalizeAndValidateImmediateRefund(immediateRefund, errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalizedInput = new CreatePurchaseReturnInput(
                input.PurchaseInvoiceId,
                input.ReturnDate,
                reason!,
                normalizedLines,
                notes,
                input.WarehouseId);

            var result = await _store.CreateAndApprovePurchaseReturnAsync(
                normalizedInput,
                normalizedRefund,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(
        UpdatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.ReturnId == Guid.Empty)
            {
                errors.Add(new PurchasingError("ReturnNotFound", nameof(input.ReturnId), "Purchase Return ID is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                PurchaseReturn.ReasonMaxLength,
                nameof(input.Reason),
                "ReturnReasonRequired",
                "ReturnReasonMaxLength",
                errors);

            var notes = ValidateOptionalText(
                input.Notes,
                PurchaseReturn.NotesMaxLength,
                nameof(input.Notes),
                "NotesMaxLength",
                errors);

            var normalizedLines = ValidateReturnLines(input.Lines, errors);
            var normalizedRefund = NormalizeAndValidateImmediateRefund(immediateRefund, errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new UpdatePurchaseReturnInput(
                input.ReturnId,
                input.ReturnDate,
                reason!,
                normalizedLines,
                notes,
                input.WarehouseId);

            return await _store.UpdateAndApprovePurchaseReturnAsync(
                normalizedInput,
                normalizedRefund,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(
        Guid returnId,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (returnId == Guid.Empty)
            {
                errors.Add(new PurchasingError("ReturnNotFound", nameof(returnId), "Purchase Return ID is required."));
            }

            var normalizedRefund = NormalizeAndValidateImmediateRefund(immediateRefund, errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.ApprovePurchaseReturnWithRefundAsync(
                returnId,
                normalizedRefund,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    private static ImmediateSupplierRefundInput? NormalizeAndValidateImmediateRefund(
        ImmediateSupplierRefundInput? immediateRefund,
        List<PurchasingError> errors)
    {
        if (immediateRefund is null || immediateRefund.Amount == 0m)
        {
            return null;
        }

        if (immediateRefund.Amount < 0m || immediateRefund.Amount > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(immediateRefund.Amount))
        {
            errors.Add(new PurchasingError("InvalidRefundAmount", "RefundAmount", "Refund amount must be a positive decimal(18,2) value."));
        }

        if (!Enum.IsDefined(immediateRefund.PaymentMethod))
        {
            errors.Add(new PurchasingError("InvalidPaymentMethod", "RefundPaymentMethod", "Invalid payment method."));
        }

        var refNum = immediateRefund.PaymentMethod == PaymentMethod.Cash
            ? null
            : ValidateOptionalText(
                immediateRefund.ReferenceNumber,
                SupplierRefund.ReferenceNumberMaxLength,
                "RefundReferenceNumber",
                "ReferenceNumberMaxLength",
                errors);
        var notes = ValidateOptionalText(
            immediateRefund.Notes,
            SupplierRefund.NotesMaxLength,
            "RefundNotes",
            "NotesMaxLength",
            errors);

        return immediateRefund with { ReferenceNumber = refNum, Notes = notes };
    }

    public async Task<PurchasingResult> CancelPurchaseReturnAsync(
        Guid returnId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (returnId == Guid.Empty)
            {
                errors.Add(new PurchasingError("ReturnNotFound", nameof(returnId), "Purchase Return ID is required."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            return await _store.CancelPurchaseReturnAsync(returnId, _timeProvider.GetUtcNow(), userId!, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    // --- Helpers ---

    private static List<PurchaseInvoiceLineInput> ValidateInvoiceLinesAndDiscount(
        IReadOnlyList<PurchaseInvoiceLineInput>? lines,
        DiscountType discountType,
        decimal discountValue,
        decimal initialPaidAmount,
        PaymentMethod? initialPaymentMethod,
        List<PurchasingError> errors)
    {
        var normalizedLines = new List<PurchaseInvoiceLineInput>();
        var previewSubtotal = 0m;

        if (lines is null || lines.Count == 0)
        {
            errors.Add(new PurchasingError("AtLeastOneLine", nameof(lines), "At least one invoice line is required."));
        }
        else
        {
            var seenVariants = new HashSet<Guid>();
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var prefix = $"Lines[{i}]";
                if (line is null)
                {
                    errors.Add(new PurchasingError("InvalidLine", prefix, "Invoice line cannot be null."));
                    continue;
                }

                if (line.ProductVariantId == Guid.Empty)
                {
                    errors.Add(new PurchasingError("VariantRequired", $"{prefix}.ProductVariantId", "Product Variant is required."));
                }
                else if (!seenVariants.Add(line.ProductVariantId))
                {
                    errors.Add(new PurchasingError("DuplicateVariantLine", $"{prefix}.ProductVariantId", "Duplicate Product Variant in invoice."));
                }

                var qtyValid = true;
                if (line.Quantity <= 0m)
                {
                    errors.Add(new PurchasingError("QuantityPositive", $"{prefix}.Quantity", "Quantity must be greater than zero."));
                    qtyValid = false;
                }
                else if (!QuantityValidation.HasValidScale(line.Quantity) || line.Quantity > QuantityValidation.MaxValue)
                {
                    errors.Add(new PurchasingError("QuantityOutOfRange", $"{prefix}.Quantity", "Quantity must be a valid decimal(18,3) value."));
                    qtyValid = false;
                }

                if (line.AcceptedQuantity < 0m || !QuantityValidation.HasValidScale(line.AcceptedQuantity) || line.AcceptedQuantity > QuantityValidation.MaxValue)
                {
                    errors.Add(new PurchasingError("InvalidAcceptedQuantity", $"{prefix}.AcceptedQuantity", "Accepted quantity must be a non-negative decimal(18,3) value."));
                    qtyValid = false;
                }

                if (line.RejectedQuantity < 0m || !QuantityValidation.HasValidScale(line.RejectedQuantity) || line.RejectedQuantity > QuantityValidation.MaxValue)
                {
                    errors.Add(new PurchasingError("InvalidRejectedQuantity", $"{prefix}.RejectedQuantity", "Rejected quantity must be a non-negative decimal(18,3) value."));
                    qtyValid = false;
                }

                if (qtyValid && line.AcceptedQuantity + line.RejectedQuantity != line.Quantity)
                {
                    errors.Add(new PurchasingError("QuantityBreakdownMismatch", $"{prefix}.Quantity", "Accepted quantity plus rejected quantity must equal total quantity."));
                }

                string? rejectionReason = null;
                if (line.RejectedQuantity > 0m && string.IsNullOrWhiteSpace(line.RejectionReason))
                {
                    errors.Add(new PurchasingError("RejectionReasonRequired", $"{prefix}.RejectionReason", "Rejection reason is required when rejected quantity is greater than zero."));
                }
                else
                {
                    rejectionReason = ValidateOptionalText(
                        line.RejectionReason,
                        PurchaseInvoiceLine.RejectionReasonMaxLength,
                        $"{prefix}.RejectionReason",
                        "RejectionReasonMaxLength",
                        errors);
                }

                var priceValid = true;
                if (line.UnitPurchasePrice < 0m || !MoneyValidation.HasValidScale(line.UnitPurchasePrice) || line.UnitPurchasePrice > MoneyValidation.MaxValue)
                {
                    errors.Add(new PurchasingError("InvalidUnitPrice", $"{prefix}.UnitPurchasePrice", "Unit purchase price must be a non-negative decimal(18,2) value."));
                    priceValid = false;
                }

                if (qtyValid && priceValid)
                {
                    // Approved OQ-03: rejected quantities do not contribute to subtotal.
                    previewSubtotal += MoneyValidation.Round2(line.AcceptedQuantity * line.UnitPurchasePrice);
                }

                normalizedLines.Add(line with { RejectionReason = rejectionReason });
            }
        }

        var previewDiscount = 0m;
        if (!Enum.IsDefined(discountType))
        {
            errors.Add(new PurchasingError("InvalidDiscountType", nameof(discountType), "Invalid discount type."));
        }
        else if (discountType == DiscountType.Percentage)
        {
            if (discountValue < 0m || discountValue > 100m || !MoneyValidation.HasValidScale(discountValue))
            {
                errors.Add(new PurchasingError("InvalidDiscountPercentage", nameof(discountValue), "Percentage discount must be between 0 and 100 with at most two decimal places."));
            }
            else
            {
                previewDiscount = MoneyValidation.Round2(MoneyValidation.Round2(previewSubtotal) * discountValue / 100m);
            }
        }
        else if (discountType == DiscountType.FixedAmount)
        {
            if (discountValue < 0m || !MoneyValidation.HasValidScale(discountValue) || discountValue > MoneyValidation.MaxValue)
            {
                errors.Add(new PurchasingError("InvalidDiscountAmount", nameof(discountValue), "Fixed discount must be a non-negative decimal(18,2) value."));
            }
            else if (previewSubtotal >= 0m && discountValue > MoneyValidation.Round2(previewSubtotal))
            {
                errors.Add(new PurchasingError("DiscountExceedsSubtotal", nameof(discountValue), "Fixed discount cannot exceed invoice subtotal."));
            }
            else
            {
                previewDiscount = discountValue;
            }
        }

        var previewFinalTotal = Math.Max(0m, MoneyValidation.Round2(previewSubtotal) - previewDiscount);

        if (initialPaidAmount < 0m)
        {
            errors.Add(new PurchasingError("InitialPaidAmountNegative", "InitialPaidAmount", "Paid amount cannot be negative."));
        }
        else if (!MoneyValidation.HasValidScale(initialPaidAmount))
        {
            errors.Add(new PurchasingError("InvalidMoneyScale", "InitialPaidAmount", "Monetary values support at most two decimal places."));
        }
        else if (initialPaidAmount > MoneyValidation.MaxValue)
        {
            errors.Add(new PurchasingError("AmountOutOfRange", "InitialPaidAmount", "Paid amount exceeds the maximum supported value."));
        }
        else if (errors.Count == 0 && initialPaidAmount > previewFinalTotal)
        {
            errors.Add(new PurchasingError("InitialPaidAmountExceedsTotal", "InitialPaidAmount", "Paid amount cannot exceed the invoice total."));
        }

        if (initialPaidAmount > 0m && (!initialPaymentMethod.HasValue || !Enum.IsDefined(initialPaymentMethod.Value)))
        {
            errors.Add(new PurchasingError("PaymentMethodRequired", "InitialPaymentMethod", "Payment method is required when paid amount is greater than zero."));
        }

        return normalizedLines;
    }

    private static List<PurchaseReturnLineInput> ValidateReturnLines(
        IReadOnlyList<PurchaseReturnLineInput>? lines,
        List<PurchasingError> errors)
    {
        var normalizedLines = new List<PurchaseReturnLineInput>();

        if (lines is null || lines.Count == 0)
        {
            errors.Add(new PurchasingError("AtLeastOneLine", nameof(lines), "At least one return line is required."));
            return normalizedLines;
        }

        var seenInvoiceLines = new HashSet<Guid>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var prefix = $"Lines[{i}]";
            if (line is null)
            {
                errors.Add(new PurchasingError("InvalidLine", prefix, "Return line cannot be null."));
                continue;
            }

            if (line.PurchaseInvoiceLineId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceLineRequired", $"{prefix}.PurchaseInvoiceLineId", "Purchase Invoice Line ID is required."));
            }
            else if (!seenInvoiceLines.Add(line.PurchaseInvoiceLineId))
            {
                errors.Add(new PurchasingError("DuplicateReturnLine", $"{prefix}.PurchaseInvoiceLineId", "Duplicate invoice line in return."));
            }

            if (line.ReturnQuantity <= 0m)
            {
                errors.Add(new PurchasingError("QuantityPositive", $"{prefix}.ReturnQuantity", "Return quantity must be greater than zero."));
            }
            else if (!QuantityValidation.HasValidScale(line.ReturnQuantity) || line.ReturnQuantity > QuantityValidation.MaxValue)
            {
                errors.Add(new PurchasingError("QuantityOutOfRange", $"{prefix}.ReturnQuantity", "Return quantity must be a valid decimal(18,3) value."));
            }

            var notes = ValidateOptionalText(
                line.Notes,
                PurchaseReturnLine.NotesMaxLength,
                $"{prefix}.Notes",
                "LineNotesMaxLength",
                errors);

            normalizedLines.Add(line with { Notes = notes });
        }

        return normalizedLines;
    }

    private static void ValidatePagination(int pageNumber, int pageSize, List<PurchasingError> errors)
    {
        if (pageNumber < 1)
        {
            errors.Add(new PurchasingError("InvalidPageNumber", nameof(pageNumber), "Page number must be at least 1."));
        }

        if (pageSize < 1 || pageSize > PurchasingDefaults.MaxPageSize)
        {
            errors.Add(new PurchasingError("InvalidPageSize", nameof(pageSize), $"Page size must be between 1 and {PurchasingDefaults.MaxPageSize}."));
        }
    }

    private static string? ValidateUserId(string? userId, string field, List<PurchasingError> errors)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            errors.Add(new PurchasingError("UserRequired", field, "Acting user ID is required."));
            return null;
        }

        var trimmed = userId.Trim();
        if (trimmed.Length > Supplier.UserIdMaxLength)
        {
            errors.Add(new PurchasingError("UserIdMaxLength", field, $"User ID cannot exceed {Supplier.UserIdMaxLength} characters."));
            return null;
        }

        return trimmed;
    }

    private static string? ValidateRequiredText(
        string? value,
        int maxLength,
        string field,
        string requiredCode,
        string maxLengthCode,
        List<PurchasingError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new PurchasingError(requiredCode, field, "Value is required."));
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors.Add(new PurchasingError(maxLengthCode, field, $"Value cannot exceed {maxLength} characters."));
            return null;
        }

        return trimmed;
    }

    private static string? ValidateOptionalText(
        string? value,
        int maxLength,
        string field,
        string maxLengthCode,
        List<PurchasingError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors.Add(new PurchasingError(maxLengthCode, field, $"Value cannot exceed {maxLength} characters."));
            return null;
        }

        return trimmed;
    }

    private static string? NormalizeInitialPaymentReferenceNumber(
        decimal initialPaidAmount,
        PaymentMethod? initialPaymentMethod,
        string? referenceNumber,
        List<PurchasingError> errors)
    {
        if (initialPaidAmount <= 0m
            || !initialPaymentMethod.HasValue
            || initialPaymentMethod.Value == PaymentMethod.Cash)
        {
            return null;
        }

        return ValidateOptionalText(
            referenceNumber,
            SupplierPayment.ReferenceNumberMaxLength,
            "InitialPaymentReferenceNumber",
            "ReferenceNumberMaxLength",
            errors);
    }

    // --- Supplier Credits & Refunds (Phase 4 / ACC-OQ-06) ---

    public async Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (supplierId == Guid.Empty)
            {
                return PurchasingResult<decimal>.NotFound("SupplierNotFound", nameof(supplierId));
            }

            return EnsureSucceededHasValue(await _store.GetSupplierCreditBalanceAsync(supplierId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<decimal>.Cancelled();
        }
    }

    public async Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (supplierId == Guid.Empty)
            {
                return PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.NotFound("SupplierNotFound", nameof(supplierId));
            }

            return EnsureSucceededHasValue(await _store.GetSupplierCreditEntriesAsync(supplierId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(
        SupplierCreditEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            if (criteria.SupplierId == Guid.Empty)
            {
                return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.NotFound("SupplierNotFound", nameof(criteria.SupplierId));
            }

            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.EntryType.HasValue && !Enum.IsDefined(criteria.EntryType.Value))
            {
                errors.Add(new PurchasingError("InvalidCreditEntryType", nameof(criteria.EntryType), "Invalid credit entry type."));
            }

            if (criteria.Direction.HasValue && !Enum.IsDefined(criteria.Direction.Value))
            {
                errors.Add(new PurchasingError("InvalidCreditDirection", nameof(criteria.Direction), "Invalid credit direction."));
            }

            if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
            {
                errors.Add(new PurchasingError("InvalidDateRange", nameof(criteria.FromDate), "Start date cannot be later than end date."));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.SearchSupplierCreditEntriesAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierCreditEntryResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(
        SettleSupplierCreditInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.PurchaseInvoiceId == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvoiceIdRequired", nameof(input.PurchaseInvoiceId)));
            }

            if (input.ExpectedSupplierId.HasValue && input.ExpectedSupplierId.Value == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierIdRequired", nameof(input.ExpectedSupplierId)));
            }

            if (input.Amount <= 0m || input.Amount > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(input.Amount))
            {
                errors.Add(new PurchasingError("InvalidPaymentAmount", nameof(input.Amount)));
            }

            if (input.SettlementDate == default)
            {
                errors.Add(new PurchasingError("SettlementDateRequired", nameof(input.SettlementDate)));
            }

            var notes = ValidateOptionalText(input.Notes, SupplierCreditEntry.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);
            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with { Notes = notes };
            return EnsureSucceededHasValue(await _store.SettleSupplierCreditAsync(normalized, timestampUtc, userId!, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(
        RecordSupplierRefundInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.SupplierId == Guid.Empty)
            {
                errors.Add(new PurchasingError("SupplierIdRequired", nameof(input.SupplierId)));
            }

            if (input.PurchaseReturnId.HasValue && input.PurchaseReturnId.Value == Guid.Empty)
            {
                errors.Add(new PurchasingError("InvalidReturnId", nameof(input.PurchaseReturnId)));
            }

            if (input.Amount <= 0m || input.Amount > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(input.Amount))
            {
                errors.Add(new PurchasingError("InvalidRefundAmount", nameof(input.Amount)));
            }

            if (input.RefundDate == default)
            {
                errors.Add(new PurchasingError("RefundDateRequired", nameof(input.RefundDate)));
            }

            if (!Enum.IsDefined(input.PaymentMethod))
            {
                errors.Add(new PurchasingError("InvalidPaymentMethod", nameof(input.PaymentMethod)));
            }

            var refNum = input.PaymentMethod == PaymentMethod.Cash
                ? null
                : ValidateOptionalText(input.ReferenceNumber, SupplierRefund.ReferenceNumberMaxLength, nameof(input.ReferenceNumber), "ReferenceNumberMaxLength", errors);
            var notes = ValidateOptionalText(input.Notes, SupplierRefund.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);

            if (errors.Count > 0)
            {
                return PurchasingResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with { ReferenceNumber = refNum, Notes = notes };
            return EnsureSucceededHasValue(await _store.RecordSupplierRefundAsync(normalized, timestampUtc, userId!, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<Guid>.Cancelled();
        }
    }

    public async Task<PurchasingResult> VoidSupplierRefundAsync(
        VoidSupplierRefundInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<PurchasingError>();
            var userId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.RefundId == Guid.Empty)
            {
                errors.Add(new PurchasingError("RefundNotFound", nameof(input.RefundId), "Supplier refund ID is required."));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                SupplierRefund.VoidReasonMaxLength,
                nameof(input.Reason),
                "VoidReasonRequired",
                "VoidReasonMaxLength",
                errors);

            if (errors.Count > 0)
            {
                return PurchasingResult.Validation(errors.ToArray());
            }

            var normalizedInput = new VoidSupplierRefundInput(input.RefundId, reason!);
            return await _store.VoidSupplierRefundAsync(
                normalizedInput,
                _timeProvider.GetUtcNow(),
                userId!,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult.Cancelled();
        }
    }

    public async Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default)
    {
        if (supplierId == Guid.Empty)
        {
            return PurchasingResult<SupplierPayableSummaryResult>.NotFound("SupplierNotFound", nameof(supplierId));
        }

        try
        {
            return EnsureSucceededHasValue(await _store.GetSupplierPayableSummaryAsync(supplierId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierPayableSummaryResult>.Cancelled();
        }
    }

    public async Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(
        SupplierRefundSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<PurchasingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            if (criteria.PaymentMethod.HasValue && !Enum.IsDefined(criteria.PaymentMethod.Value))
            {
                errors.Add(new PurchasingError("InvalidPaymentMethod", nameof(criteria.PaymentMethod), "Invalid payment method."));
            }

            if (criteria.Status.HasValue && !Enum.IsDefined(criteria.Status.Value))
            {
                errors.Add(new PurchasingError("InvalidRefundStatus", nameof(criteria.Status), "Invalid supplier refund status."));
            }

            if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
            {
                errors.Add(new PurchasingError("InvalidDateRange", nameof(criteria.FromDate)));
            }

            if (errors.Count > 0)
            {
                return PurchasingResult<PagedResult<SupplierRefundResult>>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.SearchSupplierRefundsAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<PagedResult<SupplierRefundResult>>.Cancelled();
        }
    }

    public async Task<PurchasingResult<SupplierStatementResult>> GetSupplierStatementAsync(
        SupplierStatementCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.SupplierId == Guid.Empty)
        {
            return PurchasingResult<SupplierStatementResult>.NotFound("SupplierNotFound", nameof(criteria.SupplierId));
        }

        if (criteria.FromDate.HasValue && criteria.ToDate.HasValue && criteria.FromDate.Value > criteria.ToDate.Value)
        {
            return PurchasingResult<SupplierStatementResult>.Validation(
                new PurchasingError("InvalidDateRange", nameof(criteria.FromDate)));
        }

        try
        {
            return EnsureSucceededHasValue(await _store.GetSupplierStatementAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return PurchasingResult<SupplierStatementResult>.Cancelled();
        }
    }

    private static string? NormalizeFilter(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static PurchasingResult<T> EnsureSucceededHasValue<T>(PurchasingResult<T> result)
    {
        if (result.Outcome == PurchasingOutcome.Succeeded && result.Value is null)
        {
            return PurchasingResult<T>.Failure("UnexpectedEmptyResult", "Operation succeeded without returning a value.");
        }

        return result;
    }
}
