namespace ClothingStoreERP.Application.Authentication;

public static class ScreenPermissions
{
    public const string ClaimType = "screen_permission";
    public const string AdminRoleName = "Admin";

    // Home / Dashboard
    public const string HomeDashboard = "screen.home.dashboard";

    // Sales & POS
    public const string SalesPos = "screen.sales.pos";
    public const string SalesInvoices = "screen.sales.invoices";
    public const string SalesReturns = "screen.sales.returns";
    public const string SalesPayments = "screen.sales.payments";
    public const string SalesCustomers = "screen.sales.customers";

    // Inventory
    public const string InventoryBalances = "screen.inventory.balances";
    public const string InventoryMovements = "screen.inventory.movements";
    public const string InventoryStocktakes = "screen.inventory.stocktakes";
    public const string InventoryOpeningBalances = "screen.inventory.opening_balances";
    public const string InventoryTransfers = "screen.inventory.transfers";
    public const string InventoryWarehouses = "screen.inventory.warehouses";

    // Purchasing
    public const string PurchasingInvoices = "screen.purchasing.invoices";
    public const string PurchasingReturns = "screen.purchasing.returns";
    public const string PurchasingPayments = "screen.purchasing.payments";
    public const string PurchasingSuppliers = "screen.purchasing.suppliers";

    // Catalog
    public const string CatalogProducts = "screen.catalog.products";
    public const string CatalogCategories = "screen.catalog.categories";
    public const string CatalogBrands = "screen.catalog.brands";
    public const string CatalogUnits = "screen.catalog.units";

    // Accounting
    public const string AccountingExpenses = "screen.accounting.expenses";
    public const string AccountingJournals = "screen.accounting.journals";
    public const string AccountingAccounts = "screen.accounting.accounts";
    public const string AccountingOpeningBalances = "screen.accounting.opening_balances";
    public const string AccountingPeriods = "screen.accounting.periods";

    // Reports
    public const string ReportsSales = "screen.reports.sales";
    public const string ReportsInventory = "screen.reports.inventory";
    public const string ReportsPartyBalances = "screen.reports.party_balances";
    public const string ReportsIncomeStatement = "screen.reports.income_statement";
    public const string ReportsBalanceSheet = "screen.reports.balance_sheet";
    public const string ReportsCashFlow = "screen.reports.cash_flow";
    public const string ReportsTrialBalance = "screen.reports.trial_balance";
    public const string ReportsAccountLedger = "screen.reports.account_ledger";
    public const string ReportsReconciliation = "screen.reports.reconciliation";

    // Administration
    public const string AdminUsers = "screen.admin.users";
    public const string AdminRoles = "screen.admin.roles";
    public const string AdminBackups = "screen.admin.backups";
    public const string AdminSystemSetup = "screen.admin.system_setup";
}

public sealed record ScreenDefinition(
    string Key,
    string GroupKey,
    string LabelResourceKey);

public sealed record ScreenGroupDefinition(
    string Key,
    string LabelResourceKey,
    IReadOnlyList<ScreenDefinition> Screens);

