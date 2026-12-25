using System.Globalization;
using System.Security.Claims;
using System.Text;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Navigation;

public sealed record SidebarNavigationItem(
    string LabelResourceKey,
    string Controller,
    string Action,
    bool IsActive,
    string? SectionLabelResourceKey = null);

public sealed record SidebarNavigationGroup(
    string Key,
    string LabelResourceKey,
    string IconName,
    IReadOnlyList<SidebarNavigationItem> Items,
    bool IsCurrent,
    bool IsCollapsible = true);

public sealed record SidebarSearchResult(
    SidebarNavigationGroup Group,
    SidebarNavigationItem Item,
    string Label,
    string GroupLabel,
    string? SectionLabel);

public static class SidebarNavigation
{
    private const string AdminRole = "Admin";

    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo ArabicCulture = CultureInfo.GetCultureInfo("ar-EG");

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
        "EditSupplier",
        "SupplierDetails",
        "SettleSupplierCredit",
        "RecordSupplierRefund"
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
        "Index",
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

    private static readonly string[] AccountingReconciliationActions =
    [
        "Reconciliation"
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

    private static readonly string[] ReportsSalesActions =
    [
        "Index",
        "SalesReport"
    ];

    private static readonly string[] ReportsInventoryActions =
    [
        "InventoryReport"
    ];

    private static readonly string[] ReportsPartyBalancesActions =
    [
        "PartyBalances"
    ];

    private static readonly string[] UserManagementActions =
    [
        "Index",
        "Create",
        "ResetPassword"
    ];

    /// <summary>
    /// Builds the authorized navigation hierarchy ordered by real retail ERP daily workflows:
    /// Home (direct) -> Sales &amp; POS -> Inventory -> Purchasing -> Product Catalog -> Accounting.
    /// </summary>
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
            new(
                Key: "main",
                LabelResourceKey: "Navigation_MainGroup",
                IconName: "home",
                Items: [homeItem],
                IsCurrent: homeItem.IsActive,
                IsCollapsible: false)
        };

