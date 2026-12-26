using ClothingStoreERP.Application.Backups;
using ClothingStoreERP.Infrastructure.Backups;

namespace ClothingStoreERP.UnitTests.Backups;

public sealed class DatabaseBackupPathGuardTests
{
    [Fact]
    public void BuildBackupFileName_SanitizesDatabaseNameAndMatchesGuard()
    {
        var timestamp = new DateTimeOffset(2026, 12, 26, 14, 30, 45, TimeSpan.Zero);
        var fileName = DatabaseBackupPathGuard.BuildBackupFileName("ClothingStore ERP", timestamp);

        Assert.Equal("ClothingStore_ERP_backup_20261226_143045.bak", fileName);
        Assert.True(DatabaseBackupPathGuard.IsBackupFileName(fileName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../secret.bak")]
    [InlineData("..\\secret.bak")]
    [InlineData("sub/ClothingStoreERP_backup_20261226_143045.bak")]
    [InlineData("ClothingStoreERP_backup_20261226_143045.exe")]
    [InlineData("notes.txt")]
    [InlineData("random.bak")]
    public void IsBackupFileName_RejectsInvalidOrTraversalNames(string? fileName)
    {
        Assert.False(DatabaseBackupPathGuard.IsBackupFileName(fileName));
    }

    [Fact]
    public void IsBackupFileName_AcceptsValidBakAndZipNames()
    {
        Assert.True(DatabaseBackupPathGuard.IsBackupFileName("ClothingStoreERP_Test_backup_20261226_020000.bak"));
        Assert.True(DatabaseBackupPathGuard.IsBackupFileName("ClothingStoreERP_Test_backup_20261226_020000.zip"));
    }

    [Fact]
    public void TryResolveSafeFilePath_BlocksEscapeOutsideRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "erp-backup-guard-test");
        Assert.False(DatabaseBackupPathGuard.TryResolveSafeFilePath(root, "..\\ClothingStoreERP_backup_20261226_020000.bak", out _));
        Assert.True(DatabaseBackupPathGuard.TryResolveSafeFilePath(root, "ClothingStoreERP_backup_20261226_020000.zip", out var resolved));
        Assert.StartsWith(Path.GetFullPath(root), resolved, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EscapeSqlIdentifier_EscapesClosingBrackets()
    {
        Assert.Equal("[ClothingStore]]ERP]", DatabaseBackupPathGuard.EscapeSqlIdentifier("ClothingStore]ERP"));
    }

    [Theory]
    [InlineData("02:00", true, 2, 0)]
    [InlineData("23:59", true, 23, 59)]
    [InlineData("7:30", true, 7, 30)]
    [InlineData("25:00", false, 0, 0)]
    [InlineData("invalid", false, 0, 0)]
    [InlineData("", false, 0, 0)]
    public void TryParseDailyRunTime_ValidatesTimeFormat(string input, bool expectedSuccess, int hour, int minute)
    {
        var success = DatabaseBackupPathGuard.TryParseDailyRunTime(input, out var parsed);
        Assert.Equal(expectedSuccess, success);
        if (expectedSuccess)
        {
            Assert.Equal(hour, parsed.Hour);
            Assert.Equal(minute, parsed.Minute);
        }
    }

    [Fact]
    public void SelectFilesForRetentionDeletion_AlwaysKeepsNewestBackup()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var backups = new List<BackupFileItem>
        {
            new("db_backup_20261001_020000.bak", 100, now.AddDays(-86), BackupTriggerType.Scheduled, "System", "db", false, false)
        };

        var toDelete = DatabaseBackupPathGuard.SelectFilesForRetentionDeletion(backups, retentionDays: 30, maxBackupsToKeep: 1, now);
        Assert.Empty(toDelete);
    }

    [Fact]
    public void SelectFilesForRetentionDeletion_DeletesByAgeAndMaxCount()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var backups = new List<BackupFileItem>
        {
            new("db_backup_20261226_020000.zip", 100, now.AddHours(-10), BackupTriggerType.Scheduled, "System", "db", true, false),
            new("db_backup_20261225_020000.zip", 100, now.AddDays(-1), BackupTriggerType.Scheduled, "System", "db", true, false),
            new("db_backup_20261224_020000.zip", 100, now.AddDays(-2), BackupTriggerType.Scheduled, "System", "db", true, false),
            new("db_backup_20261115_020000.zip", 100, now.AddDays(-41), BackupTriggerType.Scheduled, "System", "db", true, false)
        };

        var toDelete = DatabaseBackupPathGuard.SelectFilesForRetentionDeletion(backups, retentionDays: 30, maxBackupsToKeep: 2, now);
        Assert.Equal(
            ["db_backup_20261224_020000.zip", "db_backup_20261115_020000.zip"],
            toDelete.Select(x => x.FileName).ToArray());
    }
}
