namespace PDFWorkbench.Domain.Models;

public enum PageViewMode { SinglePage, TwoPage, Continuous }
public enum ZoomMode { Custom, FitPage, FitWidth }
public enum ThemeMode { Light, Dark }
public enum SignatureKind { Electronic, CryptographicDigital }

public sealed class PdfDocumentHandle
{
    public Guid SessionId { get; init; } = Guid.NewGuid();
    public string FilePath { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Untitled.pdf";
    public int PageCount { get; set; }
    public bool IsEncrypted { get; set; }
    public bool IsDirty { get; set; }
    public string? CloudItemId { get; set; }
    public string? CloudETag { get; set; }
    /// <summary>Provider the document was opened from, e.g. "Google Drive". Null for local files.</summary>
    public string? CloudProviderName { get; set; }
    public DocumentMetadata Metadata { get; set; } = new();
    public List<PdfPageInfo> Pages { get; set; } = [];
    public List<PdfBookmarkItem> Bookmarks { get; set; } = [];
    public List<PdfSignatureInfo> Signatures { get; set; } = [];
}

public sealed class PdfPageInfo
{
    public int PageNumber { get; init; }
    public double WidthPoints { get; init; }
    public double HeightPoints { get; init; }
    public int RotationDegrees { get; set; }
    public bool IsBlank { get; set; }
}

public sealed class DocumentMetadata
{
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Keywords { get; set; } = string.Empty;
    public string Creator { get; set; } = "PDF Workbench Pro";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
}

public sealed class PdfBookmarkItem
{
    public string Title { get; init; } = string.Empty;
    public int TargetPage { get; init; }
    public List<PdfBookmarkItem> Children { get; init; } = [];
}

/// <summary>A single PDF page rendered to a bitmap, exactly as it appears in the document.</summary>
public sealed class PdfRenderedPage
{
    public int PageNumber { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public double Dpi { get; init; }
    /// <summary>Raw pixels in B-G-R-A byte order, PixelWidth * PixelHeight * 4 bytes.</summary>
    public byte[] BgraPixels { get; init; } = [];
}

public sealed class PdfSearchHit
{
    public int PageNumber { get; init; }
    public string Snippet { get; init; } = string.Empty;
    public int MatchIndex { get; init; }
}

public sealed class PdfSignatureInfo
{
    public string SignerName { get; init; } = string.Empty;
    public SignatureKind Kind { get; init; }
    public DateTimeOffset SignedAt { get; init; }
    public bool IsCryptographicallyValid { get; init; }
    public string ValidationSummary { get; init; } = string.Empty;
}

public sealed class PdfEngineCapabilities
{
    public string EngineName { get; init; } = string.Empty;
    public bool SupportsViewingAndPageOps { get; init; }
    public bool SupportsTextExtractionAndSearch { get; init; }
    public bool SupportsWatermarksAndHeaders { get; init; }
    public bool SupportsPasswordEncryption { get; init; }
    public bool SupportsOcr { get; init; }
    public bool SupportsTrueContentStreamTextEditing { get; init; }
    public bool SupportsPermanentRedaction { get; init; }
    public bool SupportsNativeOfficeConversion { get; init; }
    public bool SupportsPdfAConversion { get; init; }
    public bool SupportsCryptographicPadesValidation { get; init; }
    public string CommercialUpgradeNote { get; init; } = string.Empty;
}
