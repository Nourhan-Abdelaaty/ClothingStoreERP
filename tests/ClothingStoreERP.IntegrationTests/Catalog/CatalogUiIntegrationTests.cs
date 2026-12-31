using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Catalog;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.IntegrationTests.Catalog;

public sealed class CatalogUiIntegrationTests : IClassFixture<CatalogUiWebApplicationFactory>
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly CatalogUiWebApplicationFactory _factory;

    public CatalogUiIntegrationTests(CatalogUiWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.Catalog.Reset();
    }

    [Fact]
    public async Task AnonymousRequestIsChallengedToLogin()
    {
        using var client = CreateClient(authenticated: false);
        using var response = await client.GetAsync("/Catalog");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task NonAdminUserIsForbidden()
    {
        using var client = CreateClient(admin: false, authenticated: true);
        using var response = await client.GetAsync("/Catalog");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminSeesLocalizedCatalogSearchPageAndNavigation()
    {
        using var client = CreateClient();

        using var arabic = await client.GetAsync("/Catalog");
        var arabicHtml = WebUtility.HtmlDecode(await arabic.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, arabic.StatusCode);
        Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", arabicHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("كتالوج المنتجات", arabicHtml);
        Assert.Contains("البحث في المنتجات", arabicHtml);
        Assert.Contains("تضمين غير النشط", arabicHtml);
        Assert.Contains("إنشاء منتج", arabicHtml);
        Assert.Contains("href=\"/Catalog\"", arabicHtml);
        Assert.Contains(">المنتجات</a>", arabicHtml);

        using var englishRequest = new HttpRequestMessage(HttpMethod.Get, "/Catalog");
        englishRequest.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var english = await client.SendAsync(englishRequest);
        var englishHtml = WebUtility.HtmlDecode(await english.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, english.StatusCode);
        Assert.Contains("Product Catalog", englishHtml);
        Assert.Contains("Search products", englishHtml);
        Assert.Contains("Create product", englishHtml);
        Assert.Contains("Include inactive", englishHtml);
        Assert.Contains(">Products</a>", englishHtml);
    }

    [Fact]
    public async Task SearchPageShowsProductsVariantsPriceAndStatus()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId,
            "Basic T-Shirt",
            "Soft cotton",
            Guid.NewGuid(),
            "Clothing",
            null,
            null,
            true,
            [new CatalogVariantResult(variantId, "SKU-TSHIRT", 99.5m, "BAR-1", "M", "Blue", true)]));

        using var client = CreateClient();
        using var response = await client.GetAsync("/Catalog?Name=T-Shirt&IncludeInactive=true");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Basic T-Shirt", html);
        Assert.Contains("Clothing", html);
        Assert.Contains("SKU-TSHIRT", html);
        Assert.Contains("BAR-1", html);
        Assert.Contains(99.5m.ToString("N2", CultureInfo.GetCultureInfo("ar-EG")), html);
        Assert.Contains("ج.م", html);
        Assert.Equal("T-Shirt", _factory.Catalog.LastSearchCriteria!.Name);
        Assert.True(_factory.Catalog.LastSearchCriteria.IncludeInactive);
    }

    [Fact]
    public async Task ProductDetailsShowsVariantsAndRequiresAdmin()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId,
            "Polo",
            "Pique",
            Guid.NewGuid(),
            "Clothing",
            Guid.NewGuid(),
            "Example Brand",
            true,
            [new CatalogVariantResult(variantId, "SKU-POLO", 180m, null, "L", "Navy", true)]));

        using var client = CreateClient();
        using var response = await client.GetAsync($"/Catalog/Details/{productId}");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Polo", html);
        Assert.Contains("Example Brand", html);
        Assert.Contains("SKU-POLO", html);
        Assert.Contains(180m.ToString("N2", CultureInfo.GetCultureInfo("ar-EG")), html);
        Assert.Contains("/Catalog/AddVariant?productId=" + productId, html);
        Assert.Contains("/Catalog/EditVariant?productId=" + productId + "&variantId=" + variantId, html);
        Assert.Contains("/Catalog/EditProduct/" + productId, html);

        using var missing = await client.GetAsync($"/Catalog/Details/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task InactiveProductHighlightsActiveVariantAsInactiveByProduct()
    {
        var productId = Guid.NewGuid();
        var activeVariantId = Guid.NewGuid();
        var inactiveVariantId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId,
            "Winter Jacket",
            "Heavy",
            Guid.NewGuid(),
            "Outerwear",
            null,
            null,
            false,
            [
                new CatalogVariantResult(activeVariantId, "SKU-ACTIVE-IN-INACTIVE-PROD", 500m, null, "L", "Black", true),
                new CatalogVariantResult(inactiveVariantId, "SKU-INACTIVE-IN-INACTIVE-PROD", 500m, null, "M", "Gray", false)
            ]));

        using var client = CreateClient();

        using var indexResponse = await client.GetAsync("/Catalog?IncludeInactive=true");
        var indexHtml = WebUtility.HtmlDecode(await indexResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, indexResponse.StatusCode);
        Assert.Contains("is-inactive-by-product", indexHtml);
        Assert.Contains("موقوف بسبب المنتج", indexHtml);
        Assert.Contains("هذا المتغير نشط، لكنه موقوف عن البيع لأن المنتج الرئيسي غير نشط.", indexHtml);

        using var detailsResponse = await client.GetAsync($"/Catalog/Details/{productId}");
        var detailsHtml = WebUtility.HtmlDecode(await detailsResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, detailsResponse.StatusCode);
        Assert.Contains("is-inactive-by-product", detailsHtml);
        Assert.Contains("موقوف بسبب المنتج", detailsHtml);
        Assert.Contains("غير نشط", detailsHtml);
    }

    [Fact]
    public async Task CreateProductPageRendersRequiredFieldsAndAntiforgery()
    {
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(Guid.NewGuid(), "Clothing", null, null));
        using var client = CreateClient();
        using var response = await client.GetAsync("/Catalog/CreateProduct");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Name\"", html);
        Assert.Contains("name=\"CategoryId\"", html);
        Assert.DoesNotContain("name=\"InitialSku\"", html);
        Assert.Contains("id=\"InitialSku\"", html);
        Assert.Contains("disabled", html);
        Assert.Contains("يتم توليد رمز المنتج (SKU) تلقائيًا بواسطة النظام ولا يمكن إدخاله يدويًا.", html);
        Assert.Contains("name=\"InitialSellingPrice\"", html);
        Assert.Contains("name=\"InitialBaseUnitId\"", html);
        Assert.Contains("name=\"AdditionalVariants[0].BaseUnitId\"", html);
        Assert.Contains("أنشئ وحدة قياس مفعّلة واحدة على الأقل قبل إضافة متغير للمنتج.", html);
        Assert.Contains("name=\"InitialBarcode\"", html);
        Assert.Contains("name=\"InitialSize\"", html);
        Assert.Contains("name=\"InitialColor\"", html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Contains("Clothing", html);
    }

    [Fact]
    public async Task CreateProductPostWithoutAntiforgeryIsRejected()
    {
        using var client = CreateClient();
        using var response = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Shirt",
            ["CategoryId"] = Guid.NewGuid().ToString(),
            ["InitialSellingPrice"] = "100"
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Catalog.CreateProductCalls);
    }

    [Fact]
    public async Task CreateProductPostWithInvalidModelShowsValidationAndDoesNotCallUseCase()
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Catalog/CreateProduct");
        using var response = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = string.Empty,
            ["CategoryId"] = string.Empty,
            ["InitialSellingPrice"] = string.Empty,
            ["__RequestVerificationToken"] = token
        }));
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("اسم المنتج مطلوب", html);
        Assert.Contains("اختر فئة", html);
        Assert.Contains("سعر البيع مطلوب", html);
        Assert.Contains("برجاء اختيار وحدة قياس أساسية للمتغير.", html);
        Assert.Empty(_factory.Catalog.CreateProductCalls);
    }

    [Fact]
    public async Task CreateProductPostMapsSkuConflictToLocalizedFieldError()
    {
        var categoryId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(categoryId, "Clothing", null, null));
        _factory.Catalog.Units.Add(new UnitOfMeasureResult(unitId, "Piece", "pc", false, true));
        _factory.Catalog.NextCreateResult = CatalogResult<Guid>.Conflict("SkuConflict", "Sku", "conflict");

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Catalog/CreateProduct");
        using var response = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Shirt",
            ["CategoryId"] = categoryId.ToString(),
            ["InitialSku"] = "SKU-DUP",
            ["InitialSellingPrice"] = "100",
            ["InitialBaseUnitId"] = unitId.ToString(),
            ["__RequestVerificationToken"] = token
        }));
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("رمز المنتج مستخدم بالفعل في الكتالوج", html);
        Assert.Contains("id=\"InitialSku-error\"", html);
        Assert.Single(_factory.Catalog.CreateProductCalls);
    }

    [Fact]
    public async Task CreateProductPostSuccessRedirectsToDetailsAndMapsInput()
    {
        var categoryId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(categoryId, "Clothing", null, null));
        _factory.Catalog.Units.Add(new UnitOfMeasureResult(unitId, "Piece", "pc", false, true));

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Catalog/CreateProduct");
        using var response = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Shirt",
            ["Description"] = "  ",
            ["CategoryId"] = categoryId.ToString(),
            ["InitialSku"] = "SKU-1",
            ["InitialSellingPrice"] = "100.50",
            ["__Invariant"] = "InitialSellingPrice",
            ["InitialBaseUnitId"] = unitId.ToString(),
            ["InitialBarcode"] = " ",
            ["InitialSize"] = "M",
            ["InitialColor"] = "Blue",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var created = Assert.Single(_factory.Catalog.CreateProductCalls);
        Assert.Equal("Shirt", created.Name);
        Assert.Equal(categoryId, created.CategoryId);
        Assert.Null(created.Description);
        Assert.Null(created.BrandId);
        var variant = Assert.Single(created.InitialVariants);
        Assert.Null(variant.Sku);
        Assert.Equal(100.50m, variant.SellingPrice);
        Assert.Equal(unitId, variant.BaseUnitId);
        Assert.Null(variant.Barcode);
        Assert.Equal("M", variant.Size);
        Assert.Equal("Blue", variant.Color);
        Assert.StartsWith("/Catalog/Details/", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task ProductAndVariantStatusPostsCallUseCasesAndRedirect()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId, "Polo", null, Guid.NewGuid(), "Clothing", null, null, true,
            [new CatalogVariantResult(variantId, "SKU-1", 100m, null, null, null, true)]));

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, $"/Catalog/Details/{productId}");

        using var deactivateProduct = await client.PostAsync($"/Catalog/DeactivateProduct/{productId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, deactivateProduct.StatusCode);
        Assert.Equal($"/Catalog/Details/{productId}", deactivateProduct.Headers.Location!.OriginalString);
        Assert.Equal(productId, _factory.Catalog.DeactivatedProductIds.Single());

        using var activateProduct = await client.PostAsync($"/Catalog/ActivateProduct/{productId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, activateProduct.StatusCode);
        Assert.Equal(productId, _factory.Catalog.ActivatedProductIds.Single());

        using var deactivateVariant = await client.PostAsync($"/Catalog/DeactivateVariant?productId={productId}&variantId={variantId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, deactivateVariant.StatusCode);
        Assert.Equal(variantId, _factory.Catalog.DeactivatedVariantIds.Single());

        using var activateVariant = await client.PostAsync($"/Catalog/ActivateVariant?productId={productId}&variantId={variantId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, activateVariant.StatusCode);
        Assert.Equal(variantId, _factory.Catalog.ActivatedVariantIds.Single());
    }

    [Fact]
    public async Task EditProductAndEditVariantPostsMapInputsAndRedirect()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(categoryId, "Clothing", null, null));
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId, "Polo", "Pique", categoryId, "Clothing", null, null, true,
            [new CatalogVariantResult(variantId, "SKU-1", 100m, "BAR-1", "M", "Blue", true)]));

        using var client = CreateClient();

        using var editProductGet = await client.GetAsync($"/Catalog/EditProduct/{productId}");
        var editProductHtml = WebUtility.HtmlDecode(await editProductGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, editProductGet.StatusCode);
        Assert.Contains("value=\"Polo\"", editProductHtml);
        Assert.Contains("Pique", editProductHtml);

        var productToken = await GetAntiforgeryTokenAsync(client, $"/Catalog/EditProduct/{productId}");
        using var editProductPost = await client.PostAsync("/Catalog/EditProduct", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProductId"] = productId.ToString(),
            ["Name"] = "Winter Polo",
            ["Description"] = "Heavy",
            ["CategoryId"] = categoryId.ToString(),
            ["BrandId"] = string.Empty,
            ["IsActive"] = "true",
            ["__RequestVerificationToken"] = productToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, editProductPost.StatusCode);
        var updateProduct = Assert.Single(_factory.Catalog.UpdateProductCalls);
        Assert.Equal("Winter Polo", updateProduct.Name);
        Assert.Equal("Heavy", updateProduct.Description);
        Assert.Null(updateProduct.BrandId);

        using var editVariantGet = await client.GetAsync($"/Catalog/EditVariant?productId={productId}&variantId={variantId}");
        var editVariantHtml = WebUtility.HtmlDecode(await editVariantGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, editVariantGet.StatusCode);
        Assert.DoesNotContain("name=\"Sku\"", editVariantHtml);
        Assert.Contains("value=\"SKU-1\"", editVariantHtml);
        Assert.Contains("رمز المنتج (SKU) ثابت يتم توليده بواسطة النظام ولا يمكن تعديله.", editVariantHtml);
        Assert.Contains("value=\"BAR-1\"", editVariantHtml);

        var variantToken = await GetAntiforgeryTokenAsync(client, $"/Catalog/EditVariant?productId={productId}&variantId={variantId}");
        using var editVariantPost = await client.PostAsync("/Catalog/EditVariant", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProductId"] = productId.ToString(),
            ["VariantId"] = variantId.ToString(),
            ["ProductName"] = "Polo",
            ["IsActive"] = "true",
            ["Sku"] = "SKU-1-REV",
            ["SellingPrice"] = "149.95",
            ["__Invariant"] = "SellingPrice",
            ["Barcode"] = string.Empty,
            ["Size"] = "L",
            ["Color"] = "Green",
            ["__RequestVerificationToken"] = variantToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, editVariantPost.StatusCode);
        var updateVariant = Assert.Single(_factory.Catalog.UpdateVariantCalls);
        Assert.Equal("SKU-1", updateVariant.Sku);
        Assert.Equal(149.95m, updateVariant.SellingPrice);
        Assert.Null(updateVariant.Barcode);
        Assert.Equal("L", updateVariant.Size);
        Assert.Equal("Green", updateVariant.Color);
    }

    [Fact]
    public async Task CategoryAndBrandPagesRenderAndCallUseCases()
    {
        var parentId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(parentId, "Clothing", null, null));
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(categoryId, "Shirts", parentId, "Clothing"));
        _factory.Catalog.Brands.Add(new CatalogBrandResult(Guid.NewGuid(), "Example Brand"));

        using var client = CreateClient();

        using var categoriesGet = await client.GetAsync("/Catalog/Categories");
        var categoriesHtml = WebUtility.HtmlDecode(await categoriesGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, categoriesGet.StatusCode);
        Assert.Contains("Shirts", categoriesHtml);
        Assert.Contains("Clothing", categoriesHtml);
        Assert.Contains("إنشاء فئة", categoriesHtml);

        var createCategoryToken = await GetAntiforgeryTokenAsync(client, "/Catalog/Categories");
        using var createCategory = await client.PostAsync("/Catalog/CreateCategory", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewCategoryName"] = "Outerwear",
            ["NewParentCategoryId"] = parentId.ToString(),
            ["__RequestVerificationToken"] = createCategoryToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, createCategory.StatusCode);
        var createdCategory = Assert.Single(_factory.Catalog.CreateCategoryCalls);
        Assert.Equal("Outerwear", createdCategory.Name);
        Assert.Equal(parentId, createdCategory.ParentId);

        using var renameCategory = await client.PostAsync($"/Catalog/RenameCategory/{categoryId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["name"] = "Dress Shirts",
            ["__RequestVerificationToken"] = createCategoryToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, renameCategory.StatusCode);
        var renamed = Assert.Single(_factory.Catalog.RenameCategoryCalls);
        Assert.Equal(categoryId, renamed.CategoryId);
        Assert.Equal("Dress Shirts", renamed.Name);

        using var brandsGet = await client.GetAsync("/Catalog/Brands");
        var brandsHtml = WebUtility.HtmlDecode(await brandsGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, brandsGet.StatusCode);
        Assert.Contains("Example Brand", brandsHtml);
        Assert.Contains("إنشاء علامة تجارية", brandsHtml);

        var createBrandToken = await GetAntiforgeryTokenAsync(client, "/Catalog/Brands");
        using var createBrand = await client.PostAsync("/Catalog/CreateBrand", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewBrandName"] = "New Brand",
            ["__RequestVerificationToken"] = createBrandToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, createBrand.StatusCode);
        Assert.Equal("New Brand", Assert.Single(_factory.Catalog.CreateBrandCalls));
    }

    [Fact]
    public async Task CreateProductPostSupportsMultipleInitialVariants()
    {
        var categoryId = Guid.NewGuid();
        var pieceUnitId = Guid.NewGuid();
        var boxUnitId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(categoryId, "Clothing", null, null));
        _factory.Catalog.Units.Add(new UnitOfMeasureResult(pieceUnitId, "Piece", "pc", false, true));
        _factory.Catalog.Units.Add(new UnitOfMeasureResult(boxUnitId, "Box", "bx", false, true));

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Catalog/CreateProduct");

        using var missingAdditionalUnit = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
        {
            new("Name", "Oxford Shirt"),
            new("CategoryId", categoryId.ToString()),
            new("InitialSellingPrice", "250.00"),
            new("__Invariant", "InitialSellingPrice"),
            new("InitialBaseUnitId", pieceUnitId.ToString()),
            new("AdditionalVariants[0].SellingPrice", "265.00"),
            new("__Invariant", "AdditionalVariants[0].SellingPrice"),
            new("__RequestVerificationToken", token)
        }));
        var missingUnitHtml = WebUtility.HtmlDecode(await missingAdditionalUnit.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, missingAdditionalUnit.StatusCode);
        Assert.Contains("برجاء اختيار وحدة قياس أساسية للمتغير.", missingUnitHtml);
        Assert.Contains("name=\"AdditionalVariants[0].BaseUnitId\"", missingUnitHtml);
        Assert.Empty(_factory.Catalog.CreateProductCalls);

        using var response = await client.PostAsync("/Catalog/CreateProduct", new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
        {
            new("Name", "Oxford Shirt"),
            new("CategoryId", categoryId.ToString()),
            new("InitialSku", "OX-M-WHT"),
            new("InitialSellingPrice", "250.00"),
            new("__Invariant", "InitialSellingPrice"),
            new("InitialBaseUnitId", pieceUnitId.ToString()),
            new("InitialSize", "M"),
            new("InitialColor", "White"),
            new("AdditionalVariants[0].Sku", "OX-L-BLU"),
            new("AdditionalVariants[0].SellingPrice", "265.00"),
            new("__Invariant", "AdditionalVariants[0].SellingPrice"),
            new("AdditionalVariants[0].BaseUnitId", boxUnitId.ToString()),
            new("AdditionalVariants[0].Size", "L"),
            new("AdditionalVariants[0].Color", "Blue"),
            new("__RequestVerificationToken", token)
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var created = Assert.Single(_factory.Catalog.CreateProductCalls);
        Assert.Equal(2, created.InitialVariants.Count);
        Assert.Null(created.InitialVariants[0].Sku);
        Assert.Equal(250.00m, created.InitialVariants[0].SellingPrice);
        Assert.Equal(pieceUnitId, created.InitialVariants[0].BaseUnitId);
        Assert.Null(created.InitialVariants[1].Sku);
        Assert.Equal(265.00m, created.InitialVariants[1].SellingPrice);
        Assert.Equal(boxUnitId, created.InitialVariants[1].BaseUnitId);
        Assert.Equal("L", created.InitialVariants[1].Size);
        Assert.Equal("Blue", created.InitialVariants[1].Color);
    }

    [Fact]
    public async Task AddVariantPageRequiresBaseUnitAndMapsSelectedUnit()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var pieceUnitId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId,
            "Polo",
            null,
            Guid.NewGuid(),
            "Clothing",
            null,
            null,
            true,
            [new CatalogVariantResult(variantId, "SKU-POLO", 180m, null, "L", "Navy", true)]));

        using var client = CreateClient();

        using var getEmptyUnits = await client.GetAsync($"/Catalog/AddVariant?productId={productId}");
        var emptyUnitsHtml = WebUtility.HtmlDecode(await getEmptyUnits.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, getEmptyUnits.StatusCode);
        Assert.Contains("name=\"BaseUnitId\"", emptyUnitsHtml);
        Assert.Contains("أنشئ وحدة قياس مفعّلة واحدة على الأقل قبل إضافة متغير للمنتج.", emptyUnitsHtml);

        _factory.Catalog.Units.Add(new UnitOfMeasureResult(pieceUnitId, "Piece", "pc", false, true));

        var token = await GetAntiforgeryTokenAsync(client, $"/Catalog/AddVariant?productId={productId}");
        using var missingUnitPost = await client.PostAsync("/Catalog/AddVariant", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProductId"] = productId.ToString(),
            ["ProductName"] = "Polo",
            ["SellingPrice"] = "210.00",
            ["__Invariant"] = "SellingPrice",
            ["__RequestVerificationToken"] = token
        }));
        var missingUnitHtml = WebUtility.HtmlDecode(await missingUnitPost.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, missingUnitPost.StatusCode);
        Assert.Contains("برجاء اختيار وحدة قياس أساسية للمتغير.", missingUnitHtml);
        Assert.Contains("Piece (pc)", missingUnitHtml);
        Assert.Empty(_factory.Catalog.AddVariantCalls);

        using var validPost = await client.PostAsync("/Catalog/AddVariant", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProductId"] = productId.ToString(),
            ["ProductName"] = "Polo",
            ["SellingPrice"] = "210.00",
            ["__Invariant"] = "SellingPrice",
            ["BaseUnitId"] = pieceUnitId.ToString(),
            ["Size"] = "XL",
            ["Color"] = "Black",
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, validPost.StatusCode);
        Assert.Equal($"/Catalog/Details/{productId}", validPost.Headers.Location!.OriginalString);
        var call = Assert.Single(_factory.Catalog.AddVariantCalls);
        Assert.Equal(productId, call.ProductId);
        Assert.Equal(pieceUnitId, call.Input.BaseUnitId);
        Assert.Equal(210.00m, call.Input.SellingPrice);
        Assert.Equal("XL", call.Input.Size);
        Assert.Equal("Black", call.Input.Color);
    }

    [Fact]
    public async Task DedicatedCategoryAndBrandCreateEditPagesRenderAndSave()
    {
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(parentId, "Clothing", null, null));
        _factory.Catalog.Categories.Add(new CatalogCategoryResult(childId, "Shirts", parentId, "Clothing"));

        using var client = CreateClient();

        using var createCategoryGet = await client.GetAsync($"/Catalog/CreateCategory?parentCategoryId={parentId}");
        var createCategoryHtml = WebUtility.HtmlDecode(await createCategoryGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, createCategoryGet.StatusCode);
        Assert.Contains("name=\"NewCategoryName\"", createCategoryHtml);
        Assert.Contains("name=\"NewParentCategoryId\"", createCategoryHtml);

        using var editCategoryGet = await client.GetAsync($"/Catalog/EditCategory/{childId}");
        var editCategoryHtml = WebUtility.HtmlDecode(await editCategoryGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, editCategoryGet.StatusCode);
        Assert.Contains("value=\"Shirts\"", editCategoryHtml);
        Assert.Contains("Clothing", editCategoryHtml);

        var editToken = await GetAntiforgeryTokenAsync(client, $"/Catalog/EditCategory/{childId}");
        using var editCategoryPost = await client.PostAsync("/Catalog/EditCategory", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["CategoryId"] = childId.ToString(),
            ["Name"] = "Formal Shirts",
            ["ParentCategoryName"] = "Clothing",
            ["__RequestVerificationToken"] = editToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, editCategoryPost.StatusCode);
        Assert.Equal("/Catalog/Categories", editCategoryPost.Headers.Location!.OriginalString);
        var updated = Assert.Single(_factory.Catalog.RenameCategoryCalls);
        Assert.Equal(childId, updated.CategoryId);
        Assert.Equal("Formal Shirts", updated.Name);

        using var missingCategory = await client.GetAsync($"/Catalog/EditCategory/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missingCategory.StatusCode);

        using var createBrandGet = await client.GetAsync("/Catalog/CreateBrand");
        var createBrandHtml = WebUtility.HtmlDecode(await createBrandGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, createBrandGet.StatusCode);
        Assert.Contains("name=\"NewBrandName\"", createBrandHtml);
    }

    [Fact]
    public async Task EditBrandPageRendersUpdatesAndMapsValidationAndConflicts()
    {
        var brandId = Guid.NewGuid();
        var otherBrandId = Guid.NewGuid();
        _factory.Catalog.Brands.Add(new CatalogBrandResult(brandId, "Alpha Brand"));
        _factory.Catalog.Brands.Add(new CatalogBrandResult(otherBrandId, "Beta Brand"));

        using var client = CreateClient();

        using var brandsGet = await client.GetAsync("/Catalog/Brands");
        var brandsHtml = WebUtility.HtmlDecode(await brandsGet.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, brandsGet.StatusCode);
        Assert.Contains($"/Catalog/EditBrand/{brandId}", brandsHtml);

        using var editGetAr = await client.GetAsync($"/Catalog/EditBrand/{brandId}");
        var editHtmlAr = WebUtility.HtmlDecode(await editGetAr.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, editGetAr.StatusCode);
        Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", editHtmlAr, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("تعديل العلامة التجارية", editHtmlAr);
        Assert.Contains("value=\"Alpha Brand\"", editHtmlAr);

        using var editGetEnRequest = new HttpRequestMessage(HttpMethod.Get, $"/Catalog/EditBrand/{brandId}");
        editGetEnRequest.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var editGetEn = await client.SendAsync(editGetEnRequest);
        var editHtmlEn = WebUtility.HtmlDecode(await editGetEn.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, editGetEn.StatusCode);
        Assert.Contains("Edit brand", editHtmlEn);

        using var missing = await client.GetAsync($"/Catalog/EditBrand/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var token = await GetAntiforgeryTokenAsync(client, $"/Catalog/EditBrand/{brandId}");

        using var blankPost = await client.PostAsync("/Catalog/EditBrand", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["BrandId"] = brandId.ToString(),
            ["Name"] = "   ",
            ["__RequestVerificationToken"] = token
        }));
        var blankHtml = WebUtility.HtmlDecode(await blankPost.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, blankPost.StatusCode);
        Assert.Contains("اسم العلامة التجارية مطلوب", blankHtml);
        Assert.Empty(_factory.Catalog.RenameBrandCalls);

        using var duplicatePost = await client.PostAsync("/Catalog/EditBrand", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["BrandId"] = brandId.ToString(),
            ["Name"] = "  beta brand  ",
            ["__RequestVerificationToken"] = token
        }));
        var duplicateHtml = WebUtility.HtmlDecode(await duplicatePost.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, duplicatePost.StatusCode);
        Assert.Contains("اسم العلامة التجارية مستخدم بالفعل", duplicateHtml);
        Assert.Contains("id=\"Name-error\"", duplicateHtml);

        using var retainOwnPost = await client.PostAsync("/Catalog/EditBrand", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["BrandId"] = brandId.ToString(),
            ["Name"] = "ALPHA BRAND",
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, retainOwnPost.StatusCode);
        Assert.Equal("/Catalog/Brands", retainOwnPost.Headers.Location!.OriginalString);

        using var renamePost = await client.PostAsync("/Catalog/EditBrand", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["BrandId"] = brandId.ToString(),
            ["Name"] = "  Alpha   Renamed  ",
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, renamePost.StatusCode);
        Assert.Equal("/Catalog/Brands", renamePost.Headers.Location!.OriginalString);
        Assert.Equal("Alpha   Renamed", _factory.Catalog.Brands.Single(b => b.Id == brandId).Name);
    }

    private HttpClient CreateClient(bool admin = true, bool authenticated = true)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        if (!authenticated)
        {
            return client;
        }

        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Catalog-Test-User", "catalog-user");
        if (admin)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Catalog-Test-Role", "Admin");
        }

        return client;
    }

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, $"The page '{path}' must contain an antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}

