using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace ClothingStoreERP.Web.Services;

public sealed record ProductImageSaveResult(bool Succeeded, string? ImagePath = null, string? ErrorKey = null);

public interface IProductImageStorage
{
    Task<ProductImageSaveResult> SaveAsync(IFormFile file, CancellationToken cancellationToken = default);
    void DeleteIfExists(string? imagePath);
}

public sealed class ProductImageStorage : IProductImageStorage
{
    public const long MaxFileSizeBytes = 5L * 1024L * 1024L;
    private const string UploadRelativeFolder = "uploads/catalog";

    private static readonly Dictionary<string, string[]> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ["image/jpeg", "image/jpg"],
        [".jpeg"] = ["image/jpeg", "image/jpg"],
        [".png"] = ["image/png"],
        [".webp"] = ["image/webp"]
    };

    private readonly IWebHostEnvironment _environment;

    public ProductImageStorage(IWebHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _environment = environment;
    }

    public async Task<ProductImageSaveResult> SaveAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length == 0)
        {
            return new ProductImageSaveResult(false, ErrorKey: "Catalog_Image_Invalid");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            return new ProductImageSaveResult(false, ErrorKey: "Catalog_Image_TooLarge");
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.TryGetValue(extension, out var allowedMimeTypes))
        {
            return new ProductImageSaveResult(false, ErrorKey: "Catalog_Image_InvalidType");
        }

        if (!string.IsNullOrWhiteSpace(file.ContentType)
            && !allowedMimeTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            return new ProductImageSaveResult(false, ErrorKey: "Catalog_Image_InvalidType");
        }

        if (!await HasValidSignatureAsync(file, extension, cancellationToken))
        {
            return new ProductImageSaveResult(false, ErrorKey: "Catalog_Image_InvalidType");
        }

        var webRoot = string.IsNullOrWhiteSpace(_environment.WebRootPath)
            ? Path.Combine(_environment.ContentRootPath, "wwwroot")
            : _environment.WebRootPath;

        var uploadDir = Path.Combine(webRoot, "uploads", "catalog");
        Directory.CreateDirectory(uploadDir);

        var normalizedExt = extension.ToLowerInvariant() == ".jpeg" ? ".jpg" : extension.ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{normalizedExt}";
        var physicalPath = Path.Combine(uploadDir, fileName);

        await using (var stream = new FileStream(physicalPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        return new ProductImageSaveResult(true, ImagePath: $"/{UploadRelativeFolder}/{fileName}");
    }

    public void DeleteIfExists(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return;
        }

        var normalized = imagePath.Replace('\\', '/').Trim();
        var expectedPrefix = $"/{UploadRelativeFolder}/";
        if (!normalized.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var fileName = normalized[expectedPrefix.Length..];
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.Contains('/')
            || fileName.Contains("..", StringComparison.Ordinal))
        {
            return;
        }

        var webRoot = string.IsNullOrWhiteSpace(_environment.WebRootPath)
            ? Path.Combine(_environment.ContentRootPath, "wwwroot")
            : _environment.WebRootPath;

        var physicalPath = Path.GetFullPath(Path.Combine(webRoot, "uploads", "catalog", fileName));
        var allowedDir = Path.GetFullPath(Path.Combine(webRoot, "uploads", "catalog")) + Path.DirectorySeparatorChar;
        if (!physicalPath.StartsWith(allowedDir, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            if (File.Exists(physicalPath))
            {
                File.Delete(physicalPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static async Task<bool> HasValidSignatureAsync(IFormFile file, string extension, CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        if (read < 4)
        {
            return false;
        }

        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 8
                && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => read >= 12
                && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
                && header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P',
            _ => false
        };
    }
}
