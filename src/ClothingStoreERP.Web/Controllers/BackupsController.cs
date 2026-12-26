using ClothingStoreERP.Application.Backups;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[HasScreenPermission(ScreenPermissions.AdminBackups)]
public sealed class BackupsController : Controller
{
    private readonly IDatabaseBackupService _backupService;
    private readonly IBackupSettingsStore _settingsStore;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public BackupsController(
        IDatabaseBackupService backupService,
        IBackupSettingsStore settingsStore,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(backupService);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(localizer);

        _backupService = backupService;
        _settingsStore = settingsStore;
        _localizer = localizer;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = await BuildViewModelAsync(overrideForm: null, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var createdBy = User.Identity?.Name ?? "Admin";
        var result = await _backupService.CreateBackupAsync(
            BackupTriggerType.Manual,
            createdBy,
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            var execution = result.Value;
            var successText = string.Format(
                _localizer["Backups_CreatedSuccess"].Value,
                execution.File.FileName);

            if (execution.DeletedOldBackupsCount > 0)
            {
                successText = $"{successText} {string.Format(_localizer["Backups_RetentionCleaned"].Value, execution.DeletedOldBackupsCount)}";
            }

            TempData["Success"] = successText;

            if (execution.SecondaryCopyAttempted && !execution.SecondaryCopySucceeded)
            {
                TempData["Warning"] = _localizer["Backups_Warning_SecondaryCopyFailed"].Value;
            }
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Download(string fileName, CancellationToken cancellationToken)
    {
        var result = await _backupService.GetBackupFileForDownloadAsync(fileName, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Index));
        }

        var (fullPath, safeFileName, contentType) = result.Value;
        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 65536, useAsync: true);
        return File(stream, contentType, safeFileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string fileName, CancellationToken cancellationToken)
    {
        var result = await _backupService.DeleteBackupAsync(fileName, cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Backups_DeletedSuccess"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSettings(
        BackupSettingsFormViewModel settingsForm,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settingsForm);

        if (!ModelState.IsValid)
        {
            var invalidModel = await BuildViewModelAsync(settingsForm, cancellationToken);
            TempData["Error"] = _localizer["Backups_Error_InvalidSettings"].Value;
            return View(nameof(Index), invalidModel);
        }

        var result = await _backupService.UpdateSettingsAsync(
            new UpdateBackupSettingsInput(
                Enabled: settingsForm.Enabled,
                DailyRunTime: settingsForm.DailyRunTime,
                RetentionDays: settingsForm.RetentionDays,
                MaxBackupsToKeep: settingsForm.MaxBackupsToKeep,
                BackupDirectory: settingsForm.BackupDirectory,
                SecondaryDirectory: settingsForm.SecondaryDirectory,
                CompressToZip: settingsForm.CompressToZip),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Backups_SettingsSavedSuccess"].Value;
            return RedirectToAction(nameof(Index));
        }

        TempData["Error"] = LocalizeFirstError(result.Errors);
        var model = await BuildViewModelAsync(settingsForm, cancellationToken);
        return View(nameof(Index), model);
    }

    private async Task<BackupsIndexViewModel> BuildViewModelAsync(
        BackupSettingsFormViewModel? overrideForm,
        CancellationToken cancellationToken)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var storageInfo = await _backupService.GetStorageInfoAsync(cancellationToken);
        var backups = await _backupService.ListBackupsAsync(cancellationToken);

        var form = overrideForm ?? new BackupSettingsFormViewModel
        {
            Enabled = settings.Enabled,
            DailyRunTime = settings.DailyRunTime,
            RetentionDays = settings.RetentionDays,
            MaxBackupsToKeep = settings.MaxBackupsToKeep,
            BackupDirectory = settings.BackupDirectory,
            SecondaryDirectory = settings.SecondaryDirectory,
            CompressToZip = settings.CompressToZip
        };

        return new BackupsIndexViewModel
        {
            StorageInfo = storageInfo,
            CurrentSettings = settings,
            Backups = backups,
            SettingsForm = form
        };
    }

    private string LocalizeFirstError(IReadOnlyList<BackupError>? errors)
    {
        if (errors is not { Count: > 0 })
        {
            return _localizer["Backups_Error_Generic"].Value;
        }

        var error = errors[0];
        var key = error.Code switch
        {
            "BackupAlreadyRunning" => "Backups_Error_AlreadyRunning",
            "DirectoryAccessDenied" => "Backups_Error_DirectoryAccessDenied",
            "SqlServerWriteDenied" => "Backups_Error_SqlServerWriteDenied",
            "SqlBackupFailed" => "Backups_Error_SqlBackupFailed",
            "InvalidFileName" => "Backups_Error_InvalidFileName",
            "BackupNotFound" => "Backups_Error_NotFound",
            "DeleteFailed" => "Backups_Error_DeleteFailed",
            "InvalidDailyRunTime" => "Backups_Error_InvalidDailyRunTime",
            "InvalidRetentionDays" => "Backups_Error_InvalidRetentionDays",
            "InvalidMaxBackups" => "Backups_Error_InvalidMaxBackups",
            "InvalidBackupDirectory" => "Backups_Error_InvalidBackupDirectory",
            "InvalidSecondaryDirectory" => "Backups_Error_InvalidSecondaryDirectory",
            "SettingsSaveFailed" => "Backups_Error_SettingsSaveFailed",
            _ => "Backups_Error_Generic"
        };

        var localized = _localizer[key].Value;
        if (error.Code is "DirectoryAccessDenied" or "SqlServerWriteDenied" && !string.IsNullOrWhiteSpace(error.Detail))
        {
            return $"{localized} ({error.Detail})";
        }

        return localized;
    }
}
