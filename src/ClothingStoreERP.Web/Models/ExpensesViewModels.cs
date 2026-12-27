using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Expenses;
using ClothingStoreERP.Domain.Expenses;

namespace ClothingStoreERP.Web.Models;

public sealed class ExpenseSearchViewModel
{
    public string? SearchTerm { get; set; }

    public Guid? ExpenseAccountId { get; set; }

    public ExpensePaymentMethod? PaymentMethod { get; set; }

    public ExpenseStatus? Status { get; set; }

    [DataType(DataType.Date)]
    public DateOnly? FromDate { get; set; }

    [DataType(DataType.Date)]
    public DateOnly? ToDate { get; set; }

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = ExpenseConstants.DefaultPageSize;

    public IReadOnlyList<ExpenseCategoryOptionDto> Categories { get; set; } = [];

    public ExpenseSearchResult Results { get; set; } = new(
        [],
        0,
        1,
        ExpenseConstants.DefaultPageSize,
        0m,
        0,
        0,
        []);
}

public sealed class CreateExpenseViewModel
{
    [Required(ErrorMessage = "Expenses_Error_InvalidDate")]
    [DataType(DataType.Date)]
    public DateOnly ExpenseDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessage = "Expenses_Error_ExpenseCategoryRequired")]
    public Guid? ExpenseAccountId { get; set; }

    [Required(ErrorMessage = "Expenses_Error_InvalidAmount")]
    [Range(0.01, 999999999999.99, ErrorMessage = "Expenses_Error_InvalidAmount")]
    public decimal? Amount { get; set; }

    [Required(ErrorMessage = "Expenses_Error_InvalidPaymentMethod")]
    public ExpensePaymentMethod PaymentMethod { get; set; } = ExpensePaymentMethod.Cash;

    [Required(ErrorMessage = "Expenses_Error_DescriptionRequired")]
    [StringLength(Expense.DescriptionMaxLength, ErrorMessage = "Expenses_Error_DescriptionTooLong")]
    public string Description { get; set; } = string.Empty;

    [StringLength(Expense.PayeeMaxLength, ErrorMessage = "Expenses_Error_PayeeTooLong")]
    public string? Payee { get; set; }

    [StringLength(Expense.ReferenceNumberMaxLength, ErrorMessage = "Expenses_Error_ReferenceNumberTooLong")]
    public string? ReferenceNumber { get; set; }

    [StringLength(Expense.NotesMaxLength, ErrorMessage = "Expenses_Error_NotesTooLong")]
    public string? Notes { get; set; }

    public IReadOnlyList<ExpenseCategoryOptionDto> Categories { get; set; } = [];
}

public sealed class ExpenseDetailsViewModel
{
    public ExpenseDetailsDto Expense { get; init; } = null!;

    public VoidExpenseViewModel VoidForm { get; init; } = new();
}

public sealed class VoidExpenseViewModel
{
    [Required]
    public Guid ExpenseId { get; set; }

    [Required(ErrorMessage = "Expenses_Error_VoidReasonRequired")]
    [StringLength(Expense.VoidReasonMaxLength, ErrorMessage = "Expenses_Error_VoidReasonTooLong")]
    public string Reason { get; set; } = string.Empty;
}
