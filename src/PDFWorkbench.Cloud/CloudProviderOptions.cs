namespace PDFWorkbench.Cloud;

/// <summary>Google Drive OAuth settings, supplied by the user in Settings (see CLOUD_SETUP.md).</summary>
public sealed class GoogleDriveOptions
{
    public string ClientId { get; set; } = string.Empty;
    /// <summary>Desktop-app client secret. Held in memory only; persisted DPAPI-encrypted.</summary>
    public string ClientSecret { get; set; } = string.Empty;
    public string[] Scopes { get; set; } =
        ["openid", "email", "https://www.googleapis.com/auth/drive"];
}

/// <summary>Dropbox OAuth settings, supplied by the user in Settings (see CLOUD_SETUP.md).</summary>
public sealed class DropboxOptions
{
    public string AppKey { get; set; } = string.Empty;
    /// <summary>Must match the redirect URI registered in the Dropbox app console exactly.</summary>
    public string RedirectUri { get; set; } = "http://localhost:53682/";
    public string[] Scopes { get; set; } =
        ["account_info.read", "files.metadata.read", "files.content.read", "files.content.write"];
}
