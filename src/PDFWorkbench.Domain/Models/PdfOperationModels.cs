namespace PDFWorkbench.Domain.Models;

public sealed class WatermarkOptions
{
    public string Text { get; init; } = "CONFIDENTIAL";
    public double FontSize { get; init; } = 48;
    public double Opacity { get; init; } = 0.25;
    public double RotationDegrees { get; init; } = -45;
    public string HexColor { get; init; } = "#888888";
}

public sealed class HeaderFooterOptions
{
    public string? LeftHeader { get; init; }
    public string? CenterHeader { get; init; }
    public string? RightHeader { get; init; }
    public string? LeftFooter { get; init; }
    public string? CenterFooter { get; init; }
    public string? RightFooter { get; init; }
    public double FontSize { get; init; } = 9;
}

public sealed class SecurityPermissions
{
    public string? UserPassword { get; init; }
    public string OwnerPassword { get; init; } = string.Empty;
    public bool AllowPrint { get; init; } = true;
    public bool AllowModify { get; init; } = false;
    public bool AllowCopyContent { get; init; } = false;
    public bool AllowAnnotations { get; init; } = true;
}

public sealed class OcrOptions
{
    public string LanguageCode { get; init; } = "eng";
    public string TessDataDirectory { get; init; } = string.Empty;
}

public sealed class OcrResult
{
    public string RecognizedText { get; init; } = string.Empty;
    public float MeanConfidence { get; init; }
    public string LanguageCode { get; init; } = "eng";
}

public sealed class PdfComparisonResult
{
    public int LeftPageCount { get; init; }
    public int RightPageCount { get; init; }
    public List<string> Differences { get; init; } = [];
}