public sealed class CatalogUiWebApplicationFactory : WebApplicationFactory<Program>
{
    public RecordingCatalogUseCases Catalog { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Server=127.0.0.1,1;Database=CatalogUi_NoDatabase;Integrated Security=True;TrustServerCertificate=True"
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<ICatalogUseCases>();
            services.AddSingleton<ICatalogUseCases>(Catalog);
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = CatalogHeaderAuthHandler.SchemeName;
                options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                options.DefaultForbidScheme = CatalogHeaderAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, CatalogHeaderAuthHandler>(CatalogHeaderAuthHandler.SchemeName, _ => { });
        });
    }
}

public sealed class CatalogHeaderAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "CatalogUiTest";
    public const string UserHeader = "X-Catalog-Test-User";
    public const string RoleHeader = "X-Catalog-Test-Role";

    public CatalogHeaderAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var userName))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "catalog-user"),
            new(ClaimTypes.Name, userName.ToString())
        };

        if (Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, ClaimTypes.Name, ClaimTypes.Role);
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}

public sealed class RecordingCatalogUseCases : ICatalogUseCases
{
    public List<CatalogProductResult> Products { get; } = [];
    public List<CatalogCategoryResult> Categories { get; } = [];
    public List<CatalogBrandResult> Brands { get; } = [];
    public List<UnitOfMeasureResult> Units { get; } = [];
    public List<CreateProductInput> CreateProductCalls { get; } = [];
    public List<UpdateProductInput> UpdateProductCalls { get; } = [];
    public List<(Guid ProductId, CreateVariantInput Input)> AddVariantCalls { get; } = [];
    public List<UpdateVariantInput> UpdateVariantCalls { get; } = [];
    public List<(string Name, Guid? ParentId)> CreateCategoryCalls { get; } = [];
    public List<(Guid CategoryId, string Name)> RenameCategoryCalls { get; } = [];
    public List<Guid> DeleteCategoryCalls { get; } = [];
    public List<string> CreateBrandCalls { get; } = [];
    public List<(Guid BrandId, string Name)> RenameBrandCalls { get; } = [];
    public List<Guid> DeleteBrandCalls { get; } = [];
    public List<Guid> ActivatedProductIds { get; } = [];
    public List<Guid> DeactivatedProductIds { get; } = [];
    public List<Guid> ActivatedVariantIds { get; } = [];
    public List<Guid> DeactivatedVariantIds { get; } = [];
    public CatalogSearchCriteria? LastSearchCriteria { get; private set; }
    public CatalogResult<Guid>? NextCreateResult { get; set; }

