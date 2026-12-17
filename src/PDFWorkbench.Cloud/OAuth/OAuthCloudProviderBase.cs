using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Cloud.OAuth;

/// <summary>
/// Shared OAuth 2.0 Authorization Code + PKCE flow (system browser + loopback
/// redirect), DPAPI token storage and silent refresh for REST cloud providers.
/// </summary>
public abstract class OAuthCloudProviderBase : ICloudStorageProvider
{
    protected readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly ILogger _logger;
    private StoredTokens? _tokens;

    protected OAuthCloudProviderBase(ILogger logger) => _logger = logger;

    public abstract string ProviderName { get; }
    public CloudSyncStatus Status { get; protected set; } = CloudSyncStatus.Disconnected;

    /// <summary>Short key used for the encrypted token file, e.g. "google".</summary>
    protected abstract string StorageKey { get; }
    /// <summary>Fixed loopback port, or 0 for an ephemeral port.</summary>
    protected abstract int RedirectPort { get; }
    /// <summary>Throws a friendly CloudAuthenticationException when settings are missing.</summary>
    protected abstract void EnsureConfigured();
    protected abstract string BuildAuthorizationUrl(string redirectUri, string codeChallenge, string state);
    private protected abstract Task<StoredTokens> ExchangeCodeAsync(string code, string redirectUri, string codeVerifier, CancellationToken ct);
    private protected abstract Task<StoredTokens?> RefreshTokensAsync(StoredTokens current, CancellationToken ct);
    protected abstract Task<CloudAccountInfo> GetAccountAsync(string accessToken, CancellationToken ct);

    public abstract Task<IReadOnlyList<CloudItem>> ListFolderAsync(string? folderId = null, CancellationToken ct = default);
    public abstract Task DownloadFileAsync(string itemId, string localDestinationPath, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);
    public abstract Task<CloudItem> UploadFileAsync(string localFilePath, string? targetFolderId, string remoteFileName, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);
    public abstract Task<CloudItem> SaveModifiedFileAsync(string localFilePath, string existingItemId, string expectedETag, IProgress<CloudTransferProgress>? progress = null, CancellationToken ct = default);
    public abstract Task<CloudItem> CreateFolderAsync(string? parentFolderId, string folderName, CancellationToken ct = default);
    public abstract Task<CloudItem> RenameItemAsync(string itemId, string newName, CancellationToken ct = default);
    public abstract Task DeleteItemAsync(string itemId, CancellationToken ct = default);

    public async Task<CloudAccountInfo> ConnectAsync(CancellationToken ct = default)
    {
        EnsureConfigured();
        Status = CloudSyncStatus.Connecting;
        try
        {
            var restored = await TryRestoreSessionAsync(ct);
            if (restored != null) return restored;

            var verifier = Pkce.CreateCodeVerifier();
            var challenge = Pkce.CreateCodeChallenge(verifier);
            var state = Pkce.CreateState();

            using var listener = new LoopbackRedirectListener(RedirectPort);
            var redirectUri = RedirectPort == 0
                ? $"http://127.0.0.1:{listener.Port}/"
                : $"http://localhost:{listener.Port}/";

            var authUrl = BuildAuthorizationUrl(redirectUri, challenge, state);
            Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

            var result = await listener.WaitForRedirectAsync(ct);
            if (string.IsNullOrEmpty(result.Code))
                throw new CloudAuthenticationException(
                    $"{ProviderName} sign-in was cancelled or denied" +
                    (string.IsNullOrEmpty(result.Error) ? "." : $" ({result.Error})."));
            if (!string.Equals(result.State, state, StringComparison.Ordinal))
                throw new CloudAuthenticationException($"{ProviderName} sign-in failed a security check (state mismatch). Please try again.");

            _tokens = await ExchangeCodeAsync(result.Code, redirectUri, verifier, ct);
            var account = await GetAccountAsync(_tokens.AccessToken, ct);
            _tokens = _tokens with { Email = account.Email, DisplayName = account.DisplayName };
            DpapiTokenStore.Save(StorageKey, _tokens);
            Status = CloudSyncStatus.Connected;
            return account;
        }
        catch (CloudAuthenticationException)
        {
            Status = CloudSyncStatus.Error;
            throw;
        }
        catch (OperationCanceledException)
        {
            Status = CloudSyncStatus.Disconnected;
            throw new CloudAuthenticationException($"{ProviderName} sign-in timed out or was cancelled. Please try again.");
        }
        catch (Exception ex)
        {
            Status = CloudSyncStatus.Error;
            _logger.LogError(ex, "{Provider} sign-in failed.", ProviderName);
            throw new CloudAuthenticationException($"{ProviderName} sign-in failed: {ex.Message}", ex);
        }
    }

