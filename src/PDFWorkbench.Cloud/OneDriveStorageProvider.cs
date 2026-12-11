using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Graph.Drives.Item.Items.Item.CreateUploadSession;
using Microsoft.Graph.Models;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Microsoft.Kiota.Abstractions.Authentication;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Cloud;

public sealed class OneDriveStorageProvider : ICloudStorageProvider
{
    private readonly OneDriveOptions _options;
    private readonly ILogger<OneDriveStorageProvider> _logger;
    private IPublicClientApplication? _pca;
    private GraphServiceClient? _graphClient;
    private IAccount? _currentAccount;
    private string? _cachedDriveId;

    public string ProviderName => "Microsoft OneDrive";
    public CloudSyncStatus Status { get; private set; } = CloudSyncStatus.Disconnected;

    public OneDriveStorageProvider(OneDriveOptions options, ILogger<OneDriveStorageProvider> logger)
    {
        _options = options;
        _logger = logger;
    }

    private async Task<IPublicClientApplication> GetOrCreateMsalClientAsync()
    {
        if (_pca != null) return _pca;
        if (string.IsNullOrWhiteSpace(_options.ClientId))
            throw new CloudAuthenticationException("OneDrive Client ID is not configured. Open Settings -> OneDrive to set your Entra ID Public Client ID.");

        _pca = PublicClientApplicationBuilder
            .Create(_options.ClientId)
            .WithAuthority($"https://login.microsoftonline.com/{_options.TenantId}")
            .WithRedirectUri(_options.RedirectUri)
            .Build();

        // Secure Windows DPAPI encrypted token cache
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PDFWorkbenchPro", "AuthCache");
        Directory.CreateDirectory(cacheDir);
        var storageProps = new StorageCreationPropertiesBuilder("msal_token_cache.bin", cacheDir).Build();
        var cacheHelper = await MsalCacheHelper.CreateAsync(storageProps);
        cacheHelper.RegisterCache(_pca.UserTokenCache);
        return _pca;
    }

    public async Task<CloudAccountInfo> ConnectAsync(CancellationToken ct = default)
    {
        Status = CloudSyncStatus.Connecting;
        try
        {
            var pca = await GetOrCreateMsalClientAsync();
            AuthenticationResult authResult;
            var accounts = await pca.GetAccountsAsync();
            var existing = accounts.FirstOrDefault();

            try
            {
                if (existing != null)
                    authResult = await pca.AcquireTokenSilent(_options.Scopes, existing).ExecuteAsync(ct);
                else
                    throw new MsalUiRequiredException("no_account", "Interactive sign-in required.");
            }
            catch (MsalUiRequiredException)
            {
                // Authorization Code Flow with PKCE via system browser
                authResult = await pca.AcquireTokenInteractive(_options.Scopes)
                    .WithUseEmbeddedWebView(false)
                    .ExecuteAsync(ct);
            }

            _currentAccount = authResult.Account;
            _graphClient = BuildGraphClient(pca, _currentAccount);
            var me = await _graphClient.Me.GetAsync(cancellationToken: ct);
            var drive = await _graphClient.Me.Drive.GetAsync(cancellationToken: ct);
            _cachedDriveId = drive?.Id;

            Status = CloudSyncStatus.Connected;
            return new CloudAccountInfo
            {
                DisplayName = me?.DisplayName ?? _currentAccount.Username,
                Email = me?.Mail ?? me?.UserPrincipalName ?? _currentAccount.Username,
                TenantId = authResult.TenantId ?? string.Empty,
                AccountType = authResult.TenantId == "9188040d-6c67-4c5b-b112-36a304b66dad" ? "Personal Microsoft Account" : "Microsoft 365 Work/Business"
            };
        }
        catch (Exception ex) when (ex is not CloudAuthenticationException)
        {
            Status = CloudSyncStatus.Error;
            _logger.LogError(ex, "OneDrive authentication failed.");
            throw new CloudAuthenticationException($"OneDrive sign-in failed: {ex.Message}", ex);
        }
    }

