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
    public void AuthenticatedNonAdminHasMainGroupWithHomeOnly()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Home", "Index");

        var group = Assert.Single(groups);
        Assert.Equal("Navigation_MainGroup", group.LabelResourceKey);
        Assert.True(group.IsCurrent);
        var item = Assert.Single(group.Items);
        Assert.Equal("Navigation_Home", item.LabelResourceKey);
        Assert.Equal("Home", item.Controller);
        Assert.Equal("Index", item.Action);
        Assert.True(item.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeeCatalogGroupOnCatalogRoute()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Catalog", "Index");

        var group = Assert.Single(groups);
        Assert.False(group.IsCurrent);
        Assert.False(Assert.Single(group.Items).IsActive);
    }

    [Fact]
    public void AdminHasMainCatalogInventoryAndPurchasingGroups()
    {
        var user = CreateUser(admin: true);

        var groups = SidebarNavigation.Build(user, "Home", "Index");

        Assert.Equal(6, groups.Count);
        Assert.Equal("Navigation_MainGroup", groups[0].LabelResourceKey);
        Assert.Equal("Catalog_Title", groups[1].LabelResourceKey);
        Assert.Equal("Inventory_Title", groups[2].LabelResourceKey);
        Assert.Equal("Purchasing_Title", groups[3].LabelResourceKey);
        Assert.Equal("Sales_Title", groups[4].LabelResourceKey);
        Assert.Equal("Accounting_Title", groups[5].LabelResourceKey);
        Assert.False(groups[1].IsCurrent);
        Assert.False(groups[2].IsCurrent);
        Assert.False(groups[3].IsCurrent);
        Assert.False(groups[4].IsCurrent);
        Assert.False(groups[5].IsCurrent);
        Assert.Collection(
            groups[1].Items,
            item =>
            {
                Assert.Equal("Navigation_Catalog", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Index", item.Action);
            },
            item =>
            {
                Assert.Equal("Catalog_CategoriesTitle", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Categories", item.Action);
            },
            item =>
            {
                Assert.Equal("Catalog_BrandsTitle", item.LabelResourceKey);
                Assert.Equal("Catalog", item.Controller);
                Assert.Equal("Brands", item.Action);
            });
        Assert.Collection(
            groups[2].Items,
            item =>
            {
                Assert.Equal("Inventory_BalancesTitle", item.LabelResourceKey);
                Assert.Equal("Inventory", item.Controller);
                Assert.Equal("Index", item.Action);
            },
            item =>
            {
                Assert.Equal("Inventory_MovementsTitle", item.LabelResourceKey);
                Assert.Equal("Inventory", item.Controller);
                Assert.Equal("Movements", item.Action);
            },
            item =>
            {
                Assert.Equal("Inventory_OpeningBalancesTitle", item.LabelResourceKey);
                Assert.Equal("Inventory", item.Controller);
                Assert.Equal("OpeningBalances", item.Action);
            },
            item =>
            {
                Assert.Equal("Inventory_StocktakesTitle", item.LabelResourceKey);
                Assert.Equal("Inventory", item.Controller);
                Assert.Equal("Stocktakes", item.Action);
            });
    }

    [Theory]
    [InlineData("Index", "Inventory_BalancesTitle")]
    [InlineData("Product", "Inventory_BalancesTitle")]
    [InlineData("Adjust", "Inventory_BalancesTitle")]
    [InlineData("Movements", "Inventory_MovementsTitle")]
    [InlineData("OpeningBalances", "Inventory_OpeningBalancesTitle")]
    [InlineData("CreateOpeningBalance", "Inventory_OpeningBalancesTitle")]
    [InlineData("OpeningBalanceDetails", "Inventory_OpeningBalancesTitle")]
    [InlineData("Stocktakes", "Inventory_StocktakesTitle")]
    [InlineData("CreateStocktake", "Inventory_StocktakesTitle")]
    [InlineData("StocktakeDetails", "Inventory_StocktakesTitle")]
    public void InventoryActionsActivateTheirOwnEntryOnly(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Inventory", action);

        var inventoryGroup = groups[2];
        Assert.True(inventoryGroup.IsCurrent);
        Assert.False(groups[0].IsCurrent);
        Assert.False(groups[1].IsCurrent);
        var active = Assert.Single(inventoryGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeeInventoryGroupOnInventoryRoute()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: false), "Inventory", "Index");

        var group = Assert.Single(groups);
        Assert.False(group.IsCurrent);
        Assert.False(Assert.Single(group.Items).IsActive);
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

        var catalogGroup = groups[1];
        Assert.True(catalogGroup.IsCurrent);
        Assert.Collection(
            catalogGroup.Items,
            item => Assert.True(item.IsActive),
            item => Assert.False(item.IsActive),
            item => Assert.False(item.IsActive));
        Assert.False(groups[0].Items[0].IsActive);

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

        var catalogGroup = groups[1];
        Assert.True(catalogGroup.IsCurrent);
        var active = Assert.Single(catalogGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void UnrelatedRouteHasNoActiveCatalogEntry()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Catalog", "UnknownAction");

        var catalogGroup = groups[1];
        Assert.False(catalogGroup.IsCurrent);
        Assert.DoesNotContain(catalogGroup.Items, item => item.IsActive);

        var homeGroups = SidebarNavigation.Build(CreateUser(admin: true), "Home", "Privacy");
        Assert.False(homeGroups[0].Items[0].IsActive);
        Assert.False(homeGroups[0].IsCurrent);
        Assert.DoesNotContain(homeGroups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Theory]
    [InlineData("Suppliers", "Purchasing_SuppliersTitle")]
    [InlineData("CreateSupplier", "Purchasing_SuppliersTitle")]
    [InlineData("EditSupplier", "Purchasing_SuppliersTitle")]
    [InlineData("Invoices", "Purchasing_InvoicesTitle")]
    [InlineData("CreateInvoice", "Purchasing_InvoicesTitle")]
    [InlineData("EditInvoice", "Purchasing_InvoicesTitle")]
    [InlineData("InvoiceDetails", "Purchasing_InvoicesTitle")]
    [InlineData("Payments", "Purchasing_PaymentsTitle")]
    [InlineData("CreatePayment", "Purchasing_PaymentsTitle")]
    [InlineData("Returns", "Purchasing_ReturnsTitle")]
    [InlineData("CreateReturn", "Purchasing_ReturnsTitle")]
    [InlineData("EditReturn", "Purchasing_ReturnsTitle")]
    [InlineData("ReturnDetails", "Purchasing_ReturnsTitle")]
    public void PurchasingSubPagesActivateTheirOwnEntry(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Purchasing", action);

        var purchasingGroup = groups[3];
        Assert.True(purchasingGroup.IsCurrent);
        var active = Assert.Single(purchasingGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeePurchasingGroupOnPurchasingRoute()
    {
        var user = CreateUser(admin: false);

        var groups = SidebarNavigation.Build(user, "Purchasing", "Suppliers");

        var group = Assert.Single(groups);
        Assert.False(group.IsCurrent);
        Assert.False(Assert.Single(group.Items).IsActive);
    }

    [Fact]
    public void PurchasingItemsHaveDedicatedIcons()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Purchasing", "Suppliers");
        var icons = groups[3].Items.Select(SidebarNavigation.GetIconName).ToArray();

        Assert.Equal(
            ["purchasing-suppliers", "purchasing-invoices", "purchasing-payments", "purchasing-returns"],
            icons);
    }

    [Theory]
    [InlineData("Pos", "Sales_PosTitle")]
    [InlineData("Invoices", "Sales_InvoicesTitle")]
    [InlineData("CreateInvoice", "Sales_InvoicesTitle")]
    [InlineData("EditInvoice", "Sales_InvoicesTitle")]
    [InlineData("InvoiceDetails", "Sales_InvoicesTitle")]
    [InlineData("Customers", "Sales_CustomersTitle")]
    [InlineData("CreateCustomer", "Sales_CustomersTitle")]
    [InlineData("EditCustomer", "Sales_CustomersTitle")]
    [InlineData("CustomerDetails", "Sales_CustomersTitle")]
    [InlineData("CustomerStatement", "Sales_CustomersTitle")]
    [InlineData("Payments", "Sales_PaymentsTitle")]
    [InlineData("CreatePayment", "Sales_PaymentsTitle")]
    [InlineData("Returns", "Sales_ReturnsTitle")]
    [InlineData("CreateReturn", "Sales_ReturnsTitle")]
    [InlineData("ReturnDetails", "Sales_ReturnsTitle")]
    public void SalesSubPagesActivateTheirOwnEntry(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Sales", action);

        var salesGroup = groups[4];
        Assert.True(salesGroup.IsCurrent);
        var active = Assert.Single(salesGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void SalesItemsIncludePaymentsAndHaveDedicatedIcons()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Sales", "Payments");
        var icons = groups[4].Items.Select(SidebarNavigation.GetIconName).ToArray();

        Assert.Equal(
            ["sales-pos", "purchasing-invoices", "purchasing-suppliers", "purchasing-payments", "purchasing-returns"],
            icons);
    }

    [Theory]
    [InlineData("Accounts", "Accounting_AccountsTitle")]
    [InlineData("CreateAccount", "Accounting_AccountsTitle")]
    [InlineData("EditAccount", "Accounting_AccountsTitle")]
    [InlineData("JournalEntries", "Accounting_JournalEntriesTitle")]
    [InlineData("CreateJournalEntry", "Accounting_JournalEntriesTitle")]
    [InlineData("EditJournalEntry", "Accounting_JournalEntriesTitle")]
    [InlineData("JournalEntryDetails", "Accounting_JournalEntriesTitle")]
    [InlineData("AccountLedger", "Accounting_AccountLedgerTitle")]
    [InlineData("TrialBalance", "Accounting_TrialBalanceTitle")]
    [InlineData("Periods", "Accounting_PeriodsTitle")]
    [InlineData("OpeningBalances", "Accounting_OpeningBalancesTitle")]
    [InlineData("IncomeStatement", "Accounting_IncomeStatementTitle")]
    [InlineData("BalanceSheet", "Accounting_BalanceSheetTitle")]
    [InlineData("CashFlowStatement", "Accounting_CashFlowTitle")]
    [InlineData("PurchaseDiscountReport", "Accounting_PurchaseDiscountReportTitle")]
    public void AccountingSubPagesActivateTheirOwnEntry(string action, string expectedLabelKey)
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Accounting", action);

        var accountingGroup = groups[5];
        Assert.True(accountingGroup.IsCurrent);
        var active = Assert.Single(accountingGroup.Items, item => item.IsActive);
        Assert.Equal(expectedLabelKey, active.LabelResourceKey);
        Assert.Single(groups.SelectMany(group => group.Items), item => item.IsActive);
    }

    [Fact]
    public void NonAdminDoesNotSeeAccountingGroupOnAccountingRoute()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: false), "Accounting", "Accounts");

        var group = Assert.Single(groups);
        Assert.False(group.IsCurrent);
        Assert.False(Assert.Single(group.Items).IsActive);
    }

    [Fact]
    public void AccountingItemsHaveDedicatedIcons()
    {
        var groups = SidebarNavigation.Build(CreateUser(admin: true), "Accounting", "Accounts");
        var icons = groups[5].Items.Select(SidebarNavigation.GetIconName).ToArray();

        Assert.Equal(
            [
                "accounting-accounts",
                "accounting-journals",
                "accounting-ledger",
                "accounting-trial-balance",
                "accounting-periods",
                "accounting-opening",
                "accounting-income-statement",
                "accounting-balance-sheet",
                "accounting-cash-flow",
                "accounting-purchase-discounts"
            ],
            icons);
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
