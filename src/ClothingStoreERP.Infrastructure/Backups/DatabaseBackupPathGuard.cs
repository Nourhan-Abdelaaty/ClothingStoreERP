using System.Globalization;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Backups;

namespace ClothingStoreERP.Infrastructure.Backups;

public static partial class DatabaseBackupPathGuard
{
    private static readonly string[] AllowedExtensions = [".bak", ".zip"];

    public static string SanitizeDatabaseFilePrefix(string databaseName)
    {
        if (string.IsNullOrWhiteSpace(databaseName))
        {
            return "database";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(databaseName
            .Trim()
            .Select(ch => invalid.Contains(ch) || char.IsWhiteSpace(ch) ? '_' : ch)
            .ToArray());

        return string.IsNullOrWhiteSpace(cleaned) ? "database" : cleaned;
    }

    public static string EscapeSqlIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    public static string BuildBackupFileName(string databaseName, DateTimeOffset timestampUtc)
    {
        var prefix = SanitizeDatabaseFilePrefix(databaseName);
        var stamp = timestampUtc.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        return $"{prefix}_backup_{stamp}.bak";
    }

    public static bool IsBackupFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        if (!string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            return false;
        }

        if (fileName.Contains("..", StringComparison.Ordinal) ||
            fileName.Contains(Path.DirectorySeparatorChar) ||
            fileName.Contains(Path.AltDirectorySeparatorChar))
        {
            return false;
        }

        var ext = Path.GetExtension(fileName);
        if (!AllowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return BackupFileNameRegex().IsMatch(fileName);
    }

    public static bool TryResolveSafeFilePath(string rootDirectory, string? fileName, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(rootDirectory) || !IsBackupFileName(fileName))
        {
            return false;
        }

        string normalizedRoot;
        string candidate;
        try
        {
            normalizedRoot = Path.GetFullPath(rootDirectory);
            if (!normalizedRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                normalizedRoot += Path.DirectorySeparatorChar;
            }

            candidate = Path.GetFullPath(Path.Combine(normalizedRoot, fileName!));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (!candidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }

    public static bool TryNormalizeAbsoluteDirectory(string? path, out string normalizedPath)
    {
        normalizedPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var trimmed = path.Trim();
        if (!Path.IsPathRooted(trimmed))
        {
            return false;
        }

        try
        {
            normalizedPath = Path.GetFullPath(trimmed);
            return !string.IsNullOrWhiteSpace(normalizedPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public static bool TryParseDailyRunTime(string? value, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return TimeOnly.TryParseExact(
            value.Trim(),
            ["HH:mm", "H:mm"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out time);
    }

    /// <summary>
    /// Selects expired backup files while always preserving at least the newest backup file as a safety net.
    /// </summary>
    public static IReadOnlyList<BackupFileItem> SelectFilesForRetentionDeletion(
        IReadOnlyList<BackupFileItem> backups,
        int retentionDays,
        int maxBackupsToKeep,
        DateTimeOffset nowUtc)
    {
        if (backups.Count <= 1)
        {
            return [];
        }

        var ordered = backups
            .OrderByDescending(b => b.CreatedAtUtc)
            .ThenByDescending(b => b.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var cutoff = retentionDays > 0
            ? nowUtc.AddDays(-retentionDays)
            : DateTimeOffset.MinValue;

        var toDelete = new List<BackupFileItem>();
        for (var i = 1; i < ordered.Count; i++)
        {
            var item = ordered[i];
            var exceedsCount = maxBackupsToKeep > 0 && i >= maxBackupsToKeep;
            var exceedsAge = retentionDays > 0 && item.CreatedAtUtc < cutoff;

            if (exceedsCount || exceedsAge)
            {
                toDelete.Add(item);
            }
        }

        return toDelete;
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]+_backup_\d{8}_\d{6}\.(bak|zip)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BackupFileNameRegex();
}