    public async Task<CloudAccountInfo?> TryRestoreSessionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId)) return null;
        try
        {
            var pca = await GetOrCreateMsalClientAsync();
            var accounts = await pca.GetAccountsAsync();
            var existing = accounts.FirstOrDefault();
            if (existing == null) return null;

            var auth = await pca.AcquireTokenSilent(_options.Scopes, existing).ExecuteAsync(ct);
            _currentAccount = auth.Account;
            _graphClient = BuildGraphClient(pca, _currentAccount);
            var drive = await _graphClient.Me.Drive.GetAsync(cancellationToken: ct);
            _cachedDriveId = drive?.Id;
            Status = CloudSyncStatus.Connected;
            return new CloudAccountInfo { DisplayName = _currentAccount.Username, Email = _currentAccount.Username };
        }
        catch
        {
            Status = CloudSyncStatus.Disconnected;
            return null;
        }
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (_pca != null)
        {
            var accounts = await _pca.GetAccountsAsync();
            foreach (var acc in accounts)
                await _pca.RemoveAsync(acc);
        }
        _currentAccount = null;
        _graphClient = null;
        _cachedDriveId = null;
        Status = CloudSyncStatus.Disconnected;
    }

    public async Task<IReadOnlyList<CloudItem>> ListFolderAsync(string? folderId = null, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        var itemId = string.IsNullOrWhiteSpace(folderId) ? "root" : folderId;
        var response = await graph.Drives[driveId].Items[itemId].Children.GetAsync(cancellationToken: ct);
        var items = response?.Value ?? [];

        return items.Select(i => new CloudItem
        {
            Id = i.Id ?? string.Empty,
            Name = i.Name ?? string.Empty,
            IsFolder = i.Folder != null,
            SizeBytes = i.Size ?? 0,
            LastModified = i.LastModifiedDateTime ?? DateTimeOffset.MinValue,
            ETag = i.ETag ?? string.Empty,
            ParentPath = i.ParentReference?.Path ?? "/"
        }).OrderByDescending(i => i.IsFolder).ThenBy(i => i.Name).ToList();
    }

    public async Task DownloadFileAsync(string itemId, string localDestinationPath, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        Status = CloudSyncStatus.Syncing;
        try
        {
            var meta = await graph.Drives[driveId].Items[itemId].GetAsync(cancellationToken: ct);
            long totalSize = meta?.Size ?? 0;
            await using var stream = await graph.Drives[driveId].Items[itemId].Content.GetAsync(cancellationToken: ct)
                                     ?? throw new PdfWorkbenchException("OneDrive returned an empty content stream.");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(localDestinationPath))!);
            await using var file = new FileStream(localDestinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                totalRead += read;
                progress?.Report(new CloudTransferProgress
                {
                    BytesTransferred = totalRead,
                    TotalBytes = totalSize,
                    StatusMessage = $"Downloading {meta?.Name}..."
                });
            }
            Status = CloudSyncStatus.Connected;
        }
        catch
        {
            Status = CloudSyncStatus.Error;
            throw;
        }
    }

    public async Task<CloudItem> UploadFileAsync(string localFilePath, string? targetFolderId, string remoteFileName, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        Status = CloudSyncStatus.Syncing;
        try
        {
            var parentId = string.IsNullOrWhiteSpace(targetFolderId) ? "root" : targetFolderId;
            await using var fileStream = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var sessionRequest = new CreateUploadSessionPostRequestBody
            {
                Item = new DriveItemUploadableProperties
                {
                    AdditionalData = new Dictionary<string, object> { ["@microsoft.graph.conflictBehavior"] = "rename" }
                }
            };

            var session = await graph.Drives[driveId].Items[parentId]
                .ItemWithPath(remoteFileName)
                .CreateUploadSession
                .PostAsync(sessionRequest, cancellationToken: ct);

            var uploadTask = new LargeFileUploadTask<DriveItem>(session, fileStream, maxSliceSize: 320 * 1024);
            var progressAdapter = new Progress<long>(bytes =>
                progress?.Report(new CloudTransferProgress
                {
                    BytesTransferred = bytes,
                    TotalBytes = fileStream.Length,
                    StatusMessage = $"Uploading {remoteFileName}..."
                }));

            var result = await uploadTask.UploadAsync(progressAdapter);
            if (!result.UploadSucceeded || result.ItemResponse == null)
                throw new PdfWorkbenchException("OneDrive upload did not complete.");

            Status = CloudSyncStatus.Connected;
            var uploaded = result.ItemResponse;
            return new CloudItem
            {
                Id = uploaded.Id ?? string.Empty,
                Name = uploaded.Name ?? remoteFileName,
                SizeBytes = uploaded.Size ?? fileStream.Length,
                LastModified = uploaded.LastModifiedDateTime ?? DateTimeOffset.UtcNow,
                ETag = uploaded.ETag ?? string.Empty
            };
        }
        catch
        {
            Status = CloudSyncStatus.Error;
            throw;
        }
    }

    public async Task<CloudItem> SaveModifiedFileAsync(string localFilePath, string existingItemId, string expectedETag, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        var remoteMeta = await graph.Drives[driveId].Items[existingItemId].GetAsync(cancellationToken: ct)
                         ?? throw new PdfWorkbenchException("Remote OneDrive file no longer exists.");

        if (!string.IsNullOrEmpty(expectedETag) && !string.Equals(remoteMeta.ETag, expectedETag, StringComparison.Ordinal))
        {
            Status = CloudSyncStatus.Conflict;
            throw new CloudConflictException(existingItemId, expectedETag, remoteMeta.ETag ?? string.Empty);
        }

        await using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var updated = await graph.Drives[driveId].Items[existingItemId].Content.PutAsync(fs, cancellationToken: ct)
                      ?? throw new PdfWorkbenchException("Failed to update remote OneDrive file.");

        progress?.Report(new CloudTransferProgress { BytesTransferred = fs.Length, TotalBytes = fs.Length, StatusMessage = "Saved to OneDrive" });
        Status = CloudSyncStatus.Connected;
        return new CloudItem
        {
            Id = updated.Id ?? existingItemId,
            Name = updated.Name ?? remoteMeta.Name ?? string.Empty,
            SizeBytes = updated.Size ?? fs.Length,
            LastModified = updated.LastModifiedDateTime ?? DateTimeOffset.UtcNow,
            ETag = updated.ETag ?? string.Empty
        };
    }

    public async Task<CloudItem> CreateFolderAsync(string? parentFolderId, string folderName, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        var parentId = string.IsNullOrWhiteSpace(parentFolderId) ? "root" : parentFolderId;
        var created = await graph.Drives[driveId].Items[parentId].Children.PostAsync(new DriveItem
        {
            Name = folderName,
            Folder = new Folder()
        }, cancellationToken: ct) ?? throw new PdfWorkbenchException("Failed to create OneDrive folder.");

        return new CloudItem { Id = created.Id ?? string.Empty, Name = created.Name ?? folderName, IsFolder = true };
    }

    public async Task<CloudItem> RenameItemAsync(string itemId, string newName, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        var updated = await graph.Drives[driveId].Items[itemId].PatchAsync(new DriveItem { Name = newName }, cancellationToken: ct)
                      ?? throw new PdfWorkbenchException("Failed to rename OneDrive item.");
        return new CloudItem { Id = updated.Id ?? itemId, Name = updated.Name ?? newName, ETag = updated.ETag ?? string.Empty };
    }

    public async Task DeleteItemAsync(string itemId, CancellationToken ct = default)
    {
        var (graph, driveId) = EnsureConnected();
        await graph.Drives[driveId].Items[itemId].DeleteAsync(cancellationToken: ct);
    }

    private (GraphServiceClient Graph, string DriveId) EnsureConnected()
    {
        if (_graphClient == null || string.IsNullOrWhiteSpace(_cachedDriveId))
            throw new CloudAuthenticationException("OneDrive is not connected. Sign in first.");
        return (_graphClient, _cachedDriveId);
    }

    private GraphServiceClient BuildGraphClient(IPublicClientApplication pca, IAccount account)
    {
        var provider = new BaseBearerTokenAuthenticationProvider(new MsalAccessTokenProvider(pca, account, _options.Scopes));
        return new GraphServiceClient(provider);
    }

    private sealed class MsalAccessTokenProvider(IPublicClientApplication pca, IAccount account, string[] scopes) : IAccessTokenProvider
    {
        public AllowedHostsValidator AllowedHostsValidator { get; } = new();

        public async Task<string> GetAuthorizationTokenAsync(Uri uri, Dictionary<string, object>? additionalAuthenticationContext = null, CancellationToken cancellationToken = default)
        {
            var result = await pca.AcquireTokenSilent(scopes, account).ExecuteAsync(cancellationToken);
            return result.AccessToken;
        }
    }
}
