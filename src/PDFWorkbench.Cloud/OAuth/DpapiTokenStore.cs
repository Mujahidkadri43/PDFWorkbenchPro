using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PDFWorkbench.Cloud.OAuth;

internal sealed record StoredTokens(
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset ExpiresUtc,
    string Email,
    string DisplayName);

/// <summary>Persists OAuth tokens DPAPI-encrypted (current user) under LocalAppData.</summary>
internal static class DpapiTokenStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PDFWorkbenchPro.CloudTokens.v1");

    private static string FilePathFor(string providerKey)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PDFWorkbenchPro", "AuthCache");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"{providerKey}_tokens.bin");
    }

    public static void Save(string providerKey, StoredTokens tokens)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(tokens);
        var protectedBytes = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(FilePathFor(providerKey), protectedBytes);
    }

    public static StoredTokens? Load(string providerKey)
    {
        try
        {
            var path = FilePathFor(providerKey);
            if (!File.Exists(path)) return null;
            var json = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<StoredTokens>(json);
        }
        catch
        {
            return null; // Corrupt/foreign cache: treat as signed out rather than crashing.
        }
    }

    public static void Clear(string providerKey)
    {
        try { File.Delete(FilePathFor(providerKey)); } catch { /* already gone */ }
    }
}
