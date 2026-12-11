namespace PDFWorkbench.Cloud;

public sealed class OneDriveOptions
{
    /// <summary>
    /// Public-client Entra ID Application (Client) ID supplied by the user/organization in Settings.
    /// Never hardcode client secrets in a native desktop app.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// "common" supports both personal Microsoft accounts and Microsoft 365 work/business accounts.
    /// </summary>
    public string TenantId { get; set; } = "common";

    public string RedirectUri { get; set; } = "http://localhost";

    /// <summary>
    /// Minimum delegated permissions required for OneDrive browsing and file read/write.
    /// </summary>
    public string[] Scopes { get; set; } = ["User.Read", "Files.ReadWrite"];
}
