using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PDFWorkbench.Cloud.OAuth;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Cloud;

/// <summary>Dropbox via API v2 REST + OAuth 2.0 PKCE (scoped app, fixed loopback redirect).</summary>
public sealed class DropboxStorageProvider : OAuthCloudProviderBase
{
    private const string ApiBase = "https://api.dropboxapi.com/2";
    private const string ContentBase = "https://content.dropboxapi.com/2";
    private readonly DropboxOptions _options;

    public DropboxStorageProvider(DropboxOptions options, ILogger<DropboxStorageProvider> logger)
        : base(logger) => _options = options;

    public override string ProviderName => "Dropbox";
    protected override string StorageKey => "dropbox";
    protected override int RedirectPort => 53682; // Must match the redirect URI in the Dropbox console.

    protected override void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.AppKey))
            throw new CloudAuthenticationException(
                "Dropbox is not set up yet. Open Settings, paste your Dropbox App Key " +
                "(see CLOUD_SETUP.md for the Dropbox app setup), then click Connect.");
    }

    protected override string BuildAuthorizationUrl(string redirectUri, string codeChallenge, string state) =>
        Pkce.BuildDropboxAuthorizationUrl(_options.AppKey, _options.RedirectUri, _options.Scopes, codeChallenge, state);

    private protected override Task<StoredTokens> ExchangeCodeAsync(string code, string redirectUri, string codeVerifier, CancellationToken ct) =>
        PostTokenFormAsync(Http, "https://api.dropboxapi.com/oauth2/token", new Dictionary<string, string>
        {
            ["code"] = code,
            ["grant_type"] = "authorization_code",
            ["client_id"] = _options.AppKey,
            ["redirect_uri"] = _options.RedirectUri,
            ["code_verifier"] = codeVerifier
        }, ProviderName, ct);

    private protected override async Task<StoredTokens?> RefreshTokensAsync(StoredTokens current, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(current.RefreshToken)) return null;
        try
        {
            return await PostTokenFormAsync(Http, "https://api.dropboxapi.com/oauth2/token", new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = current.RefreshToken,
                ["client_id"] = _options.AppKey
            }, ProviderName, ct);
        }
        catch (CloudAuthenticationException)
        {
            return null;
        }
    }

    protected override async Task<CloudAccountInfo> GetAccountAsync(string accessToken, CancellationToken ct)
    {
        using var request = Authorized(HttpMethod.Post, $"{ApiBase}/users/get_current_account", accessToken);
        using var response = await Http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new CloudAuthenticationException($"Dropbox account lookup failed ({(int)response.StatusCode}): {Trim(body)}");
        using var doc = JsonDocument.Parse(body);
        var name = doc.RootElement.TryGetProperty("name", out var n)
            ? CloudItemMapping.GetString(n, "display_name") : string.Empty;
        return new CloudAccountInfo
        {
            DisplayName = name,
            Email = CloudItemMapping.GetString(doc.RootElement, "email"),
            AccountType = "Dropbox Account"
        };
    }

    private Task<JsonElement> RpcAsync(string endpoint, object? payload, CancellationToken ct, string operation) =>
        SendJsonAsync(token =>
        {
            var content = payload == null
                ? null
                : new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            return Authorized(HttpMethod.Post, $"{ApiBase}/{endpoint}", token, content);
        }, ct, operation);

    public override async Task<IReadOnlyList<CloudItem>> ListFolderAsync(string? folderId = null, CancellationToken ct = default)
    {
        var path = string.IsNullOrWhiteSpace(folderId) ? string.Empty : folderId;
        var items = new List<CloudItem>();
        var root = await RpcAsync("files/list_folder",
            new Dictionary<string, object>
            {
                ["path"] = path, ["recursive"] = false,
                ["include_deleted"] = false, ["limit"] = 2000
            }, ct, "list folder");
        while (true)
        {
            if (root.TryGetProperty("entries", out var entries))
                foreach (var entry in entries.EnumerateArray())
                    items.Add(CloudItemMapping.FromDropboxEntry(entry));
            var hasMore = root.TryGetProperty("has_more", out var hm) && hm.ValueKind == JsonValueKind.True;
            if (!hasMore) break;
            var cursor = CloudItemMapping.GetString(root, "cursor");
            root = await RpcAsync("files/list_folder/continue",
                new Dictionary<string, object> { ["cursor"] = cursor }, ct, "list folder");
        }
        return items.OrderByDescending(i => i.IsFolder).ThenBy(i => i.Name).ToList();
    }

    public override Task DownloadFileAsync(string itemId, string localDestinationPath,
        IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default) =>
        DownloadToFileAsync(token =>
        {
            var request = Authorized(HttpMethod.Post, $"{ContentBase}/files/download", token);
            request.Headers.Add("Dropbox-API-Arg",
                JsonSerializer.Serialize(new Dictionary<string, object> { ["path"] = itemId }));
            return request;
        }, localDestinationPath, Path.GetFileName(localDestinationPath), progress, ct);

    private async Task<string> ResolveFolderPathAsync(string? targetFolderId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(targetFolderId)) return string.Empty;
        if (targetFolderId.StartsWith('/')) return targetFolderId;
        var meta = await RpcAsync("files/get_metadata",
            new Dictionary<string, object> { ["path"] = targetFolderId }, ct, "look up folder");
        return CloudItemMapping.GetString(meta, "path_display");
    }

    private async Task<CloudItem> UploadContentAsync(
        string localFilePath, Dictionary<string, object> apiArg,
        string remoteFileName, IProgress<CloudTransferProgress>? progress, CancellationToken ct)
    {
        Status = CloudSyncStatus.Syncing;
        try
        {
            var fileInfo = new FileInfo(localFilePath);
            if (fileInfo.Length > 150L * 1024 * 1024)
                throw new PdfWorkbenchException(
                    "This file is larger than 150 MB, which is the single-upload limit used here. " +
                    "Please upload it with the Dropbox app instead.");
            var bytes = await File.ReadAllBytesAsync(localFilePath, ct);
            var root = await SendJsonAsync(token =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                var request = Authorized(HttpMethod.Post, $"{ContentBase}/files/upload", token, content);
                request.Headers.Add("Dropbox-API-Arg", JsonSerializer.Serialize(apiArg));
                return request;
            }, ct, "upload");
            Status = CloudSyncStatus.Connected;
            progress?.Report(new CloudTransferProgress
            {
                BytesTransferred = fileInfo.Length, TotalBytes = fileInfo.Length,
                StatusMessage = $"Saved {remoteFileName} to Dropbox"
            });
            return CloudItemMapping.FromDropboxEntry(root);
        }
        catch
        {
            Status = CloudSyncStatus.Error;
            throw;
        }
    }

    public override async Task<CloudItem> UploadFileAsync(string localFilePath, string? targetFolderId,
        string remoteFileName, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var folderPath = await ResolveFolderPathAsync(targetFolderId, ct);
        return await UploadContentAsync(localFilePath, new Dictionary<string, object>
        {
            ["path"] = $"{folderPath}/{remoteFileName}",
            ["mode"] = "add",
            ["autorename"] = true,
            ["mute"] = false
        }, remoteFileName, progress, ct);
    }

    public override async Task<CloudItem> SaveModifiedFileAsync(string localFilePath, string existingItemId,
        string expectedETag, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var meta = await RpcAsync("files/get_metadata",
            new Dictionary<string, object> { ["path"] = existingItemId }, ct, "check remote file");
        var currentRev = CloudItemMapping.GetString(meta, "rev");
        var remotePath = CloudItemMapping.GetString(meta, "path_display");
        if (!string.IsNullOrEmpty(expectedETag) &&
            !string.Equals(currentRev, expectedETag, StringComparison.Ordinal))
        {
            Status = CloudSyncStatus.Conflict;
            throw new CloudConflictException(existingItemId, expectedETag, currentRev);
        }
        return await UploadContentAsync(localFilePath, new Dictionary<string, object>
        {
            ["path"] = string.IsNullOrEmpty(remotePath) ? existingItemId : remotePath,
            ["mode"] = new Dictionary<string, object>
            {
                [".tag"] = "update",
                ["update"] = currentRev
            },
            ["autorename"] = false,
            ["mute"] = false
        }, Path.GetFileName(localFilePath), progress, ct);
    }

    public override async Task<CloudItem> CreateFolderAsync(string? parentFolderId, string folderName, CancellationToken ct = default)
    {
        var parentPath = await ResolveFolderPathAsync(parentFolderId, ct);
        var root = await RpcAsync("files/create_folder_v2",
            new Dictionary<string, object>
            {
                ["path"] = $"{parentPath}/{folderName}",
                ["autorename"] = false
            }, ct, "create folder");
        return root.TryGetProperty("metadata", out var meta)
            ? CloudItemMapping.FromDropboxEntry(meta)
            : new CloudItem { Name = folderName, IsFolder = true };
    }

    public override async Task<CloudItem> RenameItemAsync(string itemId, string newName, CancellationToken ct = default)
    {
        var meta = await RpcAsync("files/get_metadata",
            new Dictionary<string, object> { ["path"] = itemId }, ct, "look up file");
        var pathDisplay = CloudItemMapping.GetString(meta, "path_display");
        var parent = pathDisplay[..Math.Max(0, pathDisplay.LastIndexOf('/'))];
        var root = await RpcAsync("files/move_v2",
            new Dictionary<string, object>
            {
                ["from_path"] = itemId,
                ["to_path"] = $"{parent}/{newName}",
                ["autorename"] = false
            }, ct, "rename");
        return root.TryGetProperty("metadata", out var moved)
            ? CloudItemMapping.FromDropboxEntry(moved)
            : new CloudItem { Id = itemId, Name = newName };
    }

    public override async Task DeleteItemAsync(string itemId, CancellationToken ct = default) =>
        await RpcAsync("files/delete_v2",
            new Dictionary<string, object> { ["path"] = itemId }, ct, "delete");
}
