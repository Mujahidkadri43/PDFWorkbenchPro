using System.Security.Cryptography;
using System.Text;

namespace PDFWorkbench.Cloud.OAuth;

/// <summary>OAuth 2.0 Authorization Code + PKCE helpers (RFC 7636) and provider auth URLs.</summary>
public static class Pkce
{
    public static string CreateCodeVerifier()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Base64UrlEncode(bytes);
    }

    public static string CreateCodeChallenge(string codeVerifier)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        return Base64UrlEncode(hash);
    }

    public static string CreateState()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        return Base64UrlEncode(bytes);
    }

    public static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string BuildGoogleAuthorizationUrl(
        string clientId, string redirectUri, IEnumerable<string> scopes, string codeChallenge, string state)
    {
        var query = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = string.Join(' ', scopes),
            ["access_type"] = "offline",
            ["prompt"] = "consent",
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state
        };
        return "https://accounts.google.com/o/oauth2/v2/auth?" + ToQueryString(query);
    }

    public static string BuildDropboxAuthorizationUrl(
        string appKey, string redirectUri, IEnumerable<string> scopes, string codeChallenge, string state)
    {
        var query = new Dictionary<string, string>
        {
            ["client_id"] = appKey,
            ["response_type"] = "code",
            ["redirect_uri"] = redirectUri,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["token_access_type"] = "offline",
            ["scope"] = string.Join(' ', scopes),
            ["state"] = state
        };
        return "https://www.dropbox.com/oauth2/authorize?" + ToQueryString(query);
    }

    private static string ToQueryString(Dictionary<string, string> values) =>
        string.Join('&', values.Select(kv =>
            $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
}
