using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Tesseract;

namespace PDFWorkbench.PdfEngine;

/// <summary>
/// Permissive open-source PDF engine implementation backed by PDFsharp (MIT),
/// PdfPig (Apache 2.0), and Tesseract (Apache 2.0).
/// Explicitly discloses commercial-SDK boundaries instead of simulating unsupported features.
/// </summary>
public sealed class OpenSourcePdfEngine : IPdfEngine
{
    private const string CommercialSdkNote =
        "Requires a licensed commercial PDF SDK adapter (e.g., Apryse SDK or Nutrient/GdPicture.NET). " +
        "See ARCHITECTURE.md and CommercialSdkAdapterBlueprint.cs.";

    public PdfEngineCapabilities GetCapabilities() => new()
    {
        EngineName = "PDF Workbench Open-Source Engine (PDFium + PDFsharp + PdfPig + Tesseract)",
        SupportsViewingAndPageOps = true,
        SupportsTextExtractionAndSearch = true,
        SupportsWatermarksAndHeaders = true,
        SupportsPasswordEncryption = true,
        SupportsOcr = true,
        SupportsTrueContentStreamTextEditing = false,
        SupportsPermanentRedaction = false,
        SupportsNativeOfficeConversion = false,
        SupportsPdfAConversion = false,
        SupportsCryptographicPadesValidation = false,
        CommercialUpgradeNote = CommercialSdkNote
    };

    public Task<PdfDocumentHandle> OpenAsync(string filePath, string? password = null, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
using var doc = string.IsNullOrEmpty(password)
                ? PdfReader.Open(filePath, PdfDocumentOpenMode.Import)
                : PdfReader.Open(filePath, password, PdfDocumentOpenMode.Import);

            var handle = new PdfDocumentHandle
            {
                FilePath = Path.GetFullPath(filePath),
                DisplayName = Path.GetFileName(filePath),
                PageCount = doc.PageCount,
                IsEncrypted = !string.IsNullOrEmpty(password),
                Metadata = new DocumentMetadata
                {
                    Title = doc.Info.Title ?? string.Empty,
                    Author = doc.Info.Author ?? string.Empty,
                    Subject = doc.Info.Subject ?? string.Empty,
                    Keywords = doc.Info.Keywords ?? string.Empty,
                    Creator = doc.Info.Creator ?? string.Empty
                }
            };
            for (int i = 0; i < doc.PageCount; i++)
            {
                var p = doc.Pages[i];
                handle.Pages.Add(new PdfPageInfo
                {
                    PageNumber = i + 1,
                    WidthPoints = p.Width.Point,
                    HeightPoints = p.Height.Point,
                    RotationDegrees = p.Rotate
                });
            }

            return handle;
        }, ct);
    }

