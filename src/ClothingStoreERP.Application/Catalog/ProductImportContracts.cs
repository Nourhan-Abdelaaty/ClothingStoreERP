namespace ClothingStoreERP.Application.Catalog;

public sealed record ProductImportRawRow(
    int RowNumber,
    string? ProductName,
    string? Description,
    string? Category,
    string? Brand,
    string? BaseUnit,
    string? SellingPrice,
    string? DefaultPurchasePrice,
    string? Barcode,
    string? Size,
    string? Color);

public sealed record ProductImportErrorDetail(string Code, string? Argument = null);

public sealed record ProductImportRowResult(
    int RowNumber,
    string ProductName,
    string Category,
    string? Brand,
    string BaseUnit,
    string SellingPrice,
    string? Barcode,
    string? Size,
    string? Color,
    bool Succeeded,
    Guid? CreatedProductId,
    string? GeneratedSku,
    IReadOnlyList<ProductImportErrorDetail> Errors);

public sealed record ProductImportReport(
    int TotalRows,
    int SucceededRows,
    int FailedRows,
    int CreatedProductsCount,
    IReadOnlyList<ProductImportRowResult> Rows);

public interface IProductImportUseCase
{
    Task<ProductImportReport> ImportAsync(
        IReadOnlyList<ProductImportRawRow> rows,
        CancellationToken cancellationToken = default);
}
