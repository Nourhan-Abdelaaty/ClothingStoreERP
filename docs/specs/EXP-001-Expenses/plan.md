# EXP-001: Implementation Plan

## Architecture Alignment
Follows the repository's simplified Clean Architecture Modular Monolith:
- **Domain (`ClothingStoreERP.Domain/Expenses`)**: `ExpenseEnums.cs`, `Expense.cs` (zero external dependencies).
- **Application (`ClothingStoreERP.Application/Expenses`)**: `ExpensesContracts.cs`, `ExpenseUseCases.cs`, plus `ScreenPermissions.AccountingExpenses` in `Authentication/ScreenPermissions.cs`.
- **Infrastructure (`ClothingStoreERP.Infrastructure`)**:
  - `AccountingSeedProvisioner.cs`: adds default accounts `5310`–`5360` under `5300`.
  - `Persistence/Configurations/Expenses/`: `ExpenseModelConstants.cs`, `ExpenseConfiguration.cs`.
  - `ApplicationDbContext.cs`: `DbSet<Expense>`.
  - `Expenses/ExpenseStore.cs`: transactional creation/voiding with `IAccountingPostingEngine`, filtered search & summary aggregation, idempotent initial category seeding when `5300` has no children.
  - `Dashboard/DashboardStore.cs`: period expenses summary and recent expense activity.
  - `DependencyInjection.cs`: DI registration for `IExpenseStore` and `IExpenseUseCases`.
  - EF Core migration `AddExpenses`.
- **Web (`ClothingStoreERP.Web`)**:
  - `Models/ExpensesViewModels.cs`
  - `Controllers/ExpensesController.cs` (`[Authorize]`, `[HasScreenPermission(ScreenPermissions.AccountingExpenses)]`)
  - `Views/Expenses/` (`Index`, `Create`, `Details`, `_ExpensesAlerts`, `_ViewImports`)
  - `Navigation/SidebarNavigation.cs` & `Views/Shared/_AppSidebar.cshtml`
  - `Localization/JournalDescriptionLocalizer.cs`
  - `Views/Home/Index.cshtml` (Expenses KPI card + Recent Activity link + Operating Expenses link)
  - `Resources/SharedResource.resx` & `SharedResource.ar-EG.resx` (1:1 parity)
- **Tests (`tests/ClothingStoreERP.UnitTests`)**:
  - `Expenses/ExpenseDomainTests.cs`
  - `Expenses/ExpenseUseCasesTests.cs`
  - Update `Layout/SidebarNavigationTests.cs`
  - Verify `SharedResourceTests`, `ScreenPermissionsTests`, `DashboardCalculationsTests`, and full build + tests.