        if (user.IsInRole(AdminRole))
        {
            // 1. Sales & POS — highest-frequency front-desk retail operations
            var salesItems = new List<SidebarNavigationItem>
            {
                new(
                    "Sales_PosTitle",
                    "Sales",
                    "Pos",
                    IsSalesAction(controllerName, actionName, SalesPosActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Sales_InvoicesTitle",
                    "Sales",
                    "Invoices",
                    IsSalesAction(controllerName, actionName, SalesInvoiceActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Sales_ReturnsTitle",
                    "Sales",
                    "Returns",
                    IsSalesAction(controllerName, actionName, SalesReturnActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Sales_PaymentsTitle",
                    "Sales",
                    "Payments",
                    IsSalesAction(controllerName, actionName, SalesPaymentActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Sales_CustomersTitle",
                    "Sales",
                    "Customers",
                    IsSalesAction(controllerName, actionName, SalesCustomerActions),
                    SectionLabelResourceKey: "Sidebar_Section_MasterData")
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "sales",
                LabelResourceKey: "Sales_Title",
                IconName: "module-sales",
                Items: salesItems,
                IsCurrent: salesItems.Any(item => item.IsActive)));

            // 2. Inventory — daily stock checks, movements, stocktakes, and opening balances
            var inventoryItems = new List<SidebarNavigationItem>
            {
                new(
                    "Inventory_BalancesTitle",
                    "Inventory",
                    "Index",
                    IsInventoryAction(controllerName, actionName, InventoryBalanceActions),
                    SectionLabelResourceKey: "Sidebar_Section_Operations"),
                new(
                    "Inventory_MovementsTitle",
                    "Inventory",
                    "Movements",
                    IsInventoryAction(controllerName, actionName, InventoryMovementActions),
                    SectionLabelResourceKey: "Sidebar_Section_Operations"),
                new(
                    "Inventory_StocktakesTitle",
                    "Inventory",
                    "Stocktakes",
                    IsInventoryAction(controllerName, actionName, InventoryStocktakeActions),
                    SectionLabelResourceKey: "Sidebar_Section_Operations"),
                new(
                    "Inventory_OpeningBalancesTitle",
                    "Inventory",
                    "OpeningBalances",
                    IsInventoryAction(controllerName, actionName, InventoryOpeningBalanceActions),
                    SectionLabelResourceKey: "Sidebar_Section_Setup")
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "inventory",
                LabelResourceKey: "Inventory_Title",
                IconName: "module-inventory",
                Items: inventoryItems,
                IsCurrent: inventoryItems.Any(item => item.IsActive)));

            // 3. Purchasing — stock replenishment cycle, returns, payments, and suppliers
            var purchasingItems = new List<SidebarNavigationItem>
            {
                new(
                    "Purchasing_InvoicesTitle",
                    "Purchasing",
                    "Invoices",
                    IsPurchasingAction(controllerName, actionName, PurchasingInvoiceActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Purchasing_ReturnsTitle",
                    "Purchasing",
                    "Returns",
                    IsPurchasingAction(controllerName, actionName, PurchasingReturnActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Purchasing_PaymentsTitle",
                    "Purchasing",
                    "Payments",
                    IsPurchasingAction(controllerName, actionName, PurchasingPaymentActions),
                    SectionLabelResourceKey: "Sidebar_Section_Transactions"),
                new(
                    "Purchasing_SuppliersTitle",
                    "Purchasing",
                    "Suppliers",
                    IsPurchasingAction(controllerName, actionName, PurchasingSupplierActions),
                    SectionLabelResourceKey: "Sidebar_Section_MasterData")
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "purchasing",
                LabelResourceKey: "Purchasing_Title",
                IconName: "module-purchasing",
                Items: purchasingItems,
                IsCurrent: purchasingItems.Any(item => item.IsActive)));

            // 4. Product Catalog — master data foundation for products, categories, and brands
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
                Key: "catalog",
                LabelResourceKey: "Catalog_Title",
                IconName: "module-catalog",
                Items: catalogItems,
                IsCurrent: catalogItems.Any(item => item.IsActive)));

            // 5. Accounting — daily journal entries and setup/governance
            var accountingItems = new List<SidebarNavigationItem>
            {
                new(
                    "Accounting_JournalEntriesTitle",
                    "Accounting",
                    "JournalEntries",
                    IsAccountingAction(controllerName, actionName, AccountingJournalActions),
                    SectionLabelResourceKey: "Sidebar_Section_Operations"),
                new(
                    "Accounting_AccountsTitle",
                    "Accounting",
                    "Accounts",
                    IsAccountingAction(controllerName, actionName, AccountingAccountActions),
                    SectionLabelResourceKey: "Sidebar_Section_Setup"),
                new(
                    "Accounting_OpeningBalancesTitle",
                    "Accounting",
                    "OpeningBalances",
                    IsAccountingAction(controllerName, actionName, AccountingOpeningBalanceActions),
                    SectionLabelResourceKey: "Sidebar_Section_Setup"),
                new(
                    "Accounting_PeriodsTitle",
                    "Accounting",
                    "Periods",
                    IsAccountingAction(controllerName, actionName, AccountingPeriodActions),
                    SectionLabelResourceKey: "Sidebar_Section_Setup")
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "accounting",
                LabelResourceKey: "Accounting_Title",
                IconName: "module-accounting",
                Items: accountingItems,
                IsCurrent: accountingItems.Any(item => item.IsActive)));

            // 6. Reports — centralized operational, financial, and accounting reports
            var reportItems = new List<SidebarNavigationItem>
            {
                new(
                    "Reports_SalesTitle",
                    "Reports",
                    "SalesReport",
                    IsReportsAction(controllerName, actionName, ReportsSalesActions),
                    SectionLabelResourceKey: "Sidebar_Section_OperationalReports"),
                new(
                    "Reports_InventoryTitle",
                    "Reports",
                    "InventoryReport",
                    IsReportsAction(controllerName, actionName, ReportsInventoryActions),
                    SectionLabelResourceKey: "Sidebar_Section_OperationalReports"),
                new(
                    "Reports_PartyBalancesTitle",
                    "Reports",
                    "PartyBalances",
                    IsReportsAction(controllerName, actionName, ReportsPartyBalancesActions),
                    SectionLabelResourceKey: "Sidebar_Section_OperationalReports"),
                new(
                    "Accounting_IncomeStatementTitle",
                    "Accounting",
                    "IncomeStatement",
                    IsAccountingAction(controllerName, actionName, AccountingIncomeStatementActions),
                    SectionLabelResourceKey: "Sidebar_Section_FinancialReports"),
                new(
                    "Accounting_BalanceSheetTitle",
                    "Accounting",
                    "BalanceSheet",
                    IsAccountingAction(controllerName, actionName, AccountingBalanceSheetActions),
                    SectionLabelResourceKey: "Sidebar_Section_FinancialReports"),
                new(
                    "Accounting_CashFlowTitle",
                    "Accounting",
                    "CashFlowStatement",
                    IsAccountingAction(controllerName, actionName, AccountingCashFlowActions),
                    SectionLabelResourceKey: "Sidebar_Section_FinancialReports"),
                new(
                    "Accounting_TrialBalanceTitle",
                    "Accounting",
                    "TrialBalance",
                    IsAccountingAction(controllerName, actionName, AccountingTrialBalanceActions),
                    SectionLabelResourceKey: "Sidebar_Section_AccountingReports"),
                new(
                    "Accounting_AccountLedgerTitle",
                    "Accounting",
                    "AccountLedger",
                    IsAccountingAction(controllerName, actionName, AccountingLedgerActions),
                    SectionLabelResourceKey: "Sidebar_Section_AccountingReports"),
                new(
                    "Accounting_ReconciliationTitle",
                    "Accounting",
                    "Reconciliation",
                    IsAccountingAction(controllerName, actionName, AccountingReconciliationActions),
                    SectionLabelResourceKey: "Sidebar_Section_AccountingReports")
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "reports",
                LabelResourceKey: "Reports_Title",
                IconName: "module-reports",
                Items: reportItems,
                IsCurrent: reportItems.Any(item => item.IsActive)));

