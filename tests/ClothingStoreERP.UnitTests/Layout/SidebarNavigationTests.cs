using System.Globalization;
using System.Security.Claims;
using ClothingStoreERP.Web.Navigation;

namespace ClothingStoreERP.UnitTests.Layout;

public sealed class SidebarNavigationTests
{
    [Fact]
    public void AnonymousPrincipalHasNoGroups()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.Empty(SidebarNavigation.Build(anonymous, "Home", "Index"));
        Assert.Empty(SidebarNavigation.Build(null, "Home", "Index"));
    }

    [Fact]
    public void AuthenticatedNonAdminWithoutPermissionsHasHelpOnly()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Home", "UserGuide");

        var helpGroup = Assert.Single(groups);
        Assert.Equal("help", helpGroup.Key);
        Assert.Equal("Navigation_HelpGroup", helpGroup.LabelResourceKey);
        Assert.False(helpGroup.IsCollapsible);
        Assert.True(helpGroup.IsCurrent);
        var guideItem = Assert.Single(helpGroup.Items);
        Assert.Equal("Navigation_UserGuide", guideItem.LabelResourceKey);
        Assert.Equal("Home", guideItem.Controller);
        Assert.Equal("UserGuide", guideItem.Action);
        Assert.True(guideItem.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeeRestrictedModulesOnRestrictedRoutes()
    {
        var user = CreateUser(admin: false);

        foreach (var (controller, action) in new[]
                 {
                     ("Catalog", "Index"),
                     ("Inventory", "Index"),
                     ("Purchasing", "Suppliers"),
                     ("Sales", "Pos"),
                     ("Accounting", "Accounts")
                 })
        {
            var groups = SidebarNavigation.Build(user, controller, action);
            Assert.Equal(["help"], groups.Select(g => g.Key));
            Assert.All(groups, group =>
            {
                Assert.False(group.IsCurrent);
                Assert.False(Assert.Single(group.Items).IsActive);
            });
        }
    }

    [Fact]
    public void AdminHasWorkflowOrderedModulesAndAllUniqueScreens()
    {
        var user = CreateUser(admin: true);

        var groups = SidebarNavigation.Build(user, "Home", "Index");

        Assert.Equal(9, groups.Count);
        Assert.Equal(
            ["main", "sales", "inventory", "purchasing", "catalog", "accounting", "reports", "administration", "help"],
            groups.Select(g => g.Key));
        Assert.Equal(
            [
                "Navigation_MainGroup",
                "Sales_Title",
                "Inventory_Title",
                "Purchasing_Title",
                "Catalog_Title",
                "Accounting_Title",
                "Reports_Title",
                "Navigation_AdministrationGroup",
                "Navigation_HelpGroup"
            ],
            groups.Select(g => g.LabelResourceKey));

        // Only Home and User Guide are non-collapsible; only Home is active on /
        Assert.False(groups[0].IsCollapsible);
        Assert.True(groups[0].IsCurrent);
        for (var i = 1; i < groups.Count - 1; i++)
        {
            Assert.True(groups[i].IsCollapsible);
            Assert.False(groups[i].IsCurrent);
        }
        Assert.False(groups[^1].IsCollapsible);
        Assert.False(groups[^1].IsCurrent);

        // Every implemented screen appears exactly once with no duplicate routes
        var allItems = groups.SelectMany(g => g.Items).ToList();
        Assert.Equal(38, allItems.Count);
        var distinctRoutes = allItems
            .Select(i => $"{i.Controller}/{i.Action}".ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(allItems.Count, distinctRoutes.Count);

        // Verify logical ordering inside each module
        Assert.Equal(
            ["Pos", "Invoices", "Returns", "Payments", "Customers"],
            groups[1].Items.Select(i => i.Action));
        Assert.Equal(
            ["Index", "Movements", "Stocktakes", "Transfers", "OpeningBalances", "Warehouses"],
            groups[2].Items.Select(i => i.Action));
        Assert.Equal(
            ["Invoices", "Returns", "Payments", "Suppliers"],
            groups[3].Items.Select(i => i.Action));
        Assert.Equal(
            ["Index", "Categories", "Brands", "Units"],
            groups[4].Items.Select(i => i.Action));
        Assert.Equal(
            [
                "Index",
                "JournalEntries",
                "Accounts",
                "OpeningBalances",
                "Periods"
            ],
            groups[5].Items.Select(i => i.Action));
        Assert.Equal(
            [
                "SalesReport",
                "InventoryReport",
                "PartyBalances",
                "IncomeStatement",
                "BalanceSheet",
                "CashFlowStatement",
                "TrialBalance",
                "AccountLedger",
                "Reconciliation"
            ],
            groups[6].Items.Select(i => i.Action));
        Assert.Equal(
            ["Index", "Index", "Index"],
            groups[7].Items.Select(i => i.Action));

        // Accounting preserves its 2 logical sections (Operations & Setup)
        Assert.Equal(
            [
                "Sidebar_Section_Operations",
                "Sidebar_Section_Setup"
            ],
            groups[5].Items.Select(i => i.SectionLabelResourceKey).Distinct());

        // Reports preserves its 3 logical sections
        Assert.Equal(
            [
                "Sidebar_Section_OperationalReports",
                "Sidebar_Section_FinancialReports",
                "Sidebar_Section_AccountingReports"
            ],
            groups[6].Items.Select(i => i.SectionLabelResourceKey).Distinct());
    }

    [Theory]
    [InlineData("Pos", "Sales_PosTitle")]
    [InlineData("Invoices", "Sales_InvoicesTitle")]
    [InlineData("CreateInvoice", "Sales_InvoicesTitle")]
    [InlineData("EditInvoice", "Sales_InvoicesTitle")]
    [InlineData("InvoiceDetails", "Sales_InvoicesTitle")]
    [InlineData("Returns", "Sales_ReturnsTitle")]
    [InlineData("CreateReturn", "Sales_ReturnsTitle")]
    [InlineData("ReturnDetails", "Sales_ReturnsTitle")]
    [InlineData("Payments", "Sales_PaymentsTitle")]
    [InlineData("CreatePayment", "Sales_PaymentsTitle")]
    [InlineData("Customers", "Sales_CustomersTitle")]
    [InlineData("CreateCustomer", "Sales_CustomersTitle")]
    [InlineData("EditCustomer", "Sales_CustomersTitle")]
    [InlineData("CustomerDetails", "Sales_CustomersTitle")]
    [InlineData("CustomerStatement", "Sales_CustomersTitle")]
    public void SalesSubPagesActivateTheirOwnEntryOnly(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Sales", action);

        var salesGroup = Assert.Single(groups, g => g.Key == "sales");
        Assert.True(salesGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(salesGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Index", "Inventory_BalancesTitle")]
    [InlineData("Product", "Inventory_BalancesTitle")]
    [InlineData("Adjust", "Inventory_BalancesTitle")]
    [InlineData("Movements", "Inventory_MovementsTitle")]
    [InlineData("Stocktakes", "Inventory_StocktakesTitle")]
    [InlineData("CreateStocktake", "Inventory_StocktakesTitle")]
    [InlineData("StocktakeDetails", "Inventory_StocktakesTitle")]
    [InlineData("OpeningBalances", "Inventory_OpeningBalancesTitle")]
    [InlineData("CreateOpeningBalance", "Inventory_OpeningBalancesTitle")]
    [InlineData("OpeningBalanceDetails", "Inventory_OpeningBalancesTitle")]
    public void InventoryActionsActivateTheirOwnEntryOnly(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Inventory", action);

        var inventoryGroup = Assert.Single(groups, g => g.Key == "inventory");
        Assert.True(inventoryGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(inventoryGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Invoices", "Purchasing_InvoicesTitle")]
    [InlineData("CreateInvoice", "Purchasing_InvoicesTitle")]
    [InlineData("EditInvoice", "Purchasing_InvoicesTitle")]
    [InlineData("InvoiceDetails", "Purchasing_InvoicesTitle")]
    [InlineData("Returns", "Purchasing_ReturnsTitle")]
    [InlineData("CreateReturn", "Purchasing_ReturnsTitle")]
    [InlineData("EditReturn", "Purchasing_ReturnsTitle")]
    [InlineData("ReturnDetails", "Purchasing_ReturnsTitle")]
    [InlineData("Payments", "Purchasing_PaymentsTitle")]
    [InlineData("CreatePayment", "Purchasing_PaymentsTitle")]
    [InlineData("Suppliers", "Purchasing_SuppliersTitle")]
    [InlineData("CreateSupplier", "Purchasing_SuppliersTitle")]
    [InlineData("EditSupplier", "Purchasing_SuppliersTitle")]
    public void PurchasingSubPagesActivateTheirOwnEntryOnly(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Purchasing", action);

        var purchasingGroup = Assert.Single(groups, g => g.Key == "purchasing");
        Assert.True(purchasingGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(purchasingGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Index")]
    [InlineData("Details")]
    [InlineData("CreateProduct")]
    [InlineData("EditProduct")]
    [InlineData("AddVariant")]
    [InlineData("EditVariant")]
    public void CatalogProductActionsActivateProductsEntryOnly(string action)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", action);

        var catalogGroup = Assert.Single(groups, g => g.Key == "catalog");
        Assert.True(catalogGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        Assert.Collection(
            catalogGroup.Items,
            item => Assert.True(item.IsActive),
            item => Assert.False(item.IsActive),
            item => Assert.False(item.IsActive),
            item => Assert.False(item.IsActive));
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Categories", "Catalog_CategoriesTitle")]
    [InlineData("CreateCategory", "Catalog_CategoriesTitle")]
    [InlineData("EditCategory", "Catalog_CategoriesTitle")]
    [InlineData("Brands", "Catalog_BrandsTitle")]
    [InlineData("CreateBrand", "Catalog_BrandsTitle")]
    [InlineData("EditBrand", "Catalog_BrandsTitle")]
    public void CatalogSubPagesActivateTheirOwnEntry(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", action);

        var catalogGroup = Assert.Single(groups, g => g.Key == "catalog");
        Assert.True(catalogGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(catalogGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Index", "Accounting_AccountsTitle")]
    [InlineData("Accounts", "Accounting_AccountsTitle")]
    [InlineData("CreateAccount", "Accounting_AccountsTitle")]
    [InlineData("EditAccount", "Accounting_AccountsTitle")]
    [InlineData("JournalEntries", "Accounting_JournalEntriesTitle")]
    [InlineData("CreateJournalEntry", "Accounting_JournalEntriesTitle")]
    [InlineData("EditJournalEntry", "Accounting_JournalEntriesTitle")]
    [InlineData("JournalEntryDetails", "Accounting_JournalEntriesTitle")]
    [InlineData("Periods", "Accounting_PeriodsTitle")]
    [InlineData("OpeningBalances", "Accounting_OpeningBalancesTitle")]
    public void AccountingSubPagesActivateTheirOwnEntryOnly(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Accounting", action);

        var accountingGroup = Assert.Single(groups, g => g.Key == "accounting");
        Assert.True(accountingGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(accountingGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Index")]
    [InlineData("Create")]
    [InlineData("Details")]
    public void ExpensesPagesActivateExpensesEntryOnly(string action)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Expenses", action);

        var accountingGroup = Assert.Single(groups, g => g.Key == "accounting");
        Assert.True(accountingGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(accountingGroup.Items, item => item.IsActive);
        Assert.Equal("Expenses_Title", active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Reports", "Index", "Reports_SalesTitle")]
    [InlineData("Reports", "SalesReport", "Reports_SalesTitle")]
    [InlineData("Reports", "InventoryReport", "Reports_InventoryTitle")]
    [InlineData("Reports", "PartyBalances", "Reports_PartyBalancesTitle")]
    [InlineData("Accounting", "IncomeStatement", "Accounting_IncomeStatementTitle")]
    [InlineData("Accounting", "BalanceSheet", "Accounting_BalanceSheetTitle")]
    [InlineData("Accounting", "CashFlowStatement", "Accounting_CashFlowTitle")]
    [InlineData("Accounting", "TrialBalance", "Accounting_TrialBalanceTitle")]
    [InlineData("Accounting", "AccountLedger", "Accounting_AccountLedgerTitle")]
    [InlineData("Accounting", "Reconciliation", "Accounting_ReconciliationTitle")]
    public void ReportsSubPagesActivateTheirOwnEntryOnly(string controller, string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), controller, action);

        var reportsGroup = Assert.Single(groups, g => g.Key == "reports");
        Assert.True(reportsGroup.IsCurrent);
        Assert.Single(groups, g => g.IsCurrent);
        var active = Assert.Single(reportsGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void UnrelatedRouteHasNoActiveEntry()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", "UnknownAction");
        Assert.DoesNotContain(groups, g => g.IsCurrent);
        Assert.DoesNotContain(groups.SelectMany(g => g.Items), i => i.IsActive);

        var homeGroups = SidebarNavigation.Build(CreateUser(admin: true), "Home", "Privacy");
        Assert.DoesNotContain(homeGroups, g => g.IsCurrent);
        Assert.DoesNotContain(homeGroups.SelectMany(g => g.Items), i => i.IsActive);
    }

    [Fact]
    public void EveryModuleItemHasADedicatedNonFallbackIcon()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Home", "Index");
        foreach (var item in groups.SelectMany(g => g.Items))
        {
            Assert.NotEqual("dot", SidebarNavigation.GetIconName(item));
        }

        var salesIcons = groups.Single(g => g.Key == "sales").Items.Select(SidebarNavigation.GetIconName).ToArray();
        Assert.Equal(
            ["sales-pos", "sales-invoices", "sales-returns", "sales-payments", "sales-customers"],
            salesIcons);

        var purchasingIcons = groups.Single(g => g.Key == "purchasing").Items.Select(SidebarNavigation.GetIconName).ToArray();
        Assert.Equal(
            ["purchasing-invoices", "purchasing-returns", "purchasing-payments", "purchasing-suppliers"],
            purchasingIcons);

        var accountingIcons = groups.Single(g => g.Key == "accounting").Items.Select(SidebarNavigation.GetIconName).ToArray();
        Assert.Equal(
            [
                "accounting-expenses",
                "accounting-journals",
                "accounting-accounts",
                "accounting-opening",
                "accounting-periods"
            ],
            accountingIcons);

        var reportsIcons = groups.Single(g => g.Key == "reports").Items.Select(SidebarNavigation.GetIconName).ToArray();
        Assert.Equal(
            [
                "reports-sales",
                "reports-inventory",
                "reports-balances",
                "accounting-income-statement",
                "accounting-balance-sheet",
                "accounting-cash-flow",
                "accounting-trial-balance",
                "accounting-ledger",
                "accounting-reconciliation"
            ],
            reportsIcons);

        var adminIcons = groups.Single(g => g.Key == "administration").Items.Select(SidebarNavigation.GetIconName).ToArray();
        Assert.Equal(["admin-users", "admin-roles", "admin-backups"], adminIcons);
    }

    // --- Sidebar Search Unit Tests ---

    [Fact]
    public void SearchEmptyOrWhitespaceReturnsNoResults()
    {
        var admin = CreateUser(admin: true);

        Assert.Empty(SidebarNavigation.Search(admin, null));
        Assert.Empty(SidebarNavigation.Search(admin, ""));
        Assert.Empty(SidebarNavigation.Search(admin, "   "));
    }

    [Fact]
    public void SearchMatchesEnglishCaseInsensitivelyWithParentModule()
    {
        var admin = CreateUser(admin: true);
        var en = CultureInfo.GetCultureInfo("en-US");

        var results = SidebarNavigation.Search(admin, "TRIAL balance", en);

        var match = Assert.Single(results);
        Assert.Equal("Accounting", match.Item.Controller);
        Assert.Equal("TrialBalance", match.Item.Action);
        Assert.Equal("Trial Balance", match.Label);
        Assert.Equal("Reports", match.GroupLabel);
        Assert.Equal("Accounting Reports", match.SectionLabel);
    }

    [Fact]
    public void SearchNormalizesArabicHamzaTehMarbutaAndDiacritics()
    {
        var admin = CreateUser(admin: true);
        var ar = CultureInfo.GetCultureInfo("ar-EG");

        // Without hamza/teh marbuta: "الارصده" matches "الأرصدة الافتتاحية" (both Inventory & Accounting)
        var openingResults = SidebarNavigation.Search(admin, "الارصده الافتتاحيه", ar);
        Assert.Equal(2, openingResults.Count);
        Assert.Contains(openingResults, r => r.Item.Controller == "Inventory" && r.Item.Action == "OpeningBalances");
        Assert.Contains(openingResults, r => r.Item.Controller == "Accounting" && r.Item.Action == "OpeningBalances");

        // With diacritics & tatweel
        var balanceSheetResults = SidebarNavigation.Search(admin, "المِيزَانيـه", ar);
        var bs = Assert.Single(balanceSheetResults);
        Assert.Equal("Accounting", bs.Item.Controller);
        Assert.Equal("BalanceSheet", bs.Item.Action);
    }

    [Fact]
    public void SearchSupportsCrossLanguageQueries()
    {
        var admin = CreateUser(admin: true);
        var en = CultureInfo.GetCultureInfo("en-US");
        var ar = CultureInfo.GetCultureInfo("ar-EG");

        // Arabic query while viewing English UI: POS ranks first even though module name also contains "نقطة البيع"
        var arInEn = SidebarNavigation.Search(admin, "نقطة البيع", en);
        Assert.NotEmpty(arInEn);
        Assert.Equal("Sales", arInEn[0].Item.Controller);
        Assert.Equal("Pos", arInEn[0].Item.Action);
        Assert.Equal("Point of Sale", arInEn[0].Label);

        // Exact cross-language Arabic query
        var arExactInEn = SidebarNavigation.Search(admin, "دليل الحسابات", en);
        var accounts = Assert.Single(arExactInEn);
        Assert.Equal("Accounting", accounts.Item.Controller);
        Assert.Equal("Accounts", accounts.Item.Action);
        Assert.Equal("Chart of Accounts", accounts.Label);

        // English query while viewing Arabic UI: "account ledger" ranks Account Ledger first
        var enInAr = SidebarNavigation.Search(admin, "account ledger", ar);
        Assert.NotEmpty(enInAr);
        Assert.Equal("Accounting", enInAr[0].Item.Controller);
        Assert.Equal("AccountLedger", enInAr[0].Item.Action);
        Assert.Equal("دفتر الأستاذ للحساب", enInAr[0].Label);
    }

    [Fact]
    public void SearchByModuleNameReturnsAllScreensInThatModule()
    {
        var admin = CreateUser(admin: true);
        var en = CultureInfo.GetCultureInfo("en-US");
        var ar = CultureInfo.GetCultureInfo("ar-EG");

        // 5 in Accounting + 3 in Reports ("Accounting Reports" section) = 8
        Assert.Equal(8, SidebarNavigation.Search(admin, "Accounting", en).Count);
        Assert.Equal(9, SidebarNavigation.Search(admin, "Reports", en).Count);
        Assert.Equal(9, SidebarNavigation.Search(admin, "التقارير", ar).Count);
        // 5 in Sales + 1 Sales & Top Products report in Reports = 6
        Assert.Equal(6, SidebarNavigation.Search(admin, "Sales", en).Count);
    }

    [Fact]
    public void SearchReturnsEmptyForUnknownTerms()
    {
        var admin = CreateUser(admin: true);

        Assert.Empty(SidebarNavigation.Search(admin, "xyznonexistent"));
        Assert.Empty(SidebarNavigation.Search(admin, "غير موجود تماما"));
    }

    [Fact]
    public void SearchRespectsAuthorizationFiltering()
    {
        var nonAdmin = CreateUser(admin: false);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        // Non-Admin cannot discover any Admin-only screen via search
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "pos"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "accounting"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "الحسابات"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "المبيعات"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "catalog"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "inventory"));
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "purchasing"));

        // Non-Admin without HomeDashboard permission cannot find Home via search, but can find User Guide
        Assert.Empty(SidebarNavigation.Search(nonAdmin, "home"));
        var guideMatch = Assert.Single(SidebarNavigation.Search(nonAdmin, "guide"));
        Assert.Equal("Home", guideMatch.Item.Controller);
        Assert.Equal("UserGuide", guideMatch.Item.Action);

        // Anonymous gets zero results even for Home
        Assert.Empty(SidebarNavigation.Search(anonymous, "home"));
    }

    private static ClaimsPrincipal CreateUser(bool admin)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "layout-user") };
        if (admin)
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", ClaimTypes.Name, ClaimTypes.Role));
    }
}