public Task<PdfDocumentHandle> CreateNewAsync(string outputPath, int initialPages = 1, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);

            using var doc = new PdfDocument();
            doc.Info.Creator = "PDF Workbench Pro";
            doc.Info.CreationDate = DateTime.Now;

            for (int i = 0; i < Math.Max(1, initialPages); i++)
            {
                doc.AddPage();
            }

            int pageCount = doc.PageCount;
            doc.Save(outputPath);
            return new PdfDocumentHandle
            {
                FilePath = Path.GetFullPath(outputPath),
                DisplayName = Path.GetFileName(outputPath),
                PageCount = pageCount
            };
        }, ct);
    }

    public Task SaveAsync(string sourcePath, string destinationPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourcePath, destinationPath, overwrite: true);
            }
        }, ct);
    }

    // PDFium (via Docnet.Core) is not safe for concurrent renders; serialize them.
    // DocLib.Instance is an application-lifetime singleton and is never disposed here.
    private static readonly SemaphoreSlim RenderGate = new(1, 1);

    public async Task<PdfRenderedPage> RenderPageAsync(string filePath, int pageNumber, double dpi = 200, CancellationToken ct = default)
    {
        if (pageNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(pageNumber), pageNumber, "Page numbers are 1-based.");
        dpi = Math.Clamp(dpi, 18, 400); // low DPI is used for page thumbnails

        await RenderGate.WaitAsync(ct);
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                // PageDimensions takes a scaling factor in pixels-per-point (dpi / 72).
                using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(dpi / 72.0));
                int pageCount = docReader.GetPageCount();
                if (pageNumber > pageCount)
                    throw new ArgumentOutOfRangeException(nameof(pageNumber), pageNumber,
                        $"Document has {pageCount} page(s).");

                using var pageReader = docReader.GetPageReader(pageNumber - 1);
                return new PdfRenderedPage
                {
                    PageNumber = pageNumber,
                    PixelWidth = pageReader.GetPageWidth(),
                    PixelHeight = pageReader.GetPageHeight(),
                    Dpi = dpi,
                    BgraPixels = pageReader.GetImage()
                };
            }, ct);
        }
        finally
        {
            RenderGate.Release();
        }
    }

    public Task<string> ExtractAllTextAsync(string filePath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var sb = new StringBuilder();
            using var document = UglyToad.PdfPig.PdfDocument.Open(filePath);
            foreach (var page in document.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                sb.AppendLine($"--- Page {page.Number} ---");
                sb.AppendLine(page.Text);
            }
            return sb.ToString();
        }, ct);
    }

    public Task<string> ExtractPageTextAsync(string filePath, int pageNumber, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var document = UglyToad.PdfPig.PdfDocument.Open(filePath);
            var page = document.GetPage(pageNumber);
            return page.Text;
        }, ct);
    }

    public Task<IReadOnlyList<PdfSearchHit>> SearchTextAsync(string filePath, string query, CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<PdfSearchHit>>(() =>
        {
            var hits = new List<PdfSearchHit>();
            if (string.IsNullOrWhiteSpace(query)) return hits;

            using var document = UglyToad.PdfPig.PdfDocument.Open(filePath);
            foreach (var page in document.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                var text = page.Text ?? string.Empty;
                int idx = 0;
                while ((idx = text.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    int start = Math.Max(0, idx - 30);
                    int len = Math.Min(text.Length - start, query.Length + 60);
                    hits.Add(new PdfSearchHit
                    {
                        PageNumber = page.Number,
                        MatchIndex = idx,
                        Snippet = text.Substring(start, len).Replace("\n", " ").Replace("\r", " ")
                    });
                    idx += query.Length;
                }
            }
            return hits;
        }, ct);
    }

    public Task RotatePagesAsync(string filePath, IEnumerable<int> pageNumbers, int angleDeltaDegrees, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var targets = pageNumbers.ToHashSet();
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            for (int i = 0; i < doc.PageCount; i++)
            {
                if (targets.Contains(i + 1))
                {
                    doc.Pages[i].Rotate = (doc.Pages[i].Rotate + angleDeltaDegrees + 360) % 360;
                }
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task DeletePagesAsync(string filePath, IEnumerable<int> pageNumbers, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var toDelete = pageNumbers.OrderByDescending(p => p).Distinct().ToList();
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            if (toDelete.Count >= doc.PageCount)
                throw new PdfWorkbenchException("Cannot delete all pages from a PDF document.");

            foreach (var pageNum in toDelete)
            {
                if (pageNum >= 1 && pageNum <= doc.PageCount)
                    doc.Pages.RemoveAt(pageNum - 1);
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task InsertBlankPageAsync(string filePath, int insertAtIndex, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            var clamped = Math.Clamp(insertAtIndex, 0, doc.PageCount);
            doc.Pages.Insert(clamped, new PdfPage());
            doc.Save(outputPath);
        }, ct);
    }

    public Task DuplicatePageAsync(string filePath, int pageNumber, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var src = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);
            using var dst = new PdfDocument();
            for (int i = 0; i < src.PageCount; i++)
            {
                dst.AddPage(src.Pages[i]);
                if (i + 1 == pageNumber)
                    dst.AddPage(src.Pages[i]);
            }
            dst.Save(outputPath);
        }, ct);
    }

    public Task ExtractPagesAsync(string filePath, IEnumerable<int> pageNumbers, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var src = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);
            using var dst = new PdfDocument();
            foreach (var p in pageNumbers)
            {
                if (p >= 1 && p <= src.PageCount)
                    dst.AddPage(src.Pages[p - 1]);
            }
            if (dst.PageCount == 0)
                throw new PdfWorkbenchException("No valid page numbers were specified for extraction.");
            dst.Save(outputPath);
        }, ct);
    }

    public Task ReorderPagesAsync(string filePath, IReadOnlyList<int> newPageOrderOneBased, string outputPath, CancellationToken ct = default)
    {
        return ExtractPagesAsync(filePath, newPageOrderOneBased, outputPath, ct);
    }

    public Task MergeAsync(IReadOnlyList<string> inputPaths, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var output = new PdfDocument();
            foreach (var path in inputPaths)
            {
                ct.ThrowIfCancellationRequested();
                using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                for (int i = 0; i < input.PageCount; i++)
                    output.AddPage(input.Pages[i]);
            }
            output.Save(outputPath);
        }, ct);
    }

    public Task<IReadOnlyList<string>> SplitByPageRangesAsync(
        string filePath,
        IReadOnlyList<(int Start, int End)> ranges,
        string outputDirectory,
        CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<string>>(() =>
        {
            Directory.CreateDirectory(outputDirectory);
            var results = new List<string>();
            var stem = Path.GetFileNameWithoutExtension(filePath);
            using var src = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);

            int part = 1;
            foreach (var (start, end) in ranges)
            {
                ct.ThrowIfCancellationRequested();
                using var dst = new PdfDocument();
                for (int p = Math.Max(1, start); p <= Math.Min(src.PageCount, end); p++)
                    dst.AddPage(src.Pages[p - 1]);

                var outFile = Path.Combine(outputDirectory, $"{stem}_part{part++}.pdf");
                dst.Save(outFile);
                results.Add(outFile);
            }
            return results;
        }, ct);
    }

    public Task AddWatermarkAsync(string filePath, WatermarkOptions options, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            var font = new XFont("Arial", options.FontSize, XFontStyleEx.Bold);
            byte alpha = (byte)Math.Clamp((int)(options.Opacity * 255), 10, 255);
            var brush = new XSolidBrush(XColor.FromArgb(alpha, 128, 128, 128));

            foreach (PdfPage page in doc.Pages)
            {
                ct.ThrowIfCancellationRequested();
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Prepend);
                gfx.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
                gfx.RotateTransform(options.RotationDegrees);
                gfx.DrawString(options.Text, font, brush, new XPoint(0, 0), XStringFormats.Center);
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task AddHeaderFooterAsync(string filePath, HeaderFooterOptions options, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            var font = new XFont("Arial", options.FontSize, XFontStyleEx.Regular);
            var brush = XBrushes.DarkSlateGray;

            foreach (PdfPage page in doc.Pages)
            {
                ct.ThrowIfCancellationRequested();
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                if (!string.IsNullOrEmpty(options.LeftHeader))
                    gfx.DrawString(options.LeftHeader, font, brush, new XPoint(36, 24), XStringFormats.TopLeft);
                if (!string.IsNullOrEmpty(options.CenterHeader))
                    gfx.DrawString(options.CenterHeader, font, brush, new XPoint(page.Width.Point / 2, 24), XStringFormats.TopCenter);
                if (!string.IsNullOrEmpty(options.RightHeader))
                    gfx.DrawString(options.RightHeader, font, brush, new XPoint(page.Width.Point - 36, 24), XStringFormats.TopRight);

                double footerY = page.Height.Point - 24;
                if (!string.IsNullOrEmpty(options.LeftFooter))
                    gfx.DrawString(options.LeftFooter, font, brush, new XPoint(36, footerY), XStringFormats.BottomLeft);
                if (!string.IsNullOrEmpty(options.CenterFooter))
                    gfx.DrawString(options.CenterFooter, font, brush, new XPoint(page.Width.Point / 2, footerY), XStringFormats.BottomCenter);
                if (!string.IsNullOrEmpty(options.RightFooter))
                    gfx.DrawString(options.RightFooter, font, brush, new XPoint(page.Width.Point - 36, footerY), XStringFormats.BottomRight);
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task AddPageNumbersAsync(string filePath, string formatTemplate, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            var font = new XFont("Arial", 9, XFontStyleEx.Regular);
            int total = doc.PageCount;

            for (int i = 0; i < total; i++)
            {
                ct.ThrowIfCancellationRequested();
                var page = doc.Pages[i];
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                var label = formatTemplate.Replace("{page}", (i + 1).ToString()).Replace("{total}", total.ToString());
                gfx.DrawString(label, font, XBrushes.DimGray, new XPoint(page.Width.Point / 2, page.Height.Point - 20), XStringFormats.BottomCenter);
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task ApplyPasswordSecurityAsync(string filePath, SecurityPermissions permissions, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(permissions.OwnerPassword))
                throw new PdfSecurityException("An owner password is required to apply PDF permissions.");

            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            var sec = doc.SecuritySettings;
            sec.OwnerPassword = permissions.OwnerPassword;
            if (!string.IsNullOrEmpty(permissions.UserPassword))
                sec.UserPassword = permissions.UserPassword;

            sec.PermitPrint = permissions.AllowPrint;
            sec.PermitModifyDocument = permissions.AllowModify;
            sec.PermitExtractContent = permissions.AllowCopyContent;
            sec.PermitAnnotations = permissions.AllowAnnotations;

            doc.Save(outputPath);
        }, ct);
    }

    public Task RemovePasswordSecurityAsync(string filePath, string ownerPassword, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var src = PdfReader.Open(filePath, ownerPassword, PdfDocumentOpenMode.Import);
            using var dst = new PdfDocument();
            for (int i = 0; i < src.PageCount; i++)
                dst.AddPage(src.Pages[i]);
            dst.Save(outputPath);
        }, ct);
    }

    public Task UpdateMetadataAsync(string filePath, DocumentMetadata metadata, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            doc.Info.Title = metadata.Title;
            doc.Info.Author = metadata.Author;
            doc.Info.Subject = metadata.Subject;
            doc.Info.Keywords = metadata.Keywords;
            doc.Info.Creator = metadata.Creator;
            doc.Save(outputPath);
        }, ct);
    }

    public Task StripMetadataAsync(string filePath, string outputPath, CancellationToken ct = default)
        => UpdateMetadataAsync(filePath, new DocumentMetadata { Creator = string.Empty }, outputPath, ct);

    public Task ImagesToPdfAsync(IReadOnlyList<string> imagePaths, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var doc = new PdfDocument();
            foreach (var imgPath in imagePaths)
            {
                ct.ThrowIfCancellationRequested();
                using var img = XImage.FromFile(imgPath);
                var page = doc.AddPage();
                page.Width = XUnit.FromPoint(img.PointWidth);
                page.Height = XUnit.FromPoint(img.PointHeight);
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, 0, 0, page.Width.Point, page.Height.Point);
            }
            doc.Save(outputPath);
        }, ct);
    }

    public Task<OcrResult> RunOcrOnImageAsync(string imagePath, OcrOptions options, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(options.TessDataDirectory) || !Directory.Exists(options.TessDataDirectory))
                throw new PdfWorkbenchException($"Tesseract tessdata directory not found: '{options.TessDataDirectory}'.");

            using var engine = new TesseractEngine(options.TessDataDirectory, options.LanguageCode, EngineMode.Default);
            using var img = Pix.LoadFromFile(imagePath);
            using var page = engine.Process(img);
            return new OcrResult
            {
                RecognizedText = page.GetText(),
                MeanConfidence = page.GetMeanConfidence(),
                LanguageCode = options.LanguageCode
            };
        }, ct);
    }

    public Task<IReadOnlyList<int>> DetectBlankPagesAsync(string filePath, CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<int>>(() =>
        {
            var blanks = new List<int>();
            using var doc = UglyToad.PdfPig.PdfDocument.Open(filePath);
            foreach (var page in doc.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(page.Text) && !page.GetImages().Any())
                    blanks.Add(page.Number);
            }
            return blanks;
        }, ct);
    }

    public async Task<PdfComparisonResult> CompareTextAsync(string leftPdfPath, string rightPdfPath, CancellationToken ct = default)
    {
        var leftDoc = await OpenAsync(leftPdfPath, ct: ct);
        var rightDoc = await OpenAsync(rightPdfPath, ct: ct);
        var diffs = new List<string>();
        int maxPages = Math.Max(leftDoc.PageCount, rightDoc.PageCount);

        for (int p = 1; p <= maxPages; p++)
        {
            ct.ThrowIfCancellationRequested();
            var leftText = p <= leftDoc.PageCount ? await ExtractPageTextAsync(leftPdfPath, p, ct) : string.Empty;
            var rightText = p <= rightDoc.PageCount ? await ExtractPageTextAsync(rightPdfPath, p, ct) : string.Empty;
            if (!string.Equals(leftText.Trim(), rightText.Trim(), StringComparison.Ordinal))
                diffs.Add($"Page {p}: text content differs (Left length={leftText.Length}, Right length={rightText.Length}).");
        }

        return new PdfComparisonResult
        {
            LeftPageCount = leftDoc.PageCount,
            RightPageCount = rightDoc.PageCount,
            Differences = diffs
        };
    }

    // Explicitly disclosed commercial-SDK features (never simulated with fake overlays)
    public Task EditExistingTextAsync(string filePath, int pageNumber, string oldText, string newText, string outputPath, CancellationToken ct = default)
        => throw new EngineCapabilityNotSupportedException("True Content-Stream Text Editing", CommercialSdkNote);

    public Task ApplyPermanentRedactionAsync(string filePath, int pageNumber, double x, double y, double width, double height, string outputPath, CancellationToken ct = default)
        => throw new EngineCapabilityNotSupportedException("Permanent Content-Stream Redaction", CommercialSdkNote);

    public Task ConvertOfficeToPdfAsync(string officeFilePath, string outputPdfPath, CancellationToken ct = default)
        => throw new EngineCapabilityNotSupportedException("Native Office-to-PDF Conversion", CommercialSdkNote);

    public Task ConvertPdfToOfficeAsync(string pdfPath, string targetExtension, string outputPath, CancellationToken ct = default)
        => throw new EngineCapabilityNotSupportedException("PDF-to-Office Conversion", CommercialSdkNote);

    public Task<IReadOnlyList<PdfSignatureInfo>> ValidateDigitalSignaturesAsync(string filePath, CancellationToken ct = default)
        => throw new EngineCapabilityNotSupportedException("Cryptographic PAdES / LTV Signature Validation", CommercialSdkNote);
}