            // 7. Administration — Admin-only user management
            var adminItems = new List<SidebarNavigationItem>
            {
                new(
                    "Navigation_Users",
                    "Users",
                    "Index",
                    string.Equals(controllerName, "Users", StringComparison.OrdinalIgnoreCase)
                        && UserManagementActions.Contains(actionName, StringComparer.OrdinalIgnoreCase))
            };

            groups.Add(new SidebarNavigationGroup(
                Key: "administration",
                LabelResourceKey: "Navigation_AdministrationGroup",
                IconName: "module-administration",
                Items: adminItems,
                IsCurrent: adminItems.Any(item => item.IsActive)));
        }

        var userGuideItem = new SidebarNavigationItem(
            "Navigation_UserGuide",
            "Home",
            "UserGuide",
            IsAction(controllerName, actionName, "Home", "UserGuide"));

        groups.Add(new SidebarNavigationGroup(
            Key: "help",
            LabelResourceKey: "Navigation_HelpGroup",
            IconName: "user-guide",
            Items: [userGuideItem],
            IsCurrent: userGuideItem.IsActive,
            IsCollapsible: false));

        return groups;
    }

    /// <summary>
    /// Searches only the navigation items authorized for <paramref name="user"/> across both English and Arabic labels.
    /// </summary>
    public static IReadOnlyList<SidebarSearchResult> Search(
        ClaimsPrincipal? user,
        string? query,
        CultureInfo? displayCulture = null)
    {
        var normalizedQuery = NormalizeSearchText(query);
        if (string.IsNullOrEmpty(normalizedQuery))
        {
            return [];
        }

        var culture = displayCulture ?? CultureInfo.CurrentUICulture;
        var tokens = normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var groups = Build(user, null, null);
        var rankedResults = new List<(int Rank, SidebarSearchResult Result)>();

        foreach (var group in groups)
        {
            var groupEn = SharedResource.GetLocalizedString(group.LabelResourceKey, EnglishCulture);
            var groupAr = SharedResource.GetLocalizedString(group.LabelResourceKey, ArabicCulture);
            var groupDisplay = SharedResource.GetLocalizedString(group.LabelResourceKey, culture);

            foreach (var item in group.Items)
            {
                var itemEn = SharedResource.GetLocalizedString(item.LabelResourceKey, EnglishCulture);
                var itemAr = SharedResource.GetLocalizedString(item.LabelResourceKey, ArabicCulture);
                var itemDisplay = SharedResource.GetLocalizedString(item.LabelResourceKey, culture);

                var sectionEn = item.SectionLabelResourceKey is null
                    ? string.Empty
                    : SharedResource.GetLocalizedString(item.SectionLabelResourceKey, EnglishCulture);
                var sectionAr = item.SectionLabelResourceKey is null
                    ? string.Empty
                    : SharedResource.GetLocalizedString(item.SectionLabelResourceKey, ArabicCulture);
                var sectionDisplay = item.SectionLabelResourceKey is null
                    ? null
                    : SharedResource.GetLocalizedString(item.SectionLabelResourceKey, culture);

                var normItemEn = NormalizeSearchText(itemEn);
                var normItemAr = NormalizeSearchText(itemAr);
                var normItemDisplay = NormalizeSearchText(itemDisplay);
                var haystack = NormalizeSearchText(
                    $"{itemEn} {itemAr} {groupEn} {groupAr} {sectionEn} {sectionAr}");

                if (!tokens.All(token => haystack.Contains(token, StringComparison.Ordinal)))
                {
                    continue;
                }

                var rank = normItemDisplay == normalizedQuery || normItemEn == normalizedQuery || normItemAr == normalizedQuery
                    ? 0
                    : normItemDisplay.StartsWith(normalizedQuery, StringComparison.Ordinal)
                      || normItemEn.StartsWith(normalizedQuery, StringComparison.Ordinal)
                      || normItemAr.StartsWith(normalizedQuery, StringComparison.Ordinal)
                        ? 1
                        : tokens.All(token => normItemEn.Contains(token, StringComparison.Ordinal))
                          || tokens.All(token => normItemAr.Contains(token, StringComparison.Ordinal))
                            ? 2
                            : 3;

                rankedResults.Add((rank, new SidebarSearchResult(
                    group,
                    item,
                    itemDisplay,
                    groupDisplay,
                    sectionDisplay)));
            }
        }

        return rankedResults
            .OrderBy(entry => entry.Rank)
            .Select(entry => entry.Result)
            .ToList();
    }

    /// <summary>
    /// Normalizes English (case-insensitive) and Arabic text (diacritics, tatweel, Alef/Ya/Ta-Marbuta variants)
    /// for forgiving navigation search matching.
    /// </summary>
    public static string NormalizeSearchText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        var previousWasSpace = true;

        foreach (var ch in value)
        {
            // Skip Arabic diacritics (harakat/tashkeel), superscript alef, and tatweel
            if ((ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670' || ch == '\u0640')
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!previousWasSpace)
                {
                    builder.Append(' ');
                    previousWasSpace = true;
                }
                continue;
            }

            var normalized = ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                'ة' => 'ه',
                'ؤ' => 'و',
                'ئ' => 'ي',
                _ => char.ToLowerInvariant(ch)
            };

            builder.Append(normalized);
            previousWasSpace = false;
        }

        if (builder.Length > 0 && builder[^1] == ' ')
        {
            builder.Length--;
        }

        return builder.ToString();
    }

    public static string GetIconName(SidebarNavigationItem item)
    {
        return (item.Controller, item.Action) switch
        {
            ("Home", "Index") => "home",
            ("Home", "UserGuide") => "user-guide",
            ("Sales", "Pos") => "sales-pos",
            ("Sales", "Invoices") => "sales-invoices",
            ("Sales", "Returns") => "sales-returns",
            ("Sales", "Payments") => "sales-payments",
            ("Sales", "Customers") => "sales-customers",
            ("Inventory", "Index") => "inventory-balances",
            ("Inventory", "Movements") => "inventory-movements",
            ("Inventory", "Stocktakes") => "inventory-stocktakes",
            ("Inventory", "OpeningBalances") => "inventory-opening",
            ("Purchasing", "Invoices") => "purchasing-invoices",
            ("Purchasing", "Returns") => "purchasing-returns",
            ("Purchasing", "Payments") => "purchasing-payments",
            ("Purchasing", "Suppliers") => "purchasing-suppliers",
            ("Catalog", "Index") => "products",
            ("Catalog", "Categories") => "categories",
            ("Catalog", "Brands") => "brands",
            ("Accounting", "JournalEntries") => "accounting-journals",
            ("Accounting", "AccountLedger") => "accounting-ledger",
            ("Accounting", "TrialBalance") => "accounting-trial-balance",
            ("Accounting", "Reconciliation") => "accounting-reconciliation",
            ("Accounting", "IncomeStatement") => "accounting-income-statement",
            ("Accounting", "BalanceSheet") => "accounting-balance-sheet",
            ("Accounting", "CashFlowStatement") => "accounting-cash-flow",
            ("Reports", "SalesReport") => "reports-sales",
            ("Reports", "InventoryReport") => "reports-inventory",
            ("Reports", "PartyBalances") => "reports-balances",
            ("Accounting", "Accounts") => "accounting-accounts",
            ("Accounting", "OpeningBalances") => "accounting-opening",
            ("Accounting", "Periods") => "accounting-periods",
            ("Users", "Index") => "admin-users",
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

    private static bool IsReportsAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Reports", StringComparison.OrdinalIgnoreCase)
            && allowedActions.Contains(action, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsAction(string controller, string action, string expectedController, string expectedAction)
    {
        return string.Equals(controller, expectedController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(action, expectedAction, StringComparison.OrdinalIgnoreCase);
    }
}
