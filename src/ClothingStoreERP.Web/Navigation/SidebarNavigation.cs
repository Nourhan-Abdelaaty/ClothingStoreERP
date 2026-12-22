using System.Security.Claims;

namespace ClothingStoreERP.Web.Navigation;

public sealed record SidebarNavigationItem(
    string LabelResourceKey,
    string Controller,
    string Action,
    bool IsActive);

public sealed record SidebarNavigationGroup(
    string LabelResourceKey,
    IReadOnlyList<SidebarNavigationItem> Items,
    bool IsCurrent);

public static class SidebarNavigation
{
    private const string AdminRole = "Admin";

    private static readonly string[] ProductActions =
    [
        "Index",
        "Details",
        "CreateProduct",
        "EditProduct",
        "AddVariant",
        "EditVariant"
    ];

    private static readonly string[] CategoryActions =
    [
        "Categories",
        "CreateCategory",
        "EditCategory"
    ];

    private static readonly string[] BrandActions =
    [
        "Brands",
        "CreateBrand",
        "EditBrand"
    ];

    private static readonly string[] InventoryBalanceActions =
    [
        "Index",
        "Product",
        "Adjust"
    ];

    private static readonly string[] InventoryMovementActions =
    [
        "Movements"
    ];

    private static readonly string[] InventoryOpeningBalanceActions =
    [
        "OpeningBalances",
        "CreateOpeningBalance",
        "OpeningBalanceDetails"
    ];

    private static readonly string[] InventoryStocktakeActions =
    [
        "Stocktakes",
        "CreateStocktake",
        "StocktakeDetails"
    ];

    private static readonly string[] PurchasingSupplierActions =
    [
        "Suppliers",
        "CreateSupplier",
        "EditSupplier"
    ];

    private static readonly string[] PurchasingInvoiceActions =
    [
        "Invoices",
        "CreateInvoice",
        "EditInvoice",
        "InvoiceDetails"
    ];

    private static readonly string[] PurchasingPaymentActions =
    [
        "Payments",
        "CreatePayment"
    ];

    private static readonly string[] PurchasingReturnActions =
    [
        "Returns",
        "CreateReturn",
        "EditReturn",
        "ReturnDetails"
    ];

    private static readonly string[] SalesPosActions =
    [
        "Pos"
    ];

    private static readonly string[] SalesInvoiceActions =
    [
        "Invoices",
        "CreateInvoice",
        "EditInvoice",
        "InvoiceDetails"
    ];

    private static readonly string[] SalesCustomerActions =
    [
        "Customers",
        "CreateCustomer",
        "EditCustomer",
        "CustomerDetails",
        "CustomerStatement"
    ];

    private static readonly string[] SalesPaymentActions =
    [
        "Payments",
        "CreatePayment"
    ];

    private static readonly string[] SalesReturnActions =
    [
        "Returns",
        "CreateReturn",
        "ReturnDetails"
    ];

    private static readonly string[] AccountingAccountActions =
    [
        "Accounts",
        "CreateAccount",
        "EditAccount"
    ];

    private static readonly string[] AccountingJournalActions =
    [
        "JournalEntries",
        "CreateJournalEntry",
        "EditJournalEntry",
        "JournalEntryDetails"
    ];

    private static readonly string[] AccountingLedgerActions =
    [
        "AccountLedger"
    ];

    private static readonly string[] AccountingTrialBalanceActions =
    [
        "TrialBalance"
    ];

    private static readonly string[] AccountingPeriodActions =
    [
        "Periods"
    ];

    private static readonly string[] AccountingOpeningBalanceActions =
    [
        "OpeningBalances"
    ];

    private static readonly string[] AccountingIncomeStatementActions =
    [
        "IncomeStatement"
    ];

    private static readonly string[] AccountingBalanceSheetActions =
    [
        "BalanceSheet"
    ];

    private static readonly string[] AccountingCashFlowActions =
    [
        "CashFlowStatement"
    ];

    private static readonly string[] AccountingPurchaseDiscountReportActions =
    [
        "PurchaseDiscountReport"
    ];

    public static IReadOnlyList<SidebarNavigationGroup> Build(
        ClaimsPrincipal? user,
        string? controller,
        string? action)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        var controllerName = controller ?? string.Empty;
        var actionName = action ?? string.Empty;

