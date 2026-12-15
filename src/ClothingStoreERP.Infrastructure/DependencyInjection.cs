using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Infrastructure.Catalog;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 0;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole>()
            .AddSignInManager()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddScoped<InitialAdminProvisioner>();
        services.AddScoped<IInitialAdminSetupWorkflow>(provider =>
            provider.GetRequiredService<InitialAdminProvisioner>());
        services.AddScoped<IAuthenticationWorkflow, IdentityAuthenticationWorkflow>();
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<ICatalogUseCases, CatalogUseCases>();

        return services;
    }
}
