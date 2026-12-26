using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Sales;

public sealed class SalesUseCases : ISalesUseCases
{
    private readonly ISalesStore _store;
    private readonly TimeProvider _timeProvider;

    public SalesUseCases(ISalesStore store, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _store = store;
        _timeProvider = timeProvider;
    }

    // --- Variant Lookup ---

    public async Task<SalesResult<VariantLookupResult>> LookupVariantAsync(
        string query,
        Guid? warehouseId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return SalesResult<VariantLookupResult>.Validation(
                    new SalesError("QueryRequired", nameof(query), "SKU or barcode query is required."));
            }

            var result = await _store.LookupVariantAsync(query.Trim(), warehouseId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<VariantLookupResult>.Cancelled();
        }
    }

    // --- Customers ---

    public async Task<SalesResult<PagedResult<CustomerResult>>> SearchCustomersAsync(
        CustomerSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<SalesError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            if (errors.Count > 0)
            {
                return SalesResult<PagedResult<CustomerResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria.Name is null
                ? criteria
                : criteria with { Name = criteria.Name.Trim() };

            var result = await _store.SearchCustomersAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<CustomerResult>>.Cancelled();
        }
    }

    public async Task<SalesResult<CustomerResult>> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (customerId == Guid.Empty)
            {
                return SalesResult<CustomerResult>.NotFound("CustomerNotFound", nameof(customerId));
            }

            var result = await _store.GetCustomerAsync(customerId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<CustomerResult>.Cancelled();
        }
    }

    public async Task<SalesResult<Guid>> CreateCustomerAsync(
        CreateCustomerInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            ValidateRequiredText(input.Name, Customer.NameMaxLength, "CustomerName", nameof(input.Name), errors);
            ValidateOptionalText(input.Phone, Customer.PhoneMaxLength, "CustomerPhoneTooLong", nameof(input.Phone), errors);
            ValidateOptionalText(input.Email, Customer.EmailMaxLength, "CustomerEmailTooLong", nameof(input.Email), errors);
            ValidateOptionalText(input.Address, Customer.AddressMaxLength, "CustomerAddressTooLong", nameof(input.Address), errors);
            ValidateOptionalText(input.Notes, Customer.NotesMaxLength, "CustomerNotesTooLong", nameof(input.Notes), errors);
            ValidateNonNegativeMoney(input.CreditLimit, "InvalidCreditLimit", nameof(input.CreditLimit), errors);

            if (errors.Count > 0)
            {
                return SalesResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                Name = input.Name.Trim(),
                Phone = NormalizeOptional(input.Phone),
                Email = NormalizeOptional(input.Email),
                Address = NormalizeOptional(input.Address),
                Notes = NormalizeOptional(input.Notes)
            };

            var result = await _store.CreateCustomerAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<Guid>.Cancelled();
        }
    }

    public async Task<SalesResult> UpdateCustomerAsync(
        UpdateCustomerInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.CustomerId == Guid.Empty)
            {
                errors.Add(new SalesError("CustomerNotFound", nameof(input.CustomerId), "Customer ID is required."));
            }

            ValidateRequiredText(input.Name, Customer.NameMaxLength, "CustomerName", nameof(input.Name), errors);
            ValidateOptionalText(input.Phone, Customer.PhoneMaxLength, "CustomerPhoneTooLong", nameof(input.Phone), errors);
            ValidateOptionalText(input.Email, Customer.EmailMaxLength, "CustomerEmailTooLong", nameof(input.Email), errors);
            ValidateOptionalText(input.Address, Customer.AddressMaxLength, "CustomerAddressTooLong", nameof(input.Address), errors);
            ValidateOptionalText(input.Notes, Customer.NotesMaxLength, "CustomerNotesTooLong", nameof(input.Notes), errors);

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                Name = input.Name.Trim(),
                Phone = NormalizeOptional(input.Phone),
                Email = NormalizeOptional(input.Email),
                Address = NormalizeOptional(input.Address),
                Notes = NormalizeOptional(input.Notes)
            };

            return await _store.UpdateCustomerAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    public async Task<SalesResult> UpdateCustomerCreditLimitAsync(
        UpdateCustomerCreditLimitInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.CustomerId == Guid.Empty)
            {
                errors.Add(new SalesError("CustomerNotFound", nameof(input.CustomerId), "Customer ID is required."));
            }

            ValidateNonNegativeMoney(input.NewCreditLimit, "InvalidCreditLimit", nameof(input.NewCreditLimit), errors);

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            return await _store.UpdateCustomerCreditLimitAsync(
                input,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    public async Task<SalesResult> SetCustomerActiveAsync(
        Guid customerId,
        bool isActive,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (customerId == Guid.Empty)
            {
                errors.Add(new SalesError("CustomerNotFound", nameof(customerId), "Customer ID is required."));
            }

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            return await _store.SetCustomerActiveAsync(
                customerId,
                isActive,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    // --- Sales Invoices & POS ---

    public async Task<SalesResult<PagedResult<SalesInvoiceSummaryResult>>> SearchInvoicesAsync(
        SalesInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<SalesError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            ValidateDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria with
            {
                InvoiceNumber = NormalizeOptional(criteria.InvoiceNumber),
                CustomerName = NormalizeOptional(criteria.CustomerName)
            };

            var result = await _store.SearchInvoicesAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Cancelled();
        }
    }

    public async Task<SalesResult<SalesInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (invoiceId == Guid.Empty)
            {
                return SalesResult<SalesInvoiceDetailResult>.NotFound("InvoiceNotFound", nameof(invoiceId));
            }

            var result = await _store.GetInvoiceAsync(invoiceId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<SalesInvoiceDetailResult>.Cancelled();
        }
    }

    public async Task<SalesResult<Guid>> CreateInvoiceDraftAsync(
        CreateSalesInvoiceDraftInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            ValidateInvoiceHeader(input.CustomerId, input.SaleType, input.DiscountType, input.DiscountValue, input.Notes, errors);
            ValidateInvoiceLines(input.Lines, "Lines", errors);

            if (errors.Count > 0)
            {
                return SalesResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with { Notes = NormalizeOptional(input.Notes) };
            var result = await _store.CreateInvoiceDraftAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<Guid>.Cancelled();
        }
    }

    public async Task<SalesResult> UpdateInvoiceDraftAsync(
        UpdateSalesInvoiceDraftInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.InvoiceId == Guid.Empty)
            {
                errors.Add(new SalesError("InvoiceNotFound", nameof(input.InvoiceId), "Invoice ID is required."));
            }

            ValidateInvoiceHeader(input.CustomerId, input.SaleType, input.DiscountType, input.DiscountValue, input.Notes, errors);
            ValidateInvoiceLines(input.Lines, "Lines", errors);

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            var normalized = input with { Notes = NormalizeOptional(input.Notes) };
            return await _store.UpdateInvoiceDraftAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    public async Task<SalesResult> ApproveInvoiceDraftAsync(
        ApproveSalesInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.InvoiceId == Guid.Empty)
            {
                errors.Add(new SalesError("InvoiceNotFound", nameof(input.InvoiceId), "Invoice ID is required."));
            }

            ValidateOptionalText(input.PaymentNotes, SalesPayment.NotesMaxLength, "PaymentNotesTooLong", nameof(input.PaymentNotes), errors);

            if (input.InitialPayments is not null && input.InitialPayments.Count > 0)
            {
                ValidatePaymentMethodLines(input.InitialPayments, customerId: null, enforceCustomerCreditRule: false, nameof(input.InitialPayments), errors);
            }

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                InitialPayments = NormalizePaymentLines(input.InitialPayments),
                PaymentNotes = NormalizeOptional(input.PaymentNotes)
            };

            return await _store.ApproveInvoiceDraftAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    public async Task<SalesResult> CancelInvoiceDraftAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (invoiceId == Guid.Empty)
            {
                errors.Add(new SalesError("InvoiceNotFound", nameof(invoiceId), "Invoice ID is required."));
            }

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            return await _store.CancelInvoiceDraftAsync(
                invoiceId,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    public async Task<SalesResult<Guid>> CompletePosSaleAsync(
        CompletePosSaleInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            ValidateInvoiceHeader(input.CustomerId, input.SaleType, input.DiscountType, input.DiscountValue, input.Notes, errors);
            ValidateInvoiceLines(input.Lines, "Lines", errors);

            // Validate split payment allocations (empty is allowed here for registered customers with zero payment;
            // store checks FinalTotal == PaidAmount for Walk-in under UD-01 inside the transaction).
            if (input.Payments is not null && input.Payments.Count > 0)
            {
                ValidatePaymentMethodLines(input.Payments, input.CustomerId, enforceCustomerCreditRule: true, nameof(input.Payments), errors);
            }

            if (errors.Count > 0)
            {
                return SalesResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                Notes = NormalizeOptional(input.Notes),
                Payments = NormalizePaymentLines(input.Payments)
            };

            var result = await _store.CompletePosSaleAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<Guid>.Cancelled();
        }
    }

    // --- Sales Payments ---

    public async Task<SalesResult<PagedResult<SalesPaymentResult>>> SearchPaymentsAsync(
        SalesPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<SalesError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            ValidateDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return SalesResult<PagedResult<SalesPaymentResult>>.Validation(errors.ToArray());
            }

            var result = await _store.SearchPaymentsAsync(criteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesPaymentResult>>.Cancelled();
        }
    }

    public async Task<SalesResult<Guid>> RecordPaymentAsync(
        RecordSalesPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.SalesInvoiceId == Guid.Empty)
            {
                errors.Add(new SalesError("InvoiceNotFound", nameof(input.SalesInvoiceId), "Sales Invoice ID is required."));
            }

            ValidateOptionalText(input.Notes, SalesPayment.NotesMaxLength, "PaymentNotesTooLong", nameof(input.Notes), errors);

            if (input.MethodLines is null || input.MethodLines.Count == 0)
            {
                errors.Add(new SalesError("PaymentMethodsRequired", nameof(input.MethodLines), "At least one payment method line is required."));
            }
            else
            {
                ValidatePaymentMethodLines(input.MethodLines, customerId: null, enforceCustomerCreditRule: false, nameof(input.MethodLines), errors);
            }

            if (errors.Count > 0)
            {
                return SalesResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                MethodLines = NormalizePaymentLines(input.MethodLines),
                Notes = NormalizeOptional(input.Notes)
            };

            var result = await _store.RecordPaymentAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<Guid>.Cancelled();
        }
    }

    public async Task<SalesResult> VoidPaymentAsync(
        VoidSalesPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.PaymentId == Guid.Empty)
            {
                errors.Add(new SalesError("PaymentNotFound", nameof(input.PaymentId), "Payment ID is required."));
            }

            ValidateRequiredText(input.Reason, SalesPayment.VoidReasonMaxLength, "VoidReason", nameof(input.Reason), errors);

            if (errors.Count > 0)
            {
                return SalesResult.Validation(errors.ToArray());
            }

            var normalized = input with { Reason = input.Reason.Trim() };
            return await _store.VoidPaymentAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return SalesResult.Cancelled();
        }
    }

    // --- Sales Returns & Exchanges ---

    public async Task<SalesResult<PagedResult<SalesReturnSummaryResult>>> SearchReturnsAsync(
        SalesReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<SalesError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            ValidateDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return SalesResult<PagedResult<SalesReturnSummaryResult>>.Validation(errors.ToArray());
            }

            var result = await _store.SearchReturnsAsync(criteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<PagedResult<SalesReturnSummaryResult>>.Cancelled();
        }
    }

    public async Task<SalesResult<SalesReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (returnId == Guid.Empty)
            {
                return SalesResult<SalesReturnDetailResult>.NotFound("ReturnNotFound", nameof(returnId));
            }

            var result = await _store.GetReturnAsync(returnId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<SalesReturnDetailResult>.Cancelled();
        }
    }

    public async Task<SalesResult<Guid>> CreateAndApproveReturnAsync(
        CreateSalesReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<SalesError>();
            ValidateUserId(performedByUserId, errors);
            if (input.SalesInvoiceId == Guid.Empty)
            {
                errors.Add(new SalesError("InvoiceNotFound", nameof(input.SalesInvoiceId), "Original sales invoice ID is required."));
            }

            if (!Enum.IsDefined(input.ReturnType))
            {
                errors.Add(new SalesError("InvalidReturnType", nameof(input.ReturnType), "Invalid return type."));
            }

            ValidateRequiredText(input.Reason, SalesReturn.ReasonMaxLength, "ReturnReason", nameof(input.Reason), errors);
            ValidateOptionalText(input.Notes, SalesReturn.NotesMaxLength, "ReturnNotesTooLong", nameof(input.Notes), errors);
            ValidateNonNegativeMoney(input.CashRefundAmount, "InvalidCashRefund", nameof(input.CashRefundAmount), errors);
            ValidateNonNegativeMoney(input.CustomerCreditAmount, "InvalidCustomerCredit", nameof(input.CustomerCreditAmount), errors);
            ValidateNonNegativeMoney(input.BalanceReductionAmount, "InvalidBalanceReduction", nameof(input.BalanceReductionAmount), errors);

            if (input.Lines is null || input.Lines.Count == 0)
            {
                errors.Add(new SalesError("ReturnLinesRequired", nameof(input.Lines), "At least one return line is required."));
            }
            else
            {
                var seenInvoiceLineIds = new HashSet<Guid>();
                for (var i = 0; i < input.Lines.Count; i++)
                {
                    var line = input.Lines[i];
                    if (line is null || line.SalesInvoiceLineId == Guid.Empty)
                    {
                        errors.Add(new SalesError("InvalidReturnLine", $"Lines[{i}].SalesInvoiceLineId", "Original invoice line ID is required."));
                        continue;
                    }

                    if (!seenInvoiceLineIds.Add(line.SalesInvoiceLineId))
                    {
                        errors.Add(new SalesError("DuplicateReturnLine", $"Lines[{i}].SalesInvoiceLineId", "Duplicate invoice line entries are not allowed within a return."));
                    }

                    ValidatePositiveQuantity(line.Quantity, $"Lines[{i}].Quantity", errors);
                    ValidateOptionalText(line.Notes, SalesReturnLine.NotesMaxLength, "ReturnLineNotesTooLong", $"Lines[{i}].Notes", errors);
                }
            }

            if (input.ReturnType == SalesReturnType.Exchange)
            {
                if (input.ReplacementLines is null || input.ReplacementLines.Count == 0)
                {
                    errors.Add(new SalesError("ReplacementLinesRequired", nameof(input.ReplacementLines), "Exchange returns require at least one replacement item."));
                }
                else
                {
                    ValidateInvoiceLines(input.ReplacementLines, nameof(input.ReplacementLines), errors);
                }

                ValidateDiscount(input.ReplacementDiscountType, input.ReplacementDiscountValue, nameof(input.ReplacementDiscountValue), errors);

                if (input.ReplacementPayments is not null && input.ReplacementPayments.Count > 0)
                {
                    ValidatePaymentMethodLines(input.ReplacementPayments, customerId: null, enforceCustomerCreditRule: false, nameof(input.ReplacementPayments), errors);
                }
            }

            if (errors.Count > 0)
            {
                return SalesResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                Reason = input.Reason.Trim(),
                Notes = NormalizeOptional(input.Notes),
                ReplacementPayments = NormalizePaymentLines(input.ReplacementPayments)
            };

            var result = await _store.CreateAndApproveReturnAsync(
                normalized,
                _timeProvider.GetUtcNow(),
                performedByUserId.Trim(),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<Guid>.Cancelled();
        }
    }

    // --- Customer Statement ---

    public async Task<SalesResult<CustomerStatementResult>> GetCustomerStatementAsync(
        CustomerStatementCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<SalesError>();
            if (criteria.CustomerId == Guid.Empty)
            {
                errors.Add(new SalesError("CustomerNotFound", nameof(criteria.CustomerId), "Customer ID is required."));
            }

            ValidateDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return SalesResult<CustomerStatementResult>.Validation(errors.ToArray());
            }

            var result = await _store.GetCustomerStatementAsync(criteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return SalesResult<CustomerStatementResult>.Cancelled();
        }
    }

    // --- Validation Helpers ---

    private static void ValidateInvoiceHeader(
        Guid? customerId,
        SaleType saleType,
        DiscountType discountType,
        decimal discountValue,
        string? notes,
        List<SalesError> errors)
    {
        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            errors.Add(new SalesError("CustomerNotFound", nameof(customerId), "Customer ID cannot be an empty GUID."));
        }

        if (!Enum.IsDefined(saleType))
        {
            errors.Add(new SalesError("InvalidSaleType", nameof(saleType), "Invalid sale type."));
        }
        else if (saleType == SaleType.Credit && !customerId.HasValue)
        {
            // UD-01: Walk-in customers cannot make credit sales.
            errors.Add(new SalesError("CreditSaleRequiresCustomer", nameof(customerId), "Credit sales require a registered customer."));
        }

        ValidateDiscount(discountType, discountValue, nameof(discountValue), errors);
        ValidateOptionalText(notes, SalesInvoice.NotesMaxLength, "InvoiceNotesTooLong", nameof(notes), errors);
    }

    private static void ValidateInvoiceLines(
        IReadOnlyList<SalesInvoiceLineInput>? lines,
        string fieldPrefix,
        List<SalesError> errors)
    {
        if (lines is null || lines.Count == 0)
        {
            errors.Add(new SalesError("InvoiceLinesRequired", fieldPrefix, "At least one invoice line is required."));
            return;
        }

        var seenVariantIds = new HashSet<Guid>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line is null || line.ProductVariantId == Guid.Empty)
            {
                errors.Add(new SalesError("VariantRequired", $"{fieldPrefix}[{i}].ProductVariantId", "Product Variant is required."));
                continue;
            }

            // UD-08: Reject duplicate Product Variant/SKU lines; never auto-merge.
            if (!seenVariantIds.Add(line.ProductVariantId))
            {
                errors.Add(new SalesError(
                    "DuplicateSkuInInvoice",
                    $"{fieldPrefix}[{i}].ProductVariantId",
                    SalesDefaults.DuplicateSkuMessage));
            }

            ValidatePositiveQuantity(line.Quantity, $"{fieldPrefix}[{i}].Quantity", errors);
            if (line.UnitPrice.HasValue)
            {
                ValidateNonNegativeMoney(line.UnitPrice.Value, "InvalidUnitPrice", $"{fieldPrefix}[{i}].UnitPrice", errors);
            }
            ValidateDiscount(line.LineDiscountType, line.LineDiscountValue, $"{fieldPrefix}[{i}].LineDiscountValue", errors);
        }
    }

    private static void ValidatePaymentMethodLines(
        IReadOnlyList<PaymentMethodAllocationInput> lines,
        Guid? customerId,
        bool enforceCustomerCreditRule,
        string fieldPrefix,
        List<SalesError> errors)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line is null)
            {
                errors.Add(new SalesError("InvalidPaymentMethodLine", $"{fieldPrefix}[{i}]", "Payment method line cannot be null."));
                continue;
            }

            if (!Enum.IsDefined(line.PaymentMethod))
            {
                errors.Add(new SalesError("InvalidPaymentMethod", $"{fieldPrefix}[{i}].PaymentMethod", "Invalid payment method."));
            }
            else if (enforceCustomerCreditRule && line.PaymentMethod == SalesPaymentMethod.CustomerCredit && !customerId.HasValue)
            {
                // EC-01 / UD-06: CustomerCredit is available only to registered customers.
                errors.Add(new SalesError(
                    "CustomerCreditRequiresCustomer",
                    $"{fieldPrefix}[{i}].PaymentMethod",
                    "Customer Credit payment method is only available for registered customers."));
            }

            ValidatePositiveMoney(line.Amount, "InvalidPaymentAmount", $"{fieldPrefix}[{i}].Amount", errors);
            ValidateOptionalText(line.ReferenceNumber, SalesPaymentMethodLine.ReferenceNumberMaxLength, "PaymentReferenceTooLong", $"{fieldPrefix}[{i}].ReferenceNumber", errors);
        }
    }

    private static IReadOnlyList<PaymentMethodAllocationInput> NormalizePaymentLines(
        IReadOnlyList<PaymentMethodAllocationInput>? lines)
    {
        if (lines is null || lines.Count == 0)
        {
            return [];
        }

        return lines
            .Select(line => line.PaymentMethod is SalesPaymentMethod.Cash or SalesPaymentMethod.CustomerCredit
                ? line with { ReferenceNumber = null }
                : line with { ReferenceNumber = NormalizeOptional(line.ReferenceNumber) })
            .ToList();
    }

    private static void ValidateDiscount(DiscountType discountType, decimal discountValue, string field, List<SalesError> errors)
    {
        if (!Enum.IsDefined(discountType))
        {
            errors.Add(new SalesError("InvalidDiscountType", field, "Invalid discount type."));
            return;
        }

        if (discountType == DiscountType.None)
        {
            return;
        }

        ValidateNonNegativeMoney(discountValue, "InvalidDiscountValue", field, errors);
        if (discountType == DiscountType.Percentage && discountValue > 100m)
        {
            errors.Add(new SalesError("DiscountPercentageOutOfRange", field, "Percentage discount must be between 0 and 100."));
        }
    }

    private static void ValidatePagination(int pageNumber, int pageSize, List<SalesError> errors)
    {
        if (pageNumber < 1)
        {
            errors.Add(new SalesError("InvalidPageNumber", "PageNumber", "Page number must be at least 1."));
        }

        if (pageSize < 1 || pageSize > SalesDefaults.MaxPageSize)
        {
            errors.Add(new SalesError("InvalidPageSize", "PageSize", $"Page size must be between 1 and {SalesDefaults.MaxPageSize}."));
        }
    }

    private static void ValidateDateRange(DateOnly? fromDate, DateOnly? toDate, List<SalesError> errors)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            errors.Add(new SalesError("InvalidDateRange", "FromDate", "From date cannot be after To date."));
        }
    }

    private static void ValidateUserId(string userId, List<SalesError> errors)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.Trim().Length > SalesInvoice.UserIdMaxLength)
        {
            errors.Add(new SalesError("InvalidUserId", "PerformedByUserId", "A valid acting user ID is required."));
        }
    }

    private static void ValidateRequiredText(string value, int maxLength, string code, string field, List<SalesError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new SalesError($"{code}Required", field, "Value is required."));
        }
        else if (value.Trim().Length > maxLength)
        {
            errors.Add(new SalesError($"{code}TooLong", field, $"Value cannot exceed {maxLength} characters."));
        }
    }

    private static void ValidateOptionalText(string? value, int maxLength, string code, string field, List<SalesError> errors)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length > maxLength)
        {
            errors.Add(new SalesError(code, field, $"Value cannot exceed {maxLength} characters."));
        }
    }

    private static void ValidateNonNegativeMoney(decimal value, string code, string field, List<SalesError> errors)
    {
        if (value < 0m || !MoneyValidation.HasValidScale(value) || value > MoneyValidation.MaxValue)
        {
            errors.Add(new SalesError(code, field, "Amount must be a non-negative monetary value with at most two decimal places."));
        }
    }

    private static void ValidatePositiveMoney(decimal value, string code, string field, List<SalesError> errors)
    {
        if (value <= 0m || !MoneyValidation.HasValidScale(value) || value > MoneyValidation.MaxValue)
        {
            errors.Add(new SalesError(code, field, "Amount must be greater than zero with at most two decimal places."));
        }
    }

    private static void ValidatePositiveQuantity(decimal value, string field, List<SalesError> errors)
    {
        if (value <= 0m || !QuantityValidation.HasValidScale(value) || value > QuantityValidation.MaxValue)
        {
            errors.Add(new SalesError("InvalidQuantity", field, "Quantity must be greater than zero with at most three decimal places."));
        }
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static SalesResult<T> EnsureSucceededHasValue<T>(SalesResult<T> result)
    {
        if (result.Outcome == SalesOutcome.Succeeded && result.Value is null)
        {
            return SalesResult<T>.Failure("SalesPersistenceFailure", "Store returned a succeeded outcome without a value.");
        }

        return result;
    }
}
