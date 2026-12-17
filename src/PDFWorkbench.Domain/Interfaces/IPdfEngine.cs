using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Domain.Interfaces;

public interface IPdfEngine
{
    PdfEngineCapabilities GetCapabilities();

    Task<PdfDocumentHandle> OpenAsync(string filePath, string? password = null, CancellationToken ct = default);
    Task<PdfDocumentHandle> CreateNewAsync(string outputPath, int initialPages = 1, CancellationToken ct = default);
    Task SaveAsync(string sourcePath, string destinationPath, CancellationToken ct = default);

    /// <summary>Renders one page (1-based) to a BGRA bitmap so it can be displayed as it appears.</summary>
    Task<PdfRenderedPage> RenderPageAsync(string filePath, int pageNumber, double dpi = 200, CancellationToken ct = default);

    Task<string> ExtractAllTextAsync(string filePath, CancellationToken ct = default);
    Task<string> ExtractPageTextAsync(string filePath, int pageNumber, CancellationToken ct = default);
    Task<IReadOnlyList<PdfSearchHit>> SearchTextAsync(string filePath, string query, CancellationToken ct = default);

    // Page Management
    Task RotatePagesAsync(string filePath, IEnumerable<int> pageNumbers, int angleDeltaDegrees, string outputPath, CancellationToken ct = default);
    Task DeletePagesAsync(string filePath, IEnumerable<int> pageNumbers, string outputPath, CancellationToken ct = default);
    Task InsertBlankPageAsync(string filePath, int insertAtIndex, string outputPath, CancellationToken ct = default);
    Task DuplicatePageAsync(string filePath, int pageNumber, string outputPath, CancellationToken ct = default);
    Task ExtractPagesAsync(string filePath, IEnumerable<int> pageNumbers, string outputPath, CancellationToken ct = default);
    Task ReorderPagesAsync(string filePath, IReadOnlyList<int> newPageOrderOneBased, string outputPath, CancellationToken ct = default);
    Task MergeAsync(IReadOnlyList<string> inputPaths, string outputPath, CancellationToken ct = default);
    Task<IReadOnlyList<string>> SplitByPageRangesAsync(string filePath, IReadOnlyList<(int Start, int End)> ranges, string outputDirectory, CancellationToken ct = default);

    // Enhancements & Security
    Task AddWatermarkAsync(string filePath, WatermarkOptions options, string outputPath, CancellationToken ct = default);
    Task AddHeaderFooterAsync(string filePath, HeaderFooterOptions options, string outputPath, CancellationToken ct = default);
    Task AddPageNumbersAsync(string filePath, string formatTemplate, string outputPath, CancellationToken ct = default);
    Task ApplyPasswordSecurityAsync(string filePath, SecurityPermissions permissions, string outputPath, CancellationToken ct = default);
    Task RemovePasswordSecurityAsync(string filePath, string ownerPassword, string outputPath, CancellationToken ct = default);
    Task UpdateMetadataAsync(string filePath, DocumentMetadata metadata, string outputPath, CancellationToken ct = default);
    Task StripMetadataAsync(string filePath, string outputPath, CancellationToken ct = default);

    // Conversion, OCR & Analysis
    Task ImagesToPdfAsync(IReadOnlyList<string> imagePaths, string outputPath, CancellationToken ct = default);
    Task<OcrResult> RunOcrOnImageAsync(string imagePath, OcrOptions options, CancellationToken ct = default);
    Task<IReadOnlyList<int>> DetectBlankPagesAsync(string filePath, CancellationToken ct = default);
    Task<PdfComparisonResult> CompareTextAsync(string leftPdfPath, string rightPdfPath, CancellationToken ct = default);

    // Commercial-SDK-backed features (explicitly throw EngineCapabilityNotSupportedException on open-source baseline)
    Task EditExistingTextAsync(string filePath, int pageNumber, string oldText, string newText, string outputPath, CancellationToken ct = default);
    Task ApplyPermanentRedactionAsync(string filePath, int pageNumber, double x, double y, double width, double height, string outputPath, CancellationToken ct = default);
    Task ConvertOfficeToPdfAsync(string officeFilePath, string outputPdfPath, CancellationToken ct = default);
    Task ConvertPdfToOfficeAsync(string pdfPath, string targetExtension, string outputPath, CancellationToken ct = default);
    Task<IReadOnlyList<PdfSignatureInfo>> ValidateDigitalSignaturesAsync(string filePath, CancellationToken ct = default);
}