    public void Reset()
    {
        Products.Clear();
        Categories.Clear();
        Brands.Clear();
        Units.Clear();
        CreateProductCalls.Clear();
        UpdateProductCalls.Clear();
        AddVariantCalls.Clear();
        UpdateVariantCalls.Clear();
        CreateCategoryCalls.Clear();
        RenameCategoryCalls.Clear();
        DeleteCategoryCalls.Clear();
        CreateBrandCalls.Clear();
        RenameBrandCalls.Clear();
        DeleteBrandCalls.Clear();
        ActivatedProductIds.Clear();
        DeactivatedProductIds.Clear();
        ActivatedVariantIds.Clear();
        DeactivatedVariantIds.Clear();
        LastSearchCriteria = null;
        NextCreateResult = null;
    }

    public Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default)
    {
        CreateProductCalls.Add(input);
        if (NextCreateResult is not null)
        {
            var result = NextCreateResult;
            NextCreateResult = null;
            return Task.FromResult(result);
        }

        var productId = Guid.NewGuid();
        var categoryName = Categories.SingleOrDefault(category => category.Id == input.CategoryId)?.Name ?? string.Empty;
        var brandName = input.BrandId.HasValue
            ? Brands.SingleOrDefault(brand => brand.Id == input.BrandId.Value)?.Name
            : null;
        var variants = input.InitialVariants
            .Select(variant => new CatalogVariantResult(
                Guid.NewGuid(),
                string.IsNullOrWhiteSpace(variant.Sku) ? $"SKU-{Guid.NewGuid():D}" : variant.Sku.Trim(),
                variant.SellingPrice,
                variant.Barcode,
                variant.Size,
                variant.Color,
                true))
            .ToList();
        Products.Add(new CatalogProductResult(
            productId,
            input.Name,
            input.Description,
            input.CategoryId,
            categoryName,
            input.BrandId,
            brandName,
            true,
            variants));
        return Task.FromResult(CatalogResult<Guid>.Success(productId));
    }

    public Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var product = Products.SingleOrDefault(candidate => candidate.Id == productId);
        return Task.FromResult(product is null
            ? CatalogResult<CatalogProductResult>.NotFound("ProductNotFound")
            : CatalogResult<CatalogProductResult>.Success(product));
    }

    public Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default)
    {
        UpdateProductCalls.Add(input);
        var index = Products.FindIndex(product => product.Id == input.ProductId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("ProductNotFound"));
        }

        var categoryName = Categories.SingleOrDefault(category => category.Id == input.CategoryId)?.Name ?? Products[index].CategoryName;
        var brandName = input.BrandId.HasValue
            ? Brands.SingleOrDefault(brand => brand.Id == input.BrandId.Value)?.Name
            : null;
        Products[index] = Products[index] with
        {
            Name = input.Name.Trim(),
            Description = input.Description,
            CategoryId = input.CategoryId,
            CategoryName = categoryName,
            BrandId = input.BrandId,
            BrandName = brandName
        };
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        ActivatedProductIds.Add(productId);
        return SetProductActiveAsync(productId, true);
    }

    public Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        DeactivatedProductIds.Add(productId);
        return SetProductActiveAsync(productId, false);
    }

    public Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default)
    {
        AddVariantCalls.Add((productId, input));
        var index = Products.FindIndex(product => product.Id == productId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult<Guid>.NotFound("ProductNotFound"));
        }

        var variantId = Guid.NewGuid();
        var variants = Products[index].Variants.ToList();
        variants.Add(new CatalogVariantResult(
            variantId,
            string.IsNullOrWhiteSpace(input.Sku) ? $"SKU-{Guid.NewGuid():D}" : input.Sku.Trim(),
            input.SellingPrice,
            input.Barcode,
            input.Size,
            input.Color,
            true));
        Products[index] = Products[index] with { Variants = variants };
        return Task.FromResult(CatalogResult<Guid>.Success(variantId));
    }

    public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        var product = Products.SingleOrDefault(candidate => candidate.Id == productId);
        if (product is null)
        {
            return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("ProductNotFound"));
        }

        var variant = product.Variants.SingleOrDefault(candidate => candidate.Id == variantId);
        return Task.FromResult(variant is null
            ? CatalogResult<CatalogVariantDetailResult>.NotFound("VariantNotFound")
            : CatalogResult<CatalogVariantDetailResult>.Success(new CatalogVariantDetailResult(
                variant.Id,
                product.Id,
                product.Name,
                product.IsActive,
                variant.Sku,
                variant.SellingPrice,
                variant.Barcode,
                variant.Size,
                variant.Color,
                variant.IsActive)));
    }

    public Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default)
    {
        UpdateVariantCalls.Add(input);
        var productIndex = Products.FindIndex(product => product.Id == input.ProductId);
        if (productIndex < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("ProductNotFound"));
        }

        var variants = Products[productIndex].Variants.ToList();
        var variantIndex = variants.FindIndex(variant => variant.Id == input.VariantId);
        if (variantIndex < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("VariantNotFound"));
        }

        variants[variantIndex] = variants[variantIndex] with
        {
            Sku = input.Sku.Trim(),
            SellingPrice = input.SellingPrice,
            Barcode = input.Barcode,
            Size = input.Size,
            Color = input.Color
        };
        Products[productIndex] = Products[productIndex] with { Variants = variants };
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        ActivatedVariantIds.Add(variantId);
        return SetVariantActiveAsync(productId, variantId, true);
    }

    public Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        DeactivatedVariantIds.Add(variantId);
        return SetVariantActiveAsync(productId, variantId, false);
    }

    public Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default)
    {
        CreateCategoryCalls.Add((name, parentCategoryId));
        var id = Guid.NewGuid();
        var parentName = parentCategoryId.HasValue
            ? Categories.SingleOrDefault(category => category.Id == parentCategoryId.Value)?.Name
            : null;
        Categories.Add(new CatalogCategoryResult(id, name.Trim(), parentCategoryId, parentName));
        return Task.FromResult(CatalogResult<Guid>.Success(id));
    }

    public Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default)
    {
        RenameCategoryCalls.Add((categoryId, name));
        var index = Categories.FindIndex(category => category.Id == categoryId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("CategoryNotFound"));
        }

        Categories[index] = Categories[index] with { Name = name.Trim() };
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        DeleteCategoryCalls.Add(categoryId);
        var index = Categories.FindIndex(category => category.Id == categoryId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("CategoryNotFound"));
        }

        if (Products.Any(product => product.CategoryId == categoryId))
        {
            return Task.FromResult(CatalogResult.Conflict(
                "CategoryInUse",
                nameof(categoryId),
                "This Category cannot be deleted because it is referenced by one or more products."));
        }

        if (Categories.Any(category => category.ParentCategoryId == categoryId))
        {
            return Task.FromResult(CatalogResult.Conflict(
                "CategoryHasSubcategories",
                nameof(categoryId),
                "This Category cannot be deleted because it has existing subcategories."));
        }

        Categories.RemoveAt(index);
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success(Categories.ToList()));

    public Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default)
    {
        CreateBrandCalls.Add(name);
        var id = Guid.NewGuid();
        Brands.Add(new CatalogBrandResult(id, name.Trim()));
        return Task.FromResult(CatalogResult<Guid>.Success(id));
    }

    public Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default)
    {
        RenameBrandCalls.Add((brandId, name));
        var index = Brands.FindIndex(brand => brand.Id == brandId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("BrandNotFound"));
        }

        var trimmed = name.Trim();
        var exists = Brands.Any(brand => brand.Id != brandId
            && brand.Name.Trim().Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        if (exists)
        {
            return Task.FromResult(CatalogResult.Conflict("BrandNameConflict", "name", "The Brand Name is already used."));
        }

        Brands[index] = Brands[index] with { Name = trimmed };
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default)
    {
        DeleteBrandCalls.Add(brandId);
        var index = Brands.FindIndex(brand => brand.Id == brandId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("BrandNotFound"));
        }

        if (Products.Any(product => product.BrandId == brandId))
        {
            return Task.FromResult(CatalogResult.Conflict(
                "BrandInUse",
                nameof(brandId),
                "This Brand cannot be deleted because it is referenced by one or more products."));
        }

        Brands.RemoveAt(index);
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success(Brands.ToList()));

    public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        LastSearchCriteria = criteria;
        return Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Success(Products.ToList()));
    }

    public Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(CatalogSearchCriteria criteria, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        LastSearchCriteria = criteria;
        var all = Products.ToList();
        var items = all.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult(CatalogResult<CatalogPagedSearchResult>.Success(new CatalogPagedSearchResult(
            items,
            all.Count,
            pageNumber,
            pageSize,
            all.Count(p => p.IsActive),
            all.Count(p => !p.IsActive),
            all.Sum(p => p.Variants.Count))));
    }

    private Task<CatalogResult> SetProductActiveAsync(Guid productId, bool isActive)
    {
        var index = Products.FindIndex(product => product.Id == productId);
        if (index < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("ProductNotFound"));
        }

        Products[index] = Products[index] with { IsActive = isActive };
        return Task.FromResult(CatalogResult.Success());
    }

    private Task<CatalogResult> SetVariantActiveAsync(Guid productId, Guid variantId, bool isActive)
    {
        var productIndex = Products.FindIndex(product => product.Id == productId);
        if (productIndex < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("ProductNotFound"));
        }

        var variants = Products[productIndex].Variants.ToList();
        var variantIndex = variants.FindIndex(variant => variant.Id == variantId);
        if (variantIndex < 0)
        {
            return Task.FromResult(CatalogResult.NotFound("VariantNotFound"));
        }

        variants[variantIndex] = variants[variantIndex] with { IsActive = isActive };
        Products[productIndex] = Products[productIndex] with { Variants = variants };
        return Task.FromResult(CatalogResult.Success());
    }

    public Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success(
            includeInactive ? Units.ToList() : Units.Where(unit => unit.IsActive).ToList()));
    public Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));
}