        var homeItem = new SidebarNavigationItem(
            "Navigation_Home",
            "Home",
            "Index",
            IsAction(controllerName, actionName, "Home", "Index"));

        var groups = new List<SidebarNavigationGroup>
        {
            new("Navigation_MainGroup", [homeItem], homeItem.IsActive)
        };

        if (user.IsInRole(AdminRole))
        {
            var catalogItems = new List<SidebarNavigationItem>
            {
                new(
                    "Navigation_Catalog",
                    "Catalog",
                    "Index",
                    IsCatalogProductAction(controllerName, actionName)),
                new(
                    "Catalog_CategoriesTitle",
                    "Catalog",
                    "Categories",
                    IsCatalogAction(controllerName, actionName, CategoryActions)),
                new(
                    "Catalog_BrandsTitle",
                    "Catalog",
                    "Brands",
                    IsCatalogAction(controllerName, actionName, BrandActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Catalog_Title",
                catalogItems,
                catalogItems.Any(item => item.IsActive)));

            var inventoryItems = new List<SidebarNavigationItem>
            {
                new(
                    "Inventory_BalancesTitle",
                    "Inventory",
                    "Index",
                    IsInventoryAction(controllerName, actionName, InventoryBalanceActions)),
                new(
                    "Inventory_MovementsTitle",
                    "Inventory",
                    "Movements",
                    IsInventoryAction(controllerName, actionName, InventoryMovementActions)),
                new(
                    "Inventory_OpeningBalancesTitle",
                    "Inventory",
                    "OpeningBalances",
                    IsInventoryAction(controllerName, actionName, InventoryOpeningBalanceActions)),
                new(
                    "Inventory_StocktakesTitle",
                    "Inventory",
                    "Stocktakes",
                    IsInventoryAction(controllerName, actionName, InventoryStocktakeActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Inventory_Title",
                inventoryItems,
                inventoryItems.Any(item => item.IsActive)));

            var purchasingItems = new List<SidebarNavigationItem>
            {
                new(
                    "Purchasing_SuppliersTitle",
                    "Purchasing",
                    "Suppliers",
                    IsPurchasingAction(controllerName, actionName, PurchasingSupplierActions)),
                new(
                    "Purchasing_InvoicesTitle",
                    "Purchasing",
                    "Invoices",
                    IsPurchasingAction(controllerName, actionName, PurchasingInvoiceActions)),
                new(
                    "Purchasing_PaymentsTitle",
                    "Purchasing",
                    "Payments",
                    IsPurchasingAction(controllerName, actionName, PurchasingPaymentActions)),
                new(
                    "Purchasing_ReturnsTitle",
                    "Purchasing",
                    "Returns",
                    IsPurchasingAction(controllerName, actionName, PurchasingReturnActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Purchasing_Title",
                purchasingItems,
                purchasingItems.Any(item => item.IsActive)));

            var salesItems = new List<SidebarNavigationItem>
            {
                new(
                    "Sales_PosTitle",
                    "Sales",
                    "Pos",
                    IsSalesAction(controllerName, actionName, SalesPosActions)),
                new(
                    "Sales_InvoicesTitle",
                    "Sales",
                    "Invoices",
                    IsSalesAction(controllerName, actionName, SalesInvoiceActions)),
                new(
                    "Sales_CustomersTitle",
                    "Sales",
                    "Customers",
                    IsSalesAction(controllerName, actionName, SalesCustomerActions)),
                new(
                    "Sales_PaymentsTitle",
                    "Sales",
                    "Payments",
                    IsSalesAction(controllerName, actionName, SalesPaymentActions)),
                new(
                    "Sales_ReturnsTitle",
                    "Sales",
                    "Returns",
                    IsSalesAction(controllerName, actionName, SalesReturnActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Sales_Title",
                salesItems,
                salesItems.Any(item => item.IsActive)));

            var accountingItems = new List<SidebarNavigationItem>
            {
                new(
                    "Accounting_AccountsTitle",
                    "Accounting",
                    "Accounts",
                    IsAccountingAction(controllerName, actionName, AccountingAccountActions)),
                new(
                    "Accounting_JournalEntriesTitle",
                    "Accounting",
                    "JournalEntries",
                    IsAccountingAction(controllerName, actionName, AccountingJournalActions)),
                new(
                    "Accounting_AccountLedgerTitle",
                    "Accounting",
                    "AccountLedger",
                    IsAccountingAction(controllerName, actionName, AccountingLedgerActions)),
                new(
                    "Accounting_TrialBalanceTitle",
                    "Accounting",
                    "TrialBalance",
                    IsAccountingAction(controllerName, actionName, AccountingTrialBalanceActions)),
                new(
                    "Accounting_PeriodsTitle",
                    "Accounting",
                    "Periods",
                    IsAccountingAction(controllerName, actionName, AccountingPeriodActions)),
                new(
                    "Accounting_OpeningBalancesTitle",
                    "Accounting",
                    "OpeningBalances",
                    IsAccountingAction(controllerName, actionName, AccountingOpeningBalanceActions)),
                new(
                    "Accounting_IncomeStatementTitle",
                    "Accounting",
                    "IncomeStatement",
                    IsAccountingAction(controllerName, actionName, AccountingIncomeStatementActions)),
                new(
                    "Accounting_BalanceSheetTitle",
                    "Accounting",
                    "BalanceSheet",
                    IsAccountingAction(controllerName, actionName, AccountingBalanceSheetActions)),
                new(
                    "Accounting_CashFlowTitle",
                    "Accounting",
                    "CashFlowStatement",
                    IsAccountingAction(controllerName, actionName, AccountingCashFlowActions)),
                new(
                    "Accounting_PurchaseDiscountReportTitle",
                    "Accounting",
                    "PurchaseDiscountReport",
                    IsAccountingAction(controllerName, actionName, AccountingPurchaseDiscountReportActions))
            };

            groups.Add(new SidebarNavigationGroup(
                "Accounting_Title",
                accountingItems,
                accountingItems.Any(item => item.IsActive)));
        }

        return groups;
    }

    public static string GetIconName(SidebarNavigationItem item)
    {
        return (item.Controller, item.Action) switch
        {
            ("Home", "Index") => "home",
            ("Catalog", "Index") => "products",
            ("Catalog", "Categories") => "categories",
            ("Catalog", "Brands") => "brands",
            ("Inventory", "Index") => "inventory-balances",
            ("Inventory", "Movements") => "inventory-movements",
            ("Inventory", "OpeningBalances") => "inventory-opening",
            ("Inventory", "Stocktakes") => "inventory-stocktakes",
            ("Purchasing", "Suppliers") => "purchasing-suppliers",
            ("Purchasing", "Invoices") => "purchasing-invoices",
            ("Purchasing", "Payments") => "purchasing-payments",
            ("Purchasing", "Returns") => "purchasing-returns",
            ("Sales", "Pos") => "sales-pos",
            ("Sales", "Invoices") => "purchasing-invoices",
            ("Sales", "Customers") => "purchasing-suppliers",
            ("Sales", "Payments") => "purchasing-payments",
            ("Sales", "Returns") => "purchasing-returns",
            ("Accounting", "Accounts") => "accounting-accounts",
            ("Accounting", "JournalEntries") => "accounting-journals",
            ("Accounting", "AccountLedger") => "accounting-ledger",
            ("Accounting", "TrialBalance") => "accounting-trial-balance",
            ("Accounting", "Periods") => "accounting-periods",
            ("Accounting", "OpeningBalances") => "accounting-opening",
            ("Accounting", "IncomeStatement") => "accounting-income-statement",
            ("Accounting", "BalanceSheet") => "accounting-balance-sheet",
            ("Accounting", "CashFlowStatement") => "accounting-cash-flow",
            ("Accounting", "PurchaseDiscountReport") => "accounting-purchase-discounts",
            _ => "dot"
        };
    }

    private static bool IsCatalogProductAction(string controller, string action)
    {
        return IsCatalogAction(controller, action, ProductActions);
    }

    private static bool IsCatalogAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Catalog", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsInventoryAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Inventory", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsPurchasingAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Purchasing", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSalesAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Sales", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsAccountingAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Accounting", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsAction(string controller, string action, string expectedController, string expectedAction)
    {
        return string.Equals(controller, expectedController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(action, expectedAction, StringComparison.OrdinalIgnoreCase);
    }
}
