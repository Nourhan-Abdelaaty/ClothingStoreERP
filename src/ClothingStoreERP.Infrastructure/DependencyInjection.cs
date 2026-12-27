using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Application.Expenses;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Reports;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Catalog;
using ClothingStoreERP.Infrastructure.Dashboard;
using ClothingStoreERP.Infrastructure.Expenses;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Purchasing;
using ClothingStoreERP.Infrastructure.Reports;
using ClothingStoreERP.Infrastructure.Sales;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClothingStoreERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

        services.AddMemoryCache();

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 1;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireDigit = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 0;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddScoped<InitialAdminProvisioner>();
        services.AddScoped<IInitialAdminSetupWorkflow>(provider =>
            provider.GetRequiredService<InitialAdminProvisioner>());
        services.AddScoped<IAuthenticationWorkflow, IdentityAuthenticationWorkflow>();
        services.AddScoped<IUserManagementWorkflow, IdentityUserManagementWorkflow>();
        services.AddScoped<IRoleManagementWorkflow, IdentityRoleManagementWorkflow>();
        services.AddScoped<IScreenPermissionService, ScreenPermissionService>();
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<ICatalogUseCases, CatalogUseCases>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IInventoryStore, InventoryStore>();
        services.AddScoped<IInventoryUseCases, InventoryUseCases>();
        services.AddScoped<IDefaultWarehouseSetupWorkflow, DefaultWarehouseProvisioner>();
        services.AddScoped<IPurchasingStore, PurchasingStore>();
        services.AddScoped<IPurchasingUseCases, PurchasingUseCases>();
        services.AddScoped<ISalesStore, SalesStore>();
        services.AddScoped<ISalesUseCases, SalesUseCases>();
        services.AddScoped<AccountingPostingEngine>();
        services.AddScoped<IAccountingPostingEngine>(provider =>
            provider.GetRequiredService<AccountingPostingEngine>());
        services.AddScoped<IAccountingStore, AccountingStore>();
        services.AddScoped<IAccountingUseCases, AccountingUseCases>();
        services.AddScoped<IAccountingSeedProvisioner, AccountingSeedProvisioner>();
        services.AddScoped<IAccountingIntegrationSetupWorkflow, AccountingIntegrationSetupWorkflow>();
        services.AddScoped<IDashboardStore, DashboardStore>();
        services.AddScoped<IDashboardUseCases, DashboardUseCases>();
        services.AddScoped<IExpenseStore, ExpenseStore>();
        services.AddScoped<IExpenseUseCases, ExpenseUseCases>();
        services.AddScoped<IReportsStore, ReportsStore>();
        services.AddScoped<IReportsUseCases, ReportsUseCases>();

        return services;
    }
}
