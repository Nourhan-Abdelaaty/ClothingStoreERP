using System.Text.Json;
using ClothingStoreERP.Application.Backups;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.Infrastructure.Backups;

public sealed class JsonBackupSettingsStore : IBackupSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly DatabaseBackupOptions _defaults;
    private readonly string _settingsFilePath;

    public JsonBackupSettingsStore(IOptions<DatabaseBackupOptions> options, string defaultSettingsFilePath)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSettingsFilePath);

        _defaults = options.Value;
        _settingsFilePath = string.IsNullOrWhiteSpace(_defaults.SettingsFilePath)
            ? defaultSettingsFilePath
            : _defaults.SettingsFilePath;
    }

    public async Task<BackupSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                var json = await File.ReadAllTextAsync(_settingsFilePath, cancellationToken);
                var parsed = JsonSerializer.Deserialize<BackupSettings>(json, JsonOptions);
                if (parsed is not null)
                {
                    return parsed;
                }
            }

            return BuildDefaults();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return BuildDefaults();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BackupResult<BackupSettings>> SaveAsync(
        BackupSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{_settingsFilePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _settingsFilePath, overwrite: true);
            return BackupResult<BackupSettings>.Success(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return BackupResult<BackupSettings>.Failure("SettingsSaveFailed", ex.Message);
        }
        finally
        {
            _lock.Release();
        }
    }

    private BackupSettings BuildDefaults() => new()
    {
        Enabled = _defaults.Enabled,
        DailyRunTime = DatabaseBackupPathGuard.TryParseDailyRunTime(_defaults.DailyRunTime, out var time)
            ? time.ToString("HH:mm")
            : "02:00",
        RetentionDays = Math.Clamp(_defaults.RetentionDays, 1, 3650),
        MaxBackupsToKeep = Math.Clamp(_defaults.MaxBackupsToKeep, 1, 500),
        BackupDirectory = _defaults.Directory?.Trim() ?? string.Empty,
        SecondaryDirectory = _defaults.SecondaryDirectory?.Trim() ?? string.Empty,
        CompressToZip = _defaults.CompressToZip
    };
}