    public async Task<CloudAccountInfo?> TryRestoreSessionAsync(CancellationToken ct = default)
    {
        try
        {
            EnsureConfigured();
        }
        catch (CloudAuthenticationException)
        {
            return null;
        }

        _tokens ??= DpapiTokenStore.Load(StorageKey);
        if (_tokens == null) return null;

        try
        {
            var accessToken = await GetValidAccessTokenAsync(ct);
            var account = await GetAccountAsync(accessToken, ct);
            Status = CloudSyncStatus.Connected;
            return account;
        }
        catch
        {
            Status = CloudSyncStatus.Disconnected;
            return null;
        }
    }

    public Task DisconnectAsync(CancellationToken ct = default)
    {
        _tokens = null;
        DpapiTokenStore.Clear(StorageKey);
        Status = CloudSyncStatus.Disconnected;
        return Task.CompletedTask;
    }

    protected async Task<string> GetValidAccessTokenAsync(CancellationToken ct)
    {
        _tokens ??= DpapiTokenStore.Load(StorageKey);
        if (_tokens == null)
            throw new CloudAuthenticationException($"{ProviderName} is not connected. Click Connect and sign in first.");

        if (_tokens.ExpiresUtc > DateTimeOffset.UtcNow.AddMinutes(2))
            return _tokens.AccessToken;

        var refreshed = await RefreshTokensAsync(_tokens, ct)
            ?? throw new CloudAuthenticationException(
                $"{ProviderName} session has expired. Please disconnect and sign in again.");
        _tokens = refreshed with
        {
            RefreshToken = refreshed.RefreshToken ?? _tokens.RefreshToken,
            Email = _tokens.Email,
            DisplayName = _tokens.DisplayName
        };
        DpapiTokenStore.Save(StorageKey, _tokens);
        return _tokens.AccessToken;
    }

    /// <summary>Sends a request with the bearer token; on 401 refreshes once and retries.</summary>
    protected async Task<HttpResponseMessage> SendAuthorizedAsync(
        Func<string, HttpRequestMessage> requestFactory, CancellationToken ct,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        var token = await GetValidAccessTokenAsync(ct);
        var response = await Http.SendAsync(requestFactory(token), completion, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

        response.Dispose();
        if (_tokens != null)
        {
            // Force expiry so GetValidAccessTokenAsync refreshes.
            _tokens = _tokens with { ExpiresUtc = DateTimeOffset.MinValue };
            token = await GetValidAccessTokenAsync(ct);
            response = await Http.SendAsync(requestFactory(token), completion, ct);
        }
        return response;
    }

    protected static HttpRequestMessage Authorized(HttpMethod method, string url, string accessToken, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    protected async Task<JsonElement> SendJsonAsync(
        Func<string, HttpRequestMessage> requestFactory, CancellationToken ct, string operation)
    {
        using var response = await SendAuthorizedAsync(requestFactory, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new PdfWorkbenchException($"{ProviderName} {operation} failed ({(int)response.StatusCode}): {Trim(body)}");
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private protected static StoredTokens ParseTokenResponse(string body, string providerName)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var access = CloudItemMapping.GetString(root, "access_token");
        if (string.IsNullOrEmpty(access))
            throw new CloudAuthenticationException($"{providerName} did not return an access token: {Trim(body)}");
        var refresh = CloudItemMapping.GetString(root, "refresh_token");
        var expiresIn = root.TryGetProperty("expires_in", out var e) && e.ValueKind == JsonValueKind.Number
            ? e.GetInt32() : 3600;
        return new StoredTokens(
            access,
            string.IsNullOrEmpty(refresh) ? null : refresh,
            DateTimeOffset.UtcNow.AddSeconds(expiresIn),
            string.Empty, string.Empty);
    }

    private protected static async Task<StoredTokens> PostTokenFormAsync(
        HttpClient http, string url, Dictionary<string, string> form, string providerName, CancellationToken ct)
    {
        using var response = await http.PostAsync(url, new FormUrlEncodedContent(form), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new CloudAuthenticationException(
                $"{providerName} token request failed ({(int)response.StatusCode}): {Trim(body)} " +
                "Check the values in Settings against CLOUD_SETUP.md.");
        return ParseTokenResponse(body, providerName);
    }

    protected static string Trim(string text) =>
        text.Length <= 300 ? text : text[..300] + "...";

    protected async Task DownloadToFileAsync(
        Func<string, HttpRequestMessage> requestFactory, string localDestinationPath,
        string displayName, IProgress<CloudTransferProgress>? progress, CancellationToken ct)
    {
        Status = CloudSyncStatus.Syncing;
        try
        {
            using var response = await SendAuthorizedAsync(requestFactory, ct, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new PdfWorkbenchException($"{ProviderName} download failed ({(int)response.StatusCode}): {Trim(body)}");
            }
            var total = response.Content.Headers.ContentLength ?? 0;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(localDestinationPath))!);
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var file = new FileStream(localDestinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                readTotal += read;
                progress?.Report(new CloudTransferProgress
                {
                    BytesTransferred = readTotal,
                    TotalBytes = total,
                    StatusMessage = $"Downloading {displayName} from {ProviderName}..."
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
}
