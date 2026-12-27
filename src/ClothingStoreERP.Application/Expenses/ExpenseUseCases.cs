using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Expenses;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Expenses;

public sealed class ExpenseUseCases : IExpenseUseCases
{
    private readonly IExpenseStore _store;

    public ExpenseUseCases(IExpenseStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public Task<ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>> GetCategoriesAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
        => _store.GetCategoriesAsync(includeInactive, cancellationToken);

    public Task<ExpenseResult<ExpenseSearchResult>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var pageNumber = criteria.PageNumber < 1 ? 1 : criteria.PageNumber;
        var pageSize = criteria.PageSize switch
        {
            < 1 => ExpenseConstants.DefaultPageSize,
            > ExpenseConstants.MaxPageSize => ExpenseConstants.MaxPageSize,
            _ => criteria.PageSize
        };

        var fromDate = criteria.FromDate;
        var toDate = criteria.ToDate;
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        var normalized = new ExpenseSearchCriteria(
            SearchTerm: string.IsNullOrWhiteSpace(criteria.SearchTerm) ? null : criteria.SearchTerm.Trim(),
            ExpenseAccountId: criteria.ExpenseAccountId is { } accId && accId != Guid.Empty ? accId : null,
            PaymentMethod: criteria.PaymentMethod.HasValue && Enum.IsDefined(criteria.PaymentMethod.Value)
                ? criteria.PaymentMethod
                : null,
            Status: criteria.Status.HasValue && Enum.IsDefined(criteria.Status.Value)
                ? criteria.Status
                : null,
            FromDate: fromDate,
            ToDate: toDate,
            PageNumber: pageNumber,
            PageSize: pageSize);

        return _store.SearchAsync(normalized, cancellationToken);
    }

    public Task<ExpenseResult<ExpenseDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            return Task.FromResult(ExpenseResult<ExpenseDetailsDto>.Failure(
                ExpenseOutcome.NotFound,
                "ExpenseNotFound",
                nameof(id)));
        }

        return _store.GetByIdAsync(id, cancellationToken);
    }

    public Task<ExpenseResult<Guid>> CreateAsync(
        CreateExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<ExpenseError>();

        if (string.IsNullOrWhiteSpace(performedByUserId))
        {
            errors.Add(new ExpenseError("UserIdRequired"));
        }

        if (input.ExpenseDate == default
            || input.ExpenseDate.Year < AccountingPeriod.MinFiscalYear
            || input.ExpenseDate.Year > AccountingPeriod.MaxFiscalYear)
        {
            errors.Add(new ExpenseError("InvalidDate", nameof(input.ExpenseDate)));
        }

        if (input.ExpenseAccountId == Guid.Empty)
        {
            errors.Add(new ExpenseError("ExpenseCategoryRequired", nameof(input.ExpenseAccountId)));
        }

        if (input.Amount <= 0m || input.Amount > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(input.Amount))
        {
            errors.Add(new ExpenseError("InvalidAmount", nameof(input.Amount)));
        }

        if (!Enum.IsDefined(input.PaymentMethod))
        {
            errors.Add(new ExpenseError("InvalidPaymentMethod", nameof(input.PaymentMethod)));
        }

        if (string.IsNullOrWhiteSpace(input.Description))
        {
            errors.Add(new ExpenseError("DescriptionRequired", nameof(input.Description)));
        }
        else if (input.Description.Trim().Length > Expense.DescriptionMaxLength)
        {
            errors.Add(new ExpenseError("DescriptionTooLong", nameof(input.Description)));
        }

        if (!string.IsNullOrWhiteSpace(input.Payee) && input.Payee.Trim().Length > Expense.PayeeMaxLength)
        {
            errors.Add(new ExpenseError("PayeeTooLong", nameof(input.Payee)));
        }

        if (!string.IsNullOrWhiteSpace(input.ReferenceNumber) && input.ReferenceNumber.Trim().Length > Expense.ReferenceNumberMaxLength)
        {
            errors.Add(new ExpenseError("ReferenceNumberTooLong", nameof(input.ReferenceNumber)));
        }

        if (!string.IsNullOrWhiteSpace(input.Notes) && input.Notes.Trim().Length > Expense.NotesMaxLength)
        {
            errors.Add(new ExpenseError("NotesTooLong", nameof(input.Notes)));
        }

        if (errors.Count > 0)
        {
            return Task.FromResult(ExpenseResult<Guid>.Validation(errors.ToArray()));
        }

        var normalized = input with
        {
            Amount = MoneyValidation.Round2(input.Amount),
            Description = input.Description.Trim(),
            Payee = string.IsNullOrWhiteSpace(input.Payee) ? null : input.Payee.Trim(),
            ReferenceNumber = string.IsNullOrWhiteSpace(input.ReferenceNumber) ? null : input.ReferenceNumber.Trim(),
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim()
        };

        return _store.CreateAsync(normalized, performedByUserId.Trim(), cancellationToken);
    }

    public Task<ExpenseResult> VoidAsync(
        VoidExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<ExpenseError>();

        if (string.IsNullOrWhiteSpace(performedByUserId))
        {
            errors.Add(new ExpenseError("UserIdRequired"));
        }

        if (input.ExpenseId == Guid.Empty)
        {
            errors.Add(new ExpenseError("ExpenseNotFound", nameof(input.ExpenseId)));
        }

        if (string.IsNullOrWhiteSpace(input.Reason))
        {
            errors.Add(new ExpenseError("VoidReasonRequired", nameof(input.Reason)));
        }
        else if (input.Reason.Trim().Length > Expense.VoidReasonMaxLength)
        {
            errors.Add(new ExpenseError("VoidReasonTooLong", nameof(input.Reason)));
        }

        if (errors.Count > 0)
        {
            return Task.FromResult(ExpenseResult.Validation(errors.ToArray()));
        }

        var normalized = new VoidExpenseInput(input.ExpenseId, input.Reason.Trim());
        return _store.VoidAsync(normalized, performedByUserId.Trim(), cancellationToken);
    }
}
