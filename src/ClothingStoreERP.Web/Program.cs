using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Web.Authentication;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
{
    const string key = "ConnectionStrings:DefaultConnection";
    var configurationRoot =
        (Microsoft.Extensions.Configuration.IConfigurationRoot)builder.Configuration;

    string? lastProviderName = null;
    var providerIndex = 0;

    foreach (var provider in configurationRoot.Providers)
    {
        if (provider.TryGet(key, out var providerValue) && providerValue is not null)
        {
            var providerName = provider.GetType().FullName ?? provider.GetType().Name;

            if (provider is Microsoft.Extensions.Configuration.Json.JsonConfigurationProvider jsonProvider)
            {
                providerName += $" (file: {jsonProvider.Source.Path})";
            }

            Console.WriteLine(
                $"Development configuration provider [{providerIndex}] supplies {key}: {providerName}");

            lastProviderName = providerName;
        }

        providerIndex++;
    }

    if (lastProviderName is null)
    {
        Console.WriteLine($"No configuration provider supplies {key}.");
    }
    else
    {
        var resolvedConnectionString = builder.Configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(resolvedConnectionString))
        {
            Console.WriteLine(
                $"Effective provider: {lastProviderName}; connection string is empty.");
        }
        else
        {
            try
            {
                var parsedConnectionString =
                    new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(resolvedConnectionString);

                Console.WriteLine(
                    $"Effective provider: {lastProviderName}; " +
                    $"SQL Server: {parsedConnectionString.DataSource}; " +
                    $"Database: {parsedConnectionString.InitialCatalog}");
            }
            catch (ArgumentException)
            {
                Console.WriteLine(
                    $"Effective provider: {lastProviderName}; connection string could not be parsed.");
            }
        }
    }
}
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("The 'DefaultConnection' connection string must be provided through secure external configuration.");
}

builder.Services.AddInfrastructure(connectionString);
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
});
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
    options.IdleTimeout = TimeSpan.FromMinutes(5);
    options.Cookie.Name = ".ClothingStoreERP.InitialSetup";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
    options.Cookie.MaxAge = TimeSpan.FromMinutes(5);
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
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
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
