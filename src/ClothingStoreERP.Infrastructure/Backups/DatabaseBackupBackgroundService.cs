using System.Globalization;
using ClothingStoreERP.Application.Backups;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Backups;

public sealed class DatabaseBackupBackgroundService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DatabaseBackupBackgroundService> _logger;

    public DatabaseBackupBackgroundService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<DatabaseBackupBackgroundService> logger)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Allow application startup to finish before checking backup schedule.
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAndRunScheduledBackupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error in scheduled database backup loop");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    internal async Task CheckAndRunScheduledBackupAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var settingsStore = scope.ServiceProvider.GetRequiredService<IBackupSettingsStore>();
        var backupService = scope.ServiceProvider.GetRequiredService<IDatabaseBackupService>();

        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.Enabled)
        {
            return;
        }

        if (!DatabaseBackupPathGuard.TryParseDailyRunTime(settings.DailyRunTime, out var scheduledTime))
        {
            return;
        }

        var localNow = _timeProvider.GetLocalNow();
        var todayKey = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (string.Equals(settings.LastScheduledRunDate, todayKey, StringComparison.Ordinal))
        {
            return;
        }

        var currentTime = TimeOnly.FromDateTime(localNow.DateTime);
        if (currentTime < scheduledTime)
        {
            return;
        }

        _logger.LogInformation("Starting scheduled database backup for {Date} (configured time {Time})",
            todayKey, settings.DailyRunTime);

        var result = await backupService.CreateBackupAsync(
            BackupTriggerType.Scheduled,
            createdBy: "System",
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            _logger.LogInformation(
                "Scheduled backup completed: {FileName} ({SizeBytes} bytes, deleted {DeletedCount} old backups)",
                result.Value.File.FileName,
                result.Value.File.SizeBytes,
                result.Value.DeletedOldBackupsCount);
        }
        else
        {
            var code = result.Errors is { Count: > 0 } ? result.Errors[0].Code : "Unknown";
            _logger.LogWarning("Scheduled database backup failed with code {ErrorCode}", code);
        }
    }
}
