using PDFWorkbench.Application.Services;
using PDFWorkbench.Data;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Models;
using PDFWorkbench.Infrastructure;
using PDFWorkbench.PdfEngine;
using PDFWorkbench.Security;
using Xunit;

namespace PDFWorkbench.Tests;

public sealed class PdfWorkbenchCoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"pwb_tests_{Guid.NewGuid():N}");

    public PdfWorkbenchCoreTests() => Directory.CreateDirectory(_tempDir);

    [Fact]
    public void InputValidator_BlocksCorruptedHeaderAndPathTraversal()
    {
        var fakePdf = Path.Combine(_tempDir, "corrupt.pdf");
        File.WriteAllText(fakePdf, "NOT_A_PDF_HEADER_CONTENT");

        Assert.Throws<PdfSecurityException>(() => PdfInputValidator.ValidateExistingPdf(fakePdf));
        Assert.Throws<PdfSecurityException>(() => PdfInputValidator.EnsurePathWithinDirectory(_tempDir, @"..\outside.pdf"));
    }

    [Fact]
    public async Task OpenSourceEngine_CreateMergeRotateSplitAndMetadata_WorksEndToEnd()
    {
        var engine = new OpenSourcePdfEngine();
        var pdf1 = Path.Combine(_tempDir, "doc1.pdf");
        var pdf2 = Path.Combine(_tempDir, "doc2.pdf");
        var merged = Path.Combine(_tempDir, "merged.pdf");
        var rotated = Path.Combine(_tempDir, "rotated.pdf");

        await engine.CreateNewAsync(pdf1, initialPages: 2);
        await engine.CreateNewAsync(pdf2, initialPages: 1);
        PdfInputValidator.ValidateExistingPdf(pdf1);

        await engine.MergeAsync([pdf1, pdf2], merged);
        var opened = await engine.OpenAsync(merged);
        Assert.Equal(3, opened.PageCount);

        await engine.RotatePagesAsync(merged, [1], 90, rotated);
        var rotatedInfo = await engine.OpenAsync(rotated);
        Assert.Equal(90, rotatedInfo.Pages[0].RotationDegrees);

        await Assert.ThrowsAsync<EngineCapabilityNotSupportedException>(
            () => engine.ApplyPermanentRedactionAsync(rotated, 1, 0, 0, 50, 50, Path.Combine(_tempDir, "redacted.pdf")));
    }

    [Fact]
    public async Task RenderPage_ReturnsRenderedPageBitmap()
    {
        var engine = new OpenSourcePdfEngine();
        var pdf = Path.Combine(_tempDir, "render.pdf");
        await engine.CreateNewAsync(pdf, initialPages: 2);

        var rendered = await engine.RenderPageAsync(pdf, pageNumber: 2, dpi: 150);

        Assert.Equal(2, rendered.PageNumber);
        Assert.True(rendered.PixelWidth > 0);
        Assert.True(rendered.PixelHeight > rendered.PixelWidth); // portrait page
        Assert.Equal(rendered.PixelWidth * rendered.PixelHeight * 4, rendered.BgraPixels.Length);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => engine.RenderPageAsync(pdf, pageNumber: 99));
    }

    [Fact]
    public async Task SafeFileSave_WritesAtomicallyAndPreservesBackup()
    {
        var saver = new SafeFileSaveService();
        var target = Path.Combine(_tempDir, "target.pdf");
        var staged = Path.Combine(_tempDir, "staged.pdf");
        await File.WriteAllTextAsync(target, "%PDF-1.4 original");
        await File.WriteAllTextAsync(staged, "%PDF-1.4 updated");

        await saver.AtomicSaveAsync(staged, target, keepBackup: true);

        Assert.Equal("%PDF-1.4 updated", await File.ReadAllTextAsync(target));
        Assert.True(File.Exists(target + ".bak"));
    }

    [Fact]
    public async Task SqliteRepository_PersistsRecentLibraryAndRecoverySnapshots()
    {
        var dbPath = Path.Combine(_tempDir, "test.db");
        var repo = new SqliteDocumentLibraryRepository(dbPath);
        await repo.InitializeAsync();

        await repo.AddOrUpdateRecentAsync(new RecentDocumentRecord
        {
            FilePath = @"C:\Docs\Spec.pdf",
            DisplayName = "Spec.pdf",
            LastOpenedUtc = DateTimeOffset.UtcNow
        });

        var recents = await repo.GetRecentDocumentsAsync();
        Assert.Single(recents);
        Assert.Equal("Spec.pdf", recents[0].DisplayName);

        var sessionId = Guid.NewGuid();
        await repo.SaveSnapshotAsync(new RecoverySnapshot
        {
            SessionId = sessionId,
            OriginalPath = @"C:\Docs\Spec.pdf",
            RecoveryFilePath = Path.Combine(_tempDir, "rec.pdf"),
            CapturedUtc = DateTimeOffset.UtcNow
        });
        Assert.Single(await repo.GetPendingSnapshotsAsync());
        await repo.RemoveSnapshotAsync(sessionId);
        Assert.Empty(await repo.GetPendingSnapshotsAsync());
    }

    [Fact]
    public async Task OptionalAiAssistant_EnforcesExplicitConsentGate()
    {
        var ai = new OptionalAiAssistantService();
        await Assert.ThrowsAsync<PdfSecurityException>(() => ai.SummarizeLocallyAsync("Sample contract dated 2026-12-11."));

        ai.SetConsent(true);
        var refs = await ai.ExtractKeyDatesAndReferencesLocallyAsync("Contract INV-202601 signed on 2026-12-11.");
        Assert.Contains("Date: 2026-12-11", refs);
        Assert.Contains("Ref: INV-202601", refs);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
