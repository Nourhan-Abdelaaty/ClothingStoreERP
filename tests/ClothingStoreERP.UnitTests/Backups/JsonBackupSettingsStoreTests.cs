using ClothingStoreERP.Application.Backups;
using ClothingStoreERP.Infrastructure.Backups;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.UnitTests.Backups;

public sealed class JsonBackupSettingsStoreTests
{
    [Fact]
    public async Task GetAsync_ReturnsConfiguredDefaults_WhenFileDoesNotExist()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"erp-backup-settings-{Guid.NewGuid():N}");
        var settingsFile = Path.Combine(tempDir, "settings.json");

        try
        {
            var options = Options.Create(new DatabaseBackupOptions
            {
                Enabled = true,
                DailyRunTime = "03:15",
                RetentionDays = 14,
                MaxBackupsToKeep = 20,
                Directory = @"D:\ERPBackups",
                SecondaryDirectory = @"G:\My Drive\ERPBackups",
                CompressToZip = false
            });

            var store = new JsonBackupSettingsStore(options, settingsFile);
            var settings = await store.GetAsync();

            Assert.True(settings.Enabled);
            Assert.Equal("03:15", settings.DailyRunTime);
            Assert.Equal(14, settings.RetentionDays);
            Assert.Equal(20, settings.MaxBackupsToKeep);
            Assert.Equal(@"D:\ERPBackups", settings.BackupDirectory);
            Assert.Equal(@"G:\My Drive\ERPBackups", settings.SecondaryDirectory);
            Assert.False(settings.CompressToZip);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SaveAsync_PersistsSettingsAtomically()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"erp-backup-settings-{Guid.NewGuid():N}");
        var settingsFile = Path.Combine(tempDir, "settings.json");

        try
        {
            var store = new JsonBackupSettingsStore(Options.Create(new DatabaseBackupOptions()), settingsFile);
            var updated = new BackupSettings
            {
                Enabled = true,
                DailyRunTime = "01:30",
                RetentionDays = 7,
                MaxBackupsToKeep = 10,
                BackupDirectory = tempDir,
                SecondaryDirectory = string.Empty,
                CompressToZip = true,
                LastScheduledRunDate = "2026-12-26"
            };

            var saveResult = await store.SaveAsync(updated);
            Assert.True(saveResult.Succeeded);

            var reloaded = await store.GetAsync();
            Assert.Equal(updated, reloaded);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
