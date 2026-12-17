using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PDFWorkbench.Cloud.OAuth;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Cloud;

/// <summary>Google Drive via Drive API v3 REST + OAuth 2.0 PKCE (desktop client).</summary>
public sealed class GoogleDriveStorageProvider : OAuthCloudProviderBase
{
    private const string ApiBase = "https://www.googleapis.com/drive/v3";
    private const string UploadBase = "https://www.googleapis.com/upload/drive/v3";
    private const string FileFields = "id,name,mimeType,size,modifiedTime,md5Checksum";
    private readonly GoogleDriveOptions _options;

    public GoogleDriveStorageProvider(GoogleDriveOptions options, ILogger<GoogleDriveStorageProvider> logger)
        : base(logger) => _options = options;

    public override string ProviderName => "Google Drive";
    protected override string StorageKey => "google";
    protected override int RedirectPort => 0; // Google desktop clients allow any loopback port.

    protected override void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId) || string.IsNullOrWhiteSpace(_options.ClientSecret))
            throw new CloudAuthenticationException(
                "Google Drive is not set up yet. Open Settings, paste your Google Client ID and Client Secret " +
                "(see CLOUD_SETUP.md for the 5-minute Google Cloud setup), then click Connect.");
    }

    protected override string BuildAuthorizationUrl(string redirectUri, string codeChallenge, string state) =>
        Pkce.BuildGoogleAuthorizationUrl(_options.ClientId, redirectUri, _options.Scopes, codeChallenge, state);

    private protected override Task<StoredTokens> ExchangeCodeAsync(string code, string redirectUri, string codeVerifier, CancellationToken ct) =>
        PostTokenFormAsync(Http, "https://oauth2.googleapis.com/token", new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = codeVerifier
        }, ProviderName, ct);

    private protected override async Task<StoredTokens?> RefreshTokensAsync(StoredTokens current, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(current.RefreshToken)) return null;
        try
        {
            return await PostTokenFormAsync(Http, "https://oauth2.googleapis.com/token", new Dictionary<string, string>
            {
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["refresh_token"] = current.RefreshToken,
                ["grant_type"] = "refresh_token"
            }, ProviderName, ct);
        }
        catch (CloudAuthenticationException)
        {
            return null;
        }
    }

    protected override async Task<CloudAccountInfo> GetAccountAsync(string accessToken, CancellationToken ct)
    {
        using var request = Authorized(HttpMethod.Get,
            $"{ApiBase}/about?fields=user(displayName,emailAddress)", accessToken);
        using var response = await Http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new CloudAuthenticationException($"Google Drive account lookup failed ({(int)response.StatusCode}): {Trim(body)}");
        using var doc = JsonDocument.Parse(body);
        var user = doc.RootElement.GetProperty("user");
        return new CloudAccountInfo
        {
            DisplayName = CloudItemMapping.GetString(user, "displayName"),
            Email = CloudItemMapping.GetString(user, "emailAddress"),
            AccountType = "Google Account"
        };
    }

    public override async Task<IReadOnlyList<CloudItem>> ListFolderAsync(string? folderId = null, CancellationToken ct = default)
    {
        var parent = string.IsNullOrWhiteSpace(folderId) ? "root" : folderId;
        var items = new List<CloudItem>();
        string? pageToken = null;
        do
        {
            var query = Uri.EscapeDataString($"'{parent}' in parents and trashed = false");
            var url = $"{ApiBase}/files?q={query}&fields=nextPageToken,files({FileFields})&pageSize=1000&orderBy=folder,name" +
                      (pageToken == null ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}");
            var root = await SendJsonAsync(token => Authorized(HttpMethod.Get, url, token), ct, "list folder");
            if (root.TryGetProperty("files", out var files))
                foreach (var file in files.EnumerateArray())
                    items.Add(CloudItemMapping.FromGoogleDriveFile(file));
            pageToken = CloudItemMapping.GetString(root, "nextPageToken");
            if (string.IsNullOrEmpty(pageToken)) pageToken = null;
        } while (pageToken != null);

        return items.OrderByDescending(i => i.IsFolder).ThenBy(i => i.Name).ToList();
    }

    public override Task DownloadFileAsync(string itemId, string localDestinationPath,
        IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default) =>
        DownloadToFileAsync(
            token => Authorized(HttpMethod.Get, $"{ApiBase}/files/{Uri.EscapeDataString(itemId)}?alt=media", token),
            localDestinationPath, Path.GetFileName(localDestinationPath), progress, ct);

    public override async Task<CloudItem> UploadFileAsync(string localFilePath, string? targetFolderId,
        string remoteFileName, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        var metadata = new Dictionary<string, object>
        {
            ["name"] = remoteFileName,
            ["parents"] = new[] { string.IsNullOrWhiteSpace(targetFolderId) ? "root" : targetFolderId }
        };
        return await ResumableUploadAsync(
            $"{UploadBase}/files?uploadType=resumable&fields={FileFields}",
            HttpMethod.Post, metadata, localFilePath, remoteFileName, progress, ct);
    }

    public override async Task<CloudItem> SaveModifiedFileAsync(string localFilePath, string existingItemId,
        string expectedETag, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(expectedETag))
        {
            var meta = await SendJsonAsync(
                token => Authorized(HttpMethod.Get,
                    $"{ApiBase}/files/{Uri.EscapeDataString(existingItemId)}?fields={FileFields}", token),
                ct, "check remote file");
            var currentETag = CloudItemMapping.GetString(meta, "md5Checksum");
            if (!string.IsNullOrEmpty(currentETag) &&
                !string.Equals(currentETag, expectedETag, StringComparison.OrdinalIgnoreCase))
            {
                Status = CloudSyncStatus.Conflict;
                throw new CloudConflictException(existingItemId, expectedETag, currentETag);
            }
        }
        return await ResumableUploadAsync(
            $"{UploadBase}/files/{Uri.EscapeDataString(existingItemId)}?uploadType=resumable&fields={FileFields}",
            HttpMethod.Patch, metadata: null, localFilePath, Path.GetFileName(localFilePath), progress, ct);
    }

    /// <summary>Google resumable upload: start session, then PUT the file in 8 MB chunks.</summary>
    private async Task<CloudItem> ResumableUploadAsync(
        string sessionUrl, HttpMethod sessionMethod, Dictionary<string, object>? metadata,
        string localFilePath, string remoteFileName,
        IProgress<CloudTransferProgress>? progress, CancellationToken ct)
    {
        Status = CloudSyncStatus.Syncing;
        try
        {
            var fileInfo = new FileInfo(localFilePath);
            string uploadUri;
            using (var sessionResponse = await SendAuthorizedAsync(token =>
            {
                var request = Authorized(sessionMethod, sessionUrl, token);
                request.Headers.Add("X-Upload-Content-Type", "application/pdf");
                request.Headers.Add("X-Upload-Content-Length", fileInfo.Length.ToString());
                if (metadata != null)
                    request.Content = new StringContent(
                        JsonSerializer.Serialize(metadata), Encoding.UTF8, "application/json");
                return request;
            }, ct))
            {
                if (!sessionResponse.IsSuccessStatusCode)
                {
                    var body = await sessionResponse.Content.ReadAsStringAsync(ct);
                    throw new PdfWorkbenchException(
                        $"Google Drive upload could not start ({(int)sessionResponse.StatusCode}): {Trim(body)}");
                }
                uploadUri = sessionResponse.Headers.Location?.ToString()
                    ?? throw new PdfWorkbenchException("Google Drive did not return an upload session URL.");
            }

            const int chunkSize = 8 * 1024 * 1024;
            await using var file = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            long offset = 0;
            string? finalBody = null;
            while (offset < fileInfo.Length || fileInfo.Length == 0)
            {
                var toRead = (int)Math.Min(chunkSize, fileInfo.Length - offset);
                var chunk = new byte[toRead];
                var read = await file.ReadAsync(chunk.AsMemory(0, toRead), ct);
                using var content = new ByteArrayContent(chunk, 0, read);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                if (fileInfo.Length > 0)
                    content.Headers.ContentRange = new ContentRangeHeaderValue(offset, offset + read - 1, fileInfo.Length);

                using var response = await Http.PutAsync(uploadUri, content, ct);
                var body = await response.Content.ReadAsStringAsync(ct);
                if (response.StatusCode == System.Net.HttpStatusCode.OK ||
                    response.StatusCode == System.Net.HttpStatusCode.Created)
                {
                    finalBody = body;
                    offset = fileInfo.Length;
                    break;
                }
                if ((int)response.StatusCode != 308)
                    throw new PdfWorkbenchException(
                        $"Google Drive upload failed ({(int)response.StatusCode}): {Trim(body)}");
                offset += read;
                progress?.Report(new CloudTransferProgress
                {
                    BytesTransferred = offset,
                    TotalBytes = fileInfo.Length,
                    StatusMessage = $"Uploading {remoteFileName} to Google Drive..."
                });
                if (fileInfo.Length == 0) break;
            }

            Status = CloudSyncStatus.Connected;
            progress?.Report(new CloudTransferProgress
            {
                BytesTransferred = fileInfo.Length, TotalBytes = fileInfo.Length,
                StatusMessage = "Saved to Google Drive"
            });
            if (string.IsNullOrEmpty(finalBody))
                return new CloudItem { Name = remoteFileName, SizeBytes = fileInfo.Length, LastModified = DateTimeOffset.UtcNow };
            using var doc = JsonDocument.Parse(finalBody);
            return CloudItemMapping.FromGoogleDriveFile(doc.RootElement);
        }
        catch
        {
            Status = CloudSyncStatus.Error;
            throw;
        }
    }

    public override async Task<CloudItem> CreateFolderAsync(string? parentFolderId, string folderName, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["name"] = folderName,
            ["mimeType"] = CloudItemMapping.GoogleFolderMimeType,
            ["parents"] = new[] { string.IsNullOrWhiteSpace(parentFolderId) ? "root" : parentFolderId }
        });
        var root = await SendJsonAsync(token => Authorized(HttpMethod.Post,
            $"{ApiBase}/files?fields={FileFields}", token,
            new StringContent(payload, Encoding.UTF8, "application/json")), ct, "create folder");
        return CloudItemMapping.FromGoogleDriveFile(root);
    }

    public override async Task<CloudItem> RenameItemAsync(string itemId, string newName, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object> { ["name"] = newName });
        var root = await SendJsonAsync(token => Authorized(HttpMethod.Patch,
            $"{ApiBase}/files/{Uri.EscapeDataString(itemId)}?fields={FileFields}", token,
            new StringContent(payload, Encoding.UTF8, "application/json")), ct, "rename");
        return CloudItemMapping.FromGoogleDriveFile(root);
    }

    public override async Task DeleteItemAsync(string itemId, CancellationToken ct = default)
    {
        // Move to trash instead of permanently deleting.
        var payload = JsonSerializer.Serialize(new Dictionary<string, object> { ["trashed"] = true });
        await SendJsonAsync(token => Authorized(HttpMethod.Patch,
            $"{ApiBase}/files/{Uri.EscapeDataString(itemId)}", token,
            new StringContent(payload, Encoding.UTF8, "application/json")), ct, "delete");
    }
}
