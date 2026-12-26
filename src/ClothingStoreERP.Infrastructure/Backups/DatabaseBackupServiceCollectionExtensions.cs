using ClothingStoreERP.Application.Backups;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.Infrastructure.Backups;

public static class DatabaseBackupServiceCollectionExtensions
{
    public static IServiceCollection AddDatabaseBackups(
        this IServiceCollection services,
        string connectionString,
        IConfiguration configuration,
        string contentRootPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);

        services.Configure<DatabaseBackupOptions>(
            configuration.GetSection(DatabaseBackupOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);

        var appDataDir = Path.Combine(contentRootPath, "App_Data");
        var defaultBackupDir = Path.Combine(appDataDir, "Backups");
        var defaultSettingsFile = Path.Combine(appDataDir, "database-backup-settings.json");
        var defaultManifestFile = Path.Combine(appDataDir, "database-backup-manifest.json");

        services.AddSingleton<IBackupSettingsStore>(provider =>
            new JsonBackupSettingsStore(
                provider.GetRequiredService<IOptions<DatabaseBackupOptions>>(),
                defaultSettingsFile));

        services.AddScoped<IDatabaseBackupService>(provider =>
            new SqlServerDatabaseBackupService(
                connectionString,
                defaultBackupDir,
                defaultManifestFile,
                provider.GetRequiredService<IBackupSettingsStore>(),
                provider.GetRequiredService<IOptions<DatabaseBackupOptions>>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<SqlServerDatabaseBackupService>>()));

        services.AddHostedService<DatabaseBackupBackgroundService>();

        return services;
    }
}
