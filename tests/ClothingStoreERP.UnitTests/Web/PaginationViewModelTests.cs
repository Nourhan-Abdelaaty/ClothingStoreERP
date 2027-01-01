using System.Globalization;
using ClothingStoreERP.Web.Models;
using Xunit;

namespace ClothingStoreERP.UnitTests.Web;

public sealed class PaginationViewModelTests
{
    [Fact]
    public void TotalPages_AndBounds_HandleZeroAndNegativeInputs()
    {
        var empty = PaginationViewModel.Create("Sales", "Customers", 1, 25, 0);
        Assert.Equal(0, empty.TotalPages);
        Assert.Equal(0, empty.StartItem);
        Assert.Equal(0, empty.EndItem);
        Assert.False(empty.HasPreviousPage);
        Assert.False(empty.HasNextPage);
        Assert.Empty(empty.GetVisiblePageNumbers());

        var badPageSize = PaginationViewModel.Create("Sales", "Customers", 0, 0, 10);
        Assert.Equal(1, badPageSize.PageNumber);
        Assert.Equal(0, badPageSize.TotalPages);
        Assert.Equal(0, badPageSize.StartItem);
        Assert.Equal(0, badPageSize.EndItem);
        Assert.Empty(badPageSize.GetVisiblePageNumbers());
    }

    [Fact]
    public void SinglePage_AndExactBoundary_ComputeExpectedRange()
    {
        var single = PaginationViewModel.Create("Sales", "Invoices", 1, 25, 25);
        Assert.Equal(1, single.TotalPages);
        Assert.Equal(1, single.StartItem);
        Assert.Equal(25, single.EndItem);
        Assert.False(single.HasPreviousPage);
        Assert.False(single.HasNextPage);
        Assert.Equal([1], single.GetVisiblePageNumbers());

        var twoPages = PaginationViewModel.Create("Sales", "Invoices", 2, 25, 26);
        Assert.Equal(2, twoPages.TotalPages);
        Assert.Equal(26, twoPages.StartItem);
        Assert.Equal(26, twoPages.EndItem);
        Assert.True(twoPages.HasPreviousPage);
        Assert.False(twoPages.HasNextPage);
        Assert.Equal(1, twoPages.PreviousPageNumber);
        Assert.Equal(2, twoPages.NextPageNumber);
        Assert.Equal([1, 2], twoPages.GetVisiblePageNumbers());
    }

    [Theory]
    [InlineData(5, 1, new[] { 1, 2, 3, 4, 5 })]
    [InlineData(9, 5, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    [InlineData(50, 1, new[] { 1, 2, 3, -1, 50 })]
    [InlineData(50, 4, new[] { 1, 2, 3, 4, 5, 6, -1, 50 })]
    [InlineData(50, 25, new[] { 1, -1, 23, 24, 25, 26, 27, -1, 50 })]
    [InlineData(50, 47, new[] { 1, -1, 45, 46, 47, 48, 49, 50 })]
    [InlineData(50, 50, new[] { 1, -1, 48, 49, 50 })]
    public void GetVisiblePageNumbers_WindowsCorrectlyWithoutDuplicates(
        int totalPages,
        int currentPage,
        int[] expected)
    {
        var model = PaginationViewModel.Create(
            "Purchasing",
            "Invoices",
            currentPage,
            10,
            totalPages * 10);

        var expectedNullable = expected.Select(v => v < 0 ? (int?)null : v).ToArray();
        Assert.Equal(expectedNullable, model.GetVisiblePageNumbers());
    }

    [Fact]
    public void OutOfRangePageNumber_ClampsNavigationSafely()
    {
        var model = PaginationViewModel.Create("Purchasing", "Suppliers", 999, 25, 60);
        Assert.Equal(3, model.TotalPages);
        Assert.Equal(3, model.EffectiveCurrentPage);
        Assert.Equal(60, model.StartItem);
        Assert.Equal(60, model.EndItem);
        Assert.True(model.HasPreviousPage);
        Assert.Equal(3, model.PreviousPageNumber);
        Assert.False(model.HasNextPage);
        Assert.Equal([1, 2, 3], model.GetVisiblePageNumbers());
    }

    [Fact]
    public void BuildRouteValues_PreservesFiltersAndOmitsEmptyKeys_WithInvariantDates()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-EG");

            var formatted = PaginationViewModel.FormatDate(new DateOnly(2026, 3, 5));
            Assert.Equal("2026-03-05", formatted);

            var model = PaginationViewModel.Create(
                "Purchasing",
                "Payments",
                2,
                50,
                150,
                new Dictionary<string, string?>
                {
                    ["SupplierId"] = "11111111-1111-1111-1111-111111111111",
                    ["PaymentMethod"] = "BankTransfer",
                    ["FromDate"] = formatted,
                    ["ToDate"] = null,
                    ["Status"] = "   ",
                    ["Name"] = "شركة النور",
                    ["PageNumber"] = "99",
                    ["PageSize"] = "999"
                });

            var routeValues = model.BuildRouteValues(3);
            Assert.Equal("11111111-1111-1111-1111-111111111111", routeValues["SupplierId"]);
            Assert.Equal("BankTransfer", routeValues["PaymentMethod"]);
            Assert.Equal("2026-03-05", routeValues["FromDate"]);
            Assert.Equal("شركة النور", routeValues["Name"]);
            Assert.False(routeValues.ContainsKey("ToDate"));
            Assert.False(routeValues.ContainsKey("Status"));
            Assert.Equal("3", routeValues["PageNumber"]);
            Assert.Equal("50", routeValues["PageSize"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void BuildRouteValues_WithCustomParameterNames_PreservesSiblingTablePaginationAndFragment()
    {
        var model = PaginationViewModel.Create(
            "Purchasing",
            "SupplierDetails",
            pageNumber: 1,
            pageSize: 25,
            totalCount: 60,
            routeValues: new Dictionary<string, string?>
            {
                ["id"] = "11111111-1111-1111-1111-111111111111",
                ["creditPageNumber"] = "3",
                ["creditPageSize"] = "10",
                ["refundPageNumber"] = "99",
                ["refundPageSize"] = "999"
            },
            pageNumberParameterName: "refundPageNumber",
            pageSizeParameterName: "refundPageSize",
            fragment: "#supplier-refunds-section");

        var routeValues = model.BuildRouteValues(2);

        Assert.Equal("11111111-1111-1111-1111-111111111111", routeValues["id"]);
        Assert.Equal("3", routeValues["creditPageNumber"]);
        Assert.Equal("10", routeValues["creditPageSize"]);
        Assert.Equal("2", routeValues["refundPageNumber"]);
        Assert.Equal("25", routeValues["refundPageSize"]);
        Assert.False(routeValues.ContainsKey("PageNumber"));
        Assert.False(routeValues.ContainsKey("PageSize"));
        Assert.Equal("supplier-refunds-section", model.Fragment);
    }
}
