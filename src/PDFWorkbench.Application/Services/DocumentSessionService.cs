using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Application.Services;

public sealed class DocumentSessionService
{
    private readonly IPdfEngine _engine;
    private readonly ISecureFileService _secureFiles;
    private readonly IDocumentLibraryRepository _library;
    private readonly IRecoveryRepository _recovery;

    public DocumentSessionService(
        IPdfEngine engine,
        ISecureFileService secureFiles,
        IDocumentLibraryRepository library,
        IRecoveryRepository recovery)
    {
        _engine = engine;
        _secureFiles = secureFiles;
        _library = library;
        _recovery = recovery;
    }

    public async Task<PdfDocumentHandle> OpenValidatedAsync(string filePath, string? password = null, CancellationToken ct = default)
    {
        _secureFiles.ValidatePdfInput(filePath);
        var handle = await _engine.OpenAsync(filePath, password, ct);
        await _library.AddOrUpdateRecentAsync(new RecentDocumentRecord
        {
            FilePath = handle.FilePath,
            DisplayName = handle.DisplayName,
            LastOpenedUtc = DateTimeOffset.UtcNow
        }, ct);
        return handle;
    }

    public async Task SaveSafelyAsync(PdfDocumentHandle handle, string stagedModifiedPath, string destinationPath, CancellationToken ct = default)
    {
        await _secureFiles.AtomicSaveAsync(stagedModifiedPath, destinationPath, keepBackup: true, ct);
        handle.FilePath = Path.GetFullPath(destinationPath);
        handle.DisplayName = Path.GetFileName(destinationPath);
        handle.IsDirty = false;
        await _recovery.RemoveSnapshotAsync(handle.SessionId, ct);
    }
}
