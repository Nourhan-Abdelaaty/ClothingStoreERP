using System.Globalization;
using System.Security.Claims;
using System.Text;
using ClothingStoreERP.Application.Authentication;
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

    private static readonly string[] UnitActions =
    [
        "Units",
        "VariantUnits"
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

    private static readonly string[] InventoryWarehouseActions =
    [
        "Warehouses",
        "CreateWarehouse",
        "EditWarehouse"
    ];

    private static readonly string[] InventoryTransferActions =
    [
        "Transfers",
        "CreateTransfer",
        "TransferDetails"
    ];

    private static readonly string[] PurchasingSupplierActions =
    [
        "Suppliers",
        "CreateSupplier",
        "EditSupplier",
        "SupplierDetails",
        "SupplierStatement",
        "SupplierCreditLedger",
        "SupplierRefunds",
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
        "CreatePayment",
        "PaymentReceipt"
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

    private static readonly string[] ExpensesActions =
    [
        "Index",
        "Create",
        "Details"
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
        "Edit",
        "ResetPassword"
    ];

    private static readonly string[] RoleManagementActions =
    [
        "Index",
        "Create",
        "Edit"
    ];

    /// <summary>
    /// Builds the authorized navigation hierarchy ordered by real retail ERP daily workflows:
    /// Home (direct) -> Sales &amp; POS -> Inventory -> Purchasing -> Product Catalog -> Accounting -> Reports -> Administration.
    /// </summary>
    public static IReadOnlyList<SidebarNavigationGroup> Build(
        ClaimsPrincipal? user,
        string? controller,
        string? action)
        => Build(user, controller, action, allowedScreens: null);

    public static IReadOnlyList<SidebarNavigationGroup> Build(
        ClaimsPrincipal? user,
        string? controller,
        string? action,
        IReadOnlySet<string>? allowedScreens)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        bool CanAccess(string screenKey)
        {
            if (user.IsInRole(AdminRole))
            {
                return true;
            }

            return allowedScreens is not null && allowedScreens.Contains(screenKey);
        }

        void AddIfAny(List<SidebarNavigationGroup> target, string key, string labelKey, string iconName, List<SidebarNavigationItem> items)
        {
            if (items.Count > 0)
            {
                target.Add(new SidebarNavigationGroup(
                    Key: key,
                    LabelResourceKey: labelKey,
                    IconName: iconName,
                    Items: items,
                    IsCurrent: items.Any(item => item.IsActive)));
            }
        }

        var controllerName = controller ?? string.Empty;
        var actionName = action ?? string.Empty;

        var groups = new List<SidebarNavigationGroup>();

        if (CanAccess(ScreenPermissions.HomeDashboard))
        {
            var homeItem = new SidebarNavigationItem(
                "Navigation_Home",
                "Home",
                "Index",
                IsAction(controllerName, actionName, "Home", "Index"));

            groups.Add(new SidebarNavigationGroup(
                Key: "main",
                LabelResourceKey: "Navigation_MainGroup",
                IconName: "home",
                Items: [homeItem],
                IsCurrent: homeItem.IsActive,
                IsCollapsible: false));
        }

        // 1. Sales & POS
        var salesItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.SalesPos))
            salesItems.Add(new("Sales_PosTitle", "Sales", "Pos", IsSalesAction(controllerName, actionName, SalesPosActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.SalesInvoices))
            salesItems.Add(new("Sales_InvoicesTitle", "Sales", "Invoices", IsSalesAction(controllerName, actionName, SalesInvoiceActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.SalesReturns))
            salesItems.Add(new("Sales_ReturnsTitle", "Sales", "Returns", IsSalesAction(controllerName, actionName, SalesReturnActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.SalesPayments))
            salesItems.Add(new("Sales_PaymentsTitle", "Sales", "Payments", IsSalesAction(controllerName, actionName, SalesPaymentActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.SalesCustomers))
            salesItems.Add(new("Sales_CustomersTitle", "Sales", "Customers", IsSalesAction(controllerName, actionName, SalesCustomerActions), "Sidebar_Section_MasterData"));
        AddIfAny(groups, "sales", "Sales_Title", "module-sales", salesItems);

        // 2. Inventory
        var inventoryItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.InventoryBalances))
            inventoryItems.Add(new("Inventory_BalancesTitle", "Inventory", "Index", IsInventoryAction(controllerName, actionName, InventoryBalanceActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.InventoryMovements))
            inventoryItems.Add(new("Inventory_MovementsTitle", "Inventory", "Movements", IsInventoryAction(controllerName, actionName, InventoryMovementActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.InventoryStocktakes))
            inventoryItems.Add(new("Inventory_StocktakesTitle", "Inventory", "Stocktakes", IsInventoryAction(controllerName, actionName, InventoryStocktakeActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.InventoryTransfers))
            inventoryItems.Add(new("Inventory_TransfersTitle", "Inventory", "Transfers", IsInventoryAction(controllerName, actionName, InventoryTransferActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.InventoryOpeningBalances))
            inventoryItems.Add(new("Inventory_OpeningBalancesTitle", "Inventory", "OpeningBalances", IsInventoryAction(controllerName, actionName, InventoryOpeningBalanceActions), "Sidebar_Section_Setup"));
        if (CanAccess(ScreenPermissions.InventoryWarehouses))
            inventoryItems.Add(new("Inventory_WarehousesTitle", "Inventory", "Warehouses", IsInventoryAction(controllerName, actionName, InventoryWarehouseActions), "Sidebar_Section_Setup"));
        AddIfAny(groups, "inventory", "Inventory_Title", "module-inventory", inventoryItems);

        // 3. Purchasing
        var purchasingItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.PurchasingInvoices))
            purchasingItems.Add(new("Purchasing_InvoicesTitle", "Purchasing", "Invoices", IsPurchasingAction(controllerName, actionName, PurchasingInvoiceActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.PurchasingReturns))
            purchasingItems.Add(new("Purchasing_ReturnsTitle", "Purchasing", "Returns", IsPurchasingAction(controllerName, actionName, PurchasingReturnActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.PurchasingPayments))
            purchasingItems.Add(new("Purchasing_PaymentsTitle", "Purchasing", "Payments", IsPurchasingAction(controllerName, actionName, PurchasingPaymentActions), "Sidebar_Section_Transactions"));
        if (CanAccess(ScreenPermissions.PurchasingSuppliers))
            purchasingItems.Add(new("Purchasing_SuppliersTitle", "Purchasing", "Suppliers", IsPurchasingAction(controllerName, actionName, PurchasingSupplierActions), "Sidebar_Section_MasterData"));
        AddIfAny(groups, "purchasing", "Purchasing_Title", "module-purchasing", purchasingItems);

        // 4. Product Catalog
        var catalogItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.CatalogProducts))
            catalogItems.Add(new("Navigation_Catalog", "Catalog", "Index", IsCatalogProductAction(controllerName, actionName)));
        if (CanAccess(ScreenPermissions.CatalogCategories))
            catalogItems.Add(new("Catalog_CategoriesTitle", "Catalog", "Categories", IsCatalogAction(controllerName, actionName, CategoryActions)));
        if (CanAccess(ScreenPermissions.CatalogBrands))
            catalogItems.Add(new("Catalog_BrandsTitle", "Catalog", "Brands", IsCatalogAction(controllerName, actionName, BrandActions)));
        if (CanAccess(ScreenPermissions.CatalogUnits))
            catalogItems.Add(new("Catalog_UnitsTitle", "Catalog", "Units", IsCatalogAction(controllerName, actionName, UnitActions)));
        AddIfAny(groups, "catalog", "Catalog_Title", "module-catalog", catalogItems);

        // 5. Accounting
        var accountingItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.AccountingExpenses))
            accountingItems.Add(new("Expenses_Title", "Expenses", "Index", IsExpensesAction(controllerName, actionName, ExpensesActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.AccountingJournals))
            accountingItems.Add(new("Accounting_JournalEntriesTitle", "Accounting", "JournalEntries", IsAccountingAction(controllerName, actionName, AccountingJournalActions), "Sidebar_Section_Operations"));
        if (CanAccess(ScreenPermissions.AccountingAccounts))
            accountingItems.Add(new("Accounting_AccountsTitle", "Accounting", "Accounts", IsAccountingAction(controllerName, actionName, AccountingAccountActions), "Sidebar_Section_Setup"));
        if (CanAccess(ScreenPermissions.AccountingOpeningBalances))
            accountingItems.Add(new("Accounting_OpeningBalancesTitle", "Accounting", "OpeningBalances", IsAccountingAction(controllerName, actionName, AccountingOpeningBalanceActions), "Sidebar_Section_Setup"));
        if (CanAccess(ScreenPermissions.AccountingPeriods))
            accountingItems.Add(new("Accounting_PeriodsTitle", "Accounting", "Periods", IsAccountingAction(controllerName, actionName, AccountingPeriodActions), "Sidebar_Section_Setup"));
        AddIfAny(groups, "accounting", "Accounting_Title", "module-accounting", accountingItems);

        // 6. Reports
        var reportItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.ReportsSales))
            reportItems.Add(new("Reports_SalesTitle", "Reports", "SalesReport", IsReportsAction(controllerName, actionName, ReportsSalesActions), "Sidebar_Section_OperationalReports"));
        if (CanAccess(ScreenPermissions.ReportsInventory))
            reportItems.Add(new("Reports_InventoryTitle", "Reports", "InventoryReport", IsReportsAction(controllerName, actionName, ReportsInventoryActions), "Sidebar_Section_OperationalReports"));
        if (CanAccess(ScreenPermissions.ReportsPartyBalances))
            reportItems.Add(new("Reports_PartyBalancesTitle", "Reports", "PartyBalances", IsReportsAction(controllerName, actionName, ReportsPartyBalancesActions), "Sidebar_Section_OperationalReports"));
        if (CanAccess(ScreenPermissions.ReportsIncomeStatement))
            reportItems.Add(new("Accounting_IncomeStatementTitle", "Accounting", "IncomeStatement", IsAccountingAction(controllerName, actionName, AccountingIncomeStatementActions), "Sidebar_Section_FinancialReports"));
        if (CanAccess(ScreenPermissions.ReportsBalanceSheet))
            reportItems.Add(new("Accounting_BalanceSheetTitle", "Accounting", "BalanceSheet", IsAccountingAction(controllerName, actionName, AccountingBalanceSheetActions), "Sidebar_Section_FinancialReports"));
        if (CanAccess(ScreenPermissions.ReportsCashFlow))
            reportItems.Add(new("Accounting_CashFlowTitle", "Accounting", "CashFlowStatement", IsAccountingAction(controllerName, actionName, AccountingCashFlowActions), "Sidebar_Section_FinancialReports"));
        if (CanAccess(ScreenPermissions.ReportsTrialBalance))
            reportItems.Add(new("Accounting_TrialBalanceTitle", "Accounting", "TrialBalance", IsAccountingAction(controllerName, actionName, AccountingTrialBalanceActions), "Sidebar_Section_AccountingReports"));
        if (CanAccess(ScreenPermissions.ReportsAccountLedger))
            reportItems.Add(new("Accounting_AccountLedgerTitle", "Accounting", "AccountLedger", IsAccountingAction(controllerName, actionName, AccountingLedgerActions), "Sidebar_Section_AccountingReports"));
        if (CanAccess(ScreenPermissions.ReportsReconciliation))
            reportItems.Add(new("Accounting_ReconciliationTitle", "Accounting", "Reconciliation", IsAccountingAction(controllerName, actionName, AccountingReconciliationActions), "Sidebar_Section_AccountingReports"));
        AddIfAny(groups, "reports", "Reports_Title", "module-reports", reportItems);

        // 7. Administration
        var adminItems = new List<SidebarNavigationItem>();
        if (CanAccess(ScreenPermissions.AdminUsers))
            adminItems.Add(new(
                "Navigation_Users",
                "Users",
                "Index",
                string.Equals(controllerName, "Users", StringComparison.OrdinalIgnoreCase)
                    && UserManagementActions.Contains(actionName, StringComparer.OrdinalIgnoreCase)));
        if (CanAccess(ScreenPermissions.AdminRoles))
            adminItems.Add(new(
                "Navigation_Roles",
                "Roles",
                "Index",
                string.Equals(controllerName, "Roles", StringComparison.OrdinalIgnoreCase)
                    && RoleManagementActions.Contains(actionName, StringComparer.OrdinalIgnoreCase)));
        if (CanAccess(ScreenPermissions.AdminBackups))
            adminItems.Add(new(
                "Navigation_Backups",
                "Backups",
                "Index",
                IsAction(controllerName, actionName, "Backups", "Index")));
        AddIfAny(groups, "administration", "Navigation_AdministrationGroup", "module-administration", adminItems);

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
            ("Inventory", "Transfers") => "inventory-transfers",
            ("Inventory", "OpeningBalances") => "inventory-opening",
            ("Inventory", "Warehouses") => "inventory-warehouses",
            ("Purchasing", "Invoices") => "purchasing-invoices",
            ("Purchasing", "Returns") => "purchasing-returns",
            ("Purchasing", "Payments") => "purchasing-payments",
            ("Purchasing", "Suppliers") => "purchasing-suppliers",
            ("Catalog", "Index") => "products",
            ("Catalog", "Categories") => "categories",
            ("Catalog", "Brands") => "brands",
            ("Catalog", "Units") => "units",
            ("Accounting", "JournalEntries") => "accounting-journals",
            ("Expenses", "Index") => "accounting-expenses",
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
            ("Roles", "Index") => "admin-roles",
            ("Backups", "Index") => "admin-backups",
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

    private static bool IsExpensesAction(string controller, string action, string[] allowedActions)
    {
        return string.Equals(controller, "Expenses", StringComparison.OrdinalIgnoreCase)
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
