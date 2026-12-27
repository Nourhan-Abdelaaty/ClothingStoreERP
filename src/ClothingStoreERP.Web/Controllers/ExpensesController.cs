using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Expenses;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[HasScreenPermission(ScreenPermissions.AccountingExpenses)]
public sealed class ExpensesController : Controller
{
    private readonly IExpenseUseCases _expenses;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ExpensesController(
        IExpenseUseCases expenses,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(expenses);
        ArgumentNullException.ThrowIfNull(localizer);

        _expenses = expenses;
        _localizer = localizer;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        ExpenseSearchViewModel filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var categoriesResult = await _expenses.GetCategoriesAsync(includeInactive: true, cancellationToken);
        filter.Categories = categoriesResult.Succeeded && categoriesResult.Value is not null
            ? categoriesResult.Value
            : [];

        var searchResult = await _expenses.SearchAsync(
            new ExpenseSearchCriteria(
                filter.SearchTerm,
                filter.ExpenseAccountId,
                filter.PaymentMethod,
                filter.Status,
                filter.FromDate,
                filter.ToDate,
                filter.PageNumber,
                filter.PageSize),
            cancellationToken);

        if (searchResult.Succeeded && searchResult.Value is not null)
        {
            filter.Results = searchResult.Value;
            filter.PageNumber = searchResult.Value.PageNumber;
            filter.PageSize = searchResult.Value.PageSize;
        }
        else
        {
            AddExpenseErrors(searchResult.Errors);
        }

        return View(filter);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken = default)
    {
        var model = new CreateExpenseViewModel
        {
            ExpenseDate = DateOnly.FromDateTime(DateTime.Today),
            Categories = await LoadActiveCategoriesAsync(cancellationToken)
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        CreateExpenseViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid || !model.ExpenseAccountId.HasValue || !model.Amount.HasValue)
        {
            model.Categories = await LoadActiveCategoriesAsync(cancellationToken);
            return View(model);
        }

        var userId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _expenses.CreateAsync(
            new CreateExpenseInput(
                model.ExpenseDate,
                model.ExpenseAccountId.Value,
                model.Amount.Value,
                model.PaymentMethod,
                model.Description,
                model.Payee,
                model.ReferenceNumber,
                model.Notes),
            userId,
            cancellationToken);

        if (!result.Succeeded)
        {
            AddExpenseErrors(result.Errors);
            model.Categories = await LoadActiveCategoriesAsync(cancellationToken);
            return View(model);
        }

        TempData["ExpensesSuccess"] = _localizer["Expenses_CreatedSuccess"].Value;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _expenses.GetByIdAsync(id, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            if (result.Outcome == ExpenseOutcome.NotFound)
            {
                TempData["ExpensesError"] = _localizer["Expenses_Error_ExpenseNotFound"].Value;
                return RedirectToAction(nameof(Index));
            }

            TempData["ExpensesError"] = _localizer["Expenses_Error_ExpensePersistenceFailure"].Value;
            return RedirectToAction(nameof(Index));
        }

        var model = new ExpenseDetailsViewModel
        {
            Expense = result.Value,
            VoidForm = new VoidExpenseViewModel { ExpenseId = result.Value.Id }
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Void(
        VoidExpenseViewModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (model.ExpenseId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            var detailResult = await _expenses.GetByIdAsync(model.ExpenseId, cancellationToken);
            if (!detailResult.Succeeded || detailResult.Value is null)
            {
                return RedirectToAction(nameof(Index));
            }

            return View(nameof(Details), new ExpenseDetailsViewModel
            {
                Expense = detailResult.Value,
                VoidForm = model
            });
        }

        var userId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _expenses.VoidAsync(
            new VoidExpenseInput(model.ExpenseId, model.Reason),
            userId,
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ExpensesError"] = ResolveFirstErrorMessage(result.Errors);
            return RedirectToAction(nameof(Details), new { id = model.ExpenseId });
        }

        TempData["ExpensesSuccess"] = _localizer["Expenses_VoidedSuccess"].Value;
        return RedirectToAction(nameof(Details), new { id = model.ExpenseId });
    }

    private async Task<IReadOnlyList<ExpenseCategoryOptionDto>> LoadActiveCategoriesAsync(
        CancellationToken cancellationToken)
    {
        var result = await _expenses.GetCategoriesAsync(includeInactive: false, cancellationToken);
        return result.Succeeded && result.Value is not null ? result.Value : [];
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier);

    private void AddExpenseErrors(IReadOnlyList<ExpenseError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Expenses_Error_ExpensePersistenceFailure"].Value);
            return;
        }

        foreach (var error in errors)
        {
            var key = $"Expenses_Error_{error.Code}";
            var localized = _localizer[key];
            var message = localized.ResourceNotFound
                ? (string.IsNullOrWhiteSpace(error.Message) ? _localizer["Expenses_Error_ExpensePersistenceFailure"].Value : error.Message)
                : localized.Value;

            ModelState.AddModelError(error.Field ?? string.Empty, message);
        }
    }

    private string ResolveFirstErrorMessage(IReadOnlyList<ExpenseError>? errors)
    {
        var first = errors?.FirstOrDefault();
        if (first is null)
        {
            return _localizer["Expenses_Error_ExpensePersistenceFailure"].Value;
        }

        var key = $"Expenses_Error_{first.Code}";
        var localized = _localizer[key];
        if (!localized.ResourceNotFound)
        {
            return localized.Value;
        }

        return string.IsNullOrWhiteSpace(first.Message)
            ? _localizer["Expenses_Error_ExpensePersistenceFailure"].Value
            : first.Message;
    }
}
