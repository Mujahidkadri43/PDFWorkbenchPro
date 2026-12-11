using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Domain.Interfaces;

public interface IDocumentLibraryRepository
{
    Task InitializeAsync(CancellationToken ct = default);
    Task AddOrUpdateRecentAsync(RecentDocumentRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<RecentDocumentRecord>> GetRecentDocumentsAsync(int limit = 20, CancellationToken ct = default);

    Task UpsertLibraryDocumentAsync(LibraryDocumentRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<LibraryDocumentRecord>> SearchLibraryAsync(string? query = null, string? category = null, string? tag = null, CancellationToken ct = default);
}

public interface IRecoveryRepository
{
    Task SaveSnapshotAsync(RecoverySnapshot snapshot, CancellationToken ct = default);
    Task RemoveSnapshotAsync(Guid sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<RecoverySnapshot>> GetPendingSnapshotsAsync(CancellationToken ct = default);
}

public interface ISettingsService
{
    Task<WorkspaceLayoutState> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(WorkspaceLayoutState state, CancellationToken ct = default);
}

public interface ISecureFileService
{
    void ValidatePdfInput(string filePath);
    string EnsureSafePath(string baseDirectory, string relativeOrUserPath);
    Task AtomicSaveAsync(string tempSourcePath, string targetPath, bool keepBackup = true, CancellationToken ct = default);
}

public interface IAiDocumentAssistant
{
    bool IsConsentGranted { get; }
    void SetConsent(bool granted);
    Task<string> SummarizeLocallyAsync(string extractedText, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ExtractKeyDatesAndReferencesLocallyAsync(string extractedText, CancellationToken ct = default);
}
