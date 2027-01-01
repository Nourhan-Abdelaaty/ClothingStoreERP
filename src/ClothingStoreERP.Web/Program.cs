using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Backups;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Localization;
using Microsoft.AspNetCore.Localization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("The 'DefaultConnection' connection string must be provided through secure external configuration.");
}

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddDatabaseBackups(connectionString, builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddScoped<ActiveUserCookieEvents>();
builder.Services
    .AddAuthentication(Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme)
    .AddCookie(Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme)
    .AddCookie(Microsoft.AspNetCore.Identity.IdentityConstants.TwoFactorRememberMeScheme, options =>
    {
        options.Cookie.Name = Microsoft.AspNetCore.Identity.IdentityConstants.TwoFactorRememberMeScheme;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
    });
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    options.ModelBinderProviders.Insert(0, new InvariantDecimalModelBinderProvider());
});
builder.Services.AddOptions<Microsoft.AspNetCore.Mvc.MvcOptions>()
    .Configure<Microsoft.Extensions.Localization.IStringLocalizer<ClothingStoreERP.Web.Resources.SharedResource>>(
        (options, localizer) =>
        {
            var messages = options.ModelBindingMessageProvider;
            messages.SetValueMustNotBeNullAccessor(value =>
                string.IsNullOrWhiteSpace(value)
                    ? localizer["Validation_ValueRequired"].Value
                    : localizer["Validation_ValueIsInvalid", value].Value);
            messages.SetValueIsInvalidAccessor(value =>
                localizer["Validation_ValueIsInvalid", value].Value);
            messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value =>
                localizer["Validation_ValueIsInvalid", value].Value);
            messages.SetAttemptedValueIsInvalidAccessor((value, fieldName) =>
                localizer["Validation_AttemptedValueIsInvalid", value, fieldName].Value);
            messages.SetMissingBindRequiredValueAccessor(fieldName =>
                localizer["Validation_FieldRequired", fieldName].Value);
            messages.SetValueMustBeANumberAccessor(fieldName =>
                localizer["Validation_ValueMustBeNumber", fieldName].Value);
            messages.SetNonPropertyValueMustBeANumberAccessor(() =>
                localizer["Validation_NonPropertyValueMustBeNumber"].Value);
        });
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(SupportedCultures.ArabicEgypt);
    options.SupportedCultures = new[]
    {
        SupportedCultures.ArabicEgypt,
        SupportedCultures.EnglishUnitedStates
    };
    options.SupportedUICultures = new[]
    {
        SupportedCultures.ArabicEgypt,
        SupportedCultures.EnglishUnitedStates
    };
    options.RequestCultureProviders = new List<IRequestCultureProvider>
    {
        new LanguageCookieRequestCultureProvider()
    };
});
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider, ScreenPermissionPolicyProvider>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, ScreenPermissionAuthorizationHandler>();
builder.Services.AddSingleton<ClothingStoreERP.Web.Services.IProductImageStorage, ClothingStoreERP.Web.Services.ProductImageStorage>();
builder.Services.AddSingleton<ClothingStoreERP.Web.Services.IProductExcelService, ClothingStoreERP.Web.Services.ProductExcelService>();
builder.Services.AddSingleton<ClothingStoreERP.Web.Services.IPurchasingExcelService, ClothingStoreERP.Web.Services.PurchasingExcelService>();
builder.Services.AddScoped<ClothingStoreERP.Application.Catalog.IProductImportUseCase, ClothingStoreERP.Application.Catalog.ProductImportUseCase>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Admin");
    });
});
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.Name = ".ClothingStoreERP.InitialSetup";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
    options.Cookie.MaxAge = TimeSpan.FromMinutes(30);
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, _) => await context.HttpContext.Response.WriteAsync(
        "Initial setup is temporarily unavailable.");
    options.AddPolicy("InitialSetup", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});
builder.Services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(5);
});
builder.Services.ConfigureApplicationCookie(options =>
{
    options.EventsType = typeof(ActiveUserCookieEvents);
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(1);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseMiddleware<InitialSetupSecurityHeadersMiddleware>();
app.UseHttpsRedirection();
app.UseRequestLocalization();
app.UseStaticFiles();
app.UseRouting();
app.UseStatusCodePagesWithReExecute("/Account/AccessDenied");
app.UseRateLimiter();
app.UseSession();
app.UseMiddleware<InitialSetupAuthorizationMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

public partial class Program { }
