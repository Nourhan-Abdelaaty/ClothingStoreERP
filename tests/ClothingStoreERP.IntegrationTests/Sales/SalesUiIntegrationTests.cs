using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClothingStoreERP.IntegrationTests.Sales;

[Collection(Sales001SqlTestCollection.Name)]
public sealed class SalesUiIntegrationTests
{
    private readonly Sales001WebApplicationFactory _factory;

    public SalesUiIntegrationTests(Sales001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Sales001SqlServerFact]
    public async Task AnonymousRequests_ToSalesRoutes_RedirectToLogin()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        string[] routes =
        [
            "/Sales/Pos",
            "/Sales/Invoices",
            "/Sales/Customers",
            "/Sales/Payments",
            "/Sales/Returns"
        ];

        foreach (var route in routes)
        {
            var response = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/Account/Login", response.Headers.Location?.ToString() ?? string.Empty);
        }
    }

    [Sales001SqlServerFact]
    public async Task PostCompletePos_WithoutAntiforgeryToken_IsRejected()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.PostAsync("/Sales/CompletePos", new FormUrlEncodedContent([]));
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [Sales001SqlServerFact]
    public async Task PostCreateReturn_WithoutAntiforgeryToken_IsRejected()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.PostAsync("/Sales/CreateReturn", new FormUrlEncodedContent([]));
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