public static class ScreenPermissionCatalog
{
    public static IReadOnlyList<ScreenGroupDefinition> Groups { get; } =
    [
        new("main", "Navigation_MainGroup",
        [
            new(ScreenPermissions.HomeDashboard, "main", "Navigation_Home")
        ]),
        new("sales", "Sales_Title",
        [
            new(ScreenPermissions.SalesPos, "sales", "Sales_PosTitle"),
            new(ScreenPermissions.SalesInvoices, "sales", "Sales_InvoicesTitle"),
            new(ScreenPermissions.SalesReturns, "sales", "Sales_ReturnsTitle"),
            new(ScreenPermissions.SalesPayments, "sales", "Sales_PaymentsTitle"),
            new(ScreenPermissions.SalesCustomers, "sales", "Sales_CustomersTitle")
        ]),
        new("inventory", "Inventory_Title",
        [
            new(ScreenPermissions.InventoryBalances, "inventory", "Inventory_BalancesTitle"),
            new(ScreenPermissions.InventoryMovements, "inventory", "Inventory_MovementsTitle"),
            new(ScreenPermissions.InventoryStocktakes, "inventory", "Inventory_StocktakesTitle"),
            new(ScreenPermissions.InventoryTransfers, "inventory", "Inventory_TransfersTitle"),
            new(ScreenPermissions.InventoryOpeningBalances, "inventory", "Inventory_OpeningBalancesTitle"),
            new(ScreenPermissions.InventoryWarehouses, "inventory", "Inventory_WarehousesTitle")
        ]),
        new("purchasing", "Purchasing_Title",
        [
            new(ScreenPermissions.PurchasingInvoices, "purchasing", "Purchasing_InvoicesTitle"),
            new(ScreenPermissions.PurchasingReturns, "purchasing", "Purchasing_ReturnsTitle"),
            new(ScreenPermissions.PurchasingPayments, "purchasing", "Purchasing_PaymentsTitle"),
            new(ScreenPermissions.PurchasingSuppliers, "purchasing", "Purchasing_SuppliersTitle")
        ]),
        new("catalog", "Catalog_Title",
        [
            new(ScreenPermissions.CatalogProducts, "catalog", "Navigation_Catalog"),
            new(ScreenPermissions.CatalogCategories, "catalog", "Catalog_CategoriesTitle"),
            new(ScreenPermissions.CatalogBrands, "catalog", "Catalog_BrandsTitle"),
            new(ScreenPermissions.CatalogUnits, "catalog", "Catalog_UnitsTitle")
        ]),
        new("accounting", "Accounting_Title",
        [
            new(ScreenPermissions.AccountingExpenses, "accounting", "Expenses_Title"),
            new(ScreenPermissions.AccountingJournals, "accounting", "Accounting_JournalEntriesTitle"),
            new(ScreenPermissions.AccountingAccounts, "accounting", "Accounting_AccountsTitle"),
            new(ScreenPermissions.AccountingOpeningBalances, "accounting", "Accounting_OpeningBalancesTitle"),
            new(ScreenPermissions.AccountingPeriods, "accounting", "Accounting_PeriodsTitle")
        ]),
        new("reports", "Reports_Title",
        [
            new(ScreenPermissions.ReportsSales, "reports", "Reports_SalesTitle"),
            new(ScreenPermissions.ReportsInventory, "reports", "Reports_InventoryTitle"),
            new(ScreenPermissions.ReportsPartyBalances, "reports", "Reports_PartyBalancesTitle"),
            new(ScreenPermissions.ReportsIncomeStatement, "reports", "Accounting_IncomeStatementTitle"),
            new(ScreenPermissions.ReportsBalanceSheet, "reports", "Accounting_BalanceSheetTitle"),
            new(ScreenPermissions.ReportsCashFlow, "reports", "Accounting_CashFlowTitle"),
            new(ScreenPermissions.ReportsTrialBalance, "reports", "Accounting_TrialBalanceTitle"),
            new(ScreenPermissions.ReportsAccountLedger, "reports", "Accounting_AccountLedgerTitle"),
            new(ScreenPermissions.ReportsReconciliation, "reports", "Accounting_ReconciliationTitle")
        ]),
        new("administration", "Navigation_AdministrationGroup",
        [
            new(ScreenPermissions.AdminUsers, "administration", "Navigation_Users"),
            new(ScreenPermissions.AdminRoles, "administration", "Navigation_Roles"),
            new(ScreenPermissions.AdminBackups, "administration", "Navigation_Backups"),
            new(ScreenPermissions.AdminSystemSetup, "administration", "Roles_Screen_SystemSetup")
        ])
    ];

    public static IReadOnlyList<string> AllKeys { get; } =
        Groups.SelectMany(group => group.Screens.Select(screen => screen.Key)).ToList();

    private static readonly HashSet<string> AllKeysSet =
        new(AllKeys, StringComparer.Ordinal);

    public static bool IsValid(string? key) =>
        !string.IsNullOrWhiteSpace(key) && AllKeysSet.Contains(key);
}
