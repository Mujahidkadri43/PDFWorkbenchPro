using System.Globalization;
using System.Text.Json;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Cloud;

/// <summary>Maps Google Drive / Dropbox REST JSON entries to <see cref="CloudItem"/>.</summary>
public static class CloudItemMapping
{
    public const string GoogleFolderMimeType = "application/vnd.google-apps.folder";

    public static CloudItem FromGoogleDriveFile(JsonElement file)
    {
        var mimeType = GetString(file, "mimeType");
        return new CloudItem
        {
            Id = GetString(file, "id"),
            Name = GetString(file, "name"),
            IsFolder = mimeType == GoogleFolderMimeType,
            SizeBytes = long.TryParse(GetString(file, "size"), out var size) ? size : 0,
            LastModified = ParseDate(GetString(file, "modifiedTime")),
            // md5Checksum doubles as our conflict-detection ETag for save-back.
            ETag = GetString(file, "md5Checksum"),
            MimeType = mimeType
        };
    }

    public static CloudItem FromDropboxEntry(JsonElement entry)
    {
        var tag = GetString(entry, ".tag");
        var pathDisplay = GetString(entry, "path_display");
        var parent = "/";
        var lastSlash = pathDisplay.LastIndexOf('/');
        if (lastSlash > 0) parent = pathDisplay[..lastSlash];
        return new CloudItem
        {
            Id = GetString(entry, "id"),
            Name = GetString(entry, "name"),
            IsFolder = tag == "folder",
            SizeBytes = entry.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number
                ? s.GetInt64() : 0,
            LastModified = ParseDate(GetString(entry, "server_modified")),
            // Dropbox revision doubles as our conflict-detection ETag for save-back.
            ETag = GetString(entry, "rev"),
            ParentPath = parent,
            Path = pathDisplay
        };
    }

    internal static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
}
