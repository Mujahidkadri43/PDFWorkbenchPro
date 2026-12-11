using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Domain.Interfaces;

public interface ICloudStorageProvider
{
    string ProviderName { get; }
    CloudSyncStatus Status { get; }

    Task<CloudAccountInfo> ConnectAsync(CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);
    Task<CloudAccountInfo?> TryRestoreSessionAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CloudItem>> ListFolderAsync(string? folderId = null, CancellationToken ct = default);
    Task DownloadFileAsync(string itemId, string localDestinationPath, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);
    Task<CloudItem> UploadFileAsync(string localFilePath, string? targetFolderId, string remoteFileName, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);
    Task<CloudItem> SaveModifiedFileAsync(string localFilePath, string existingItemId, string expectedETag, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);

    Task<CloudItem> CreateFolderAsync(string? parentFolderId, string folderName, CancellationToken ct = default);
    Task<CloudItem> RenameItemAsync(string itemId, string newName, CancellationToken ct = default);
    Task DeleteItemAsync(string itemId, CancellationToken ct = default);
}
