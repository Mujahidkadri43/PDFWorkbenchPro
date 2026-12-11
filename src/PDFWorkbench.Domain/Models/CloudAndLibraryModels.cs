namespace PDFWorkbench.Domain.Models;

public enum CloudSyncStatus { Disconnected, Connecting, Connected, Syncing, Conflict, Error }

public sealed class CloudAccountInfo
{
    public string DisplayName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string AccountType { get; init; } = "Microsoft Account";
    public string TenantId { get; init; } = string.Empty;
}

public sealed class CloudItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
    public long SizeBytes { get; init; }
    public DateTimeOffset LastModified { get; init; }
    public string ETag { get; init; } = string.Empty;
    public string ParentPath { get; init; } = "/";
}

public sealed class CloudTransferProgress
{
    public long BytesTransferred { get; init; }
    public long TotalBytes { get; init; }
    public double Percentage => TotalBytes > 0 ? Math.Min(100.0, BytesTransferred * 100.0 / TotalBytes) : 0;
    public string StatusMessage { get; init; } = string.Empty;
}

public sealed class RecentDocumentRecord
{
    public long Id { get; init; }
    public string FilePath { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public DateTimeOffset LastOpenedUtc { get; init; }
    public bool IsCloudDocument { get; init; }
    public string? CloudItemId { get; init; }
}

public sealed class LibraryDocumentRecord
{
    public long Id { get; init; }
    public string FilePath { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Category { get; init; } = "General";
    public List<string> Tags { get; init; } = [];
    public int PageCount { get; init; }
    public DateTimeOffset AddedUtc { get; init; }
}

public sealed class RecoverySnapshot
{
    public Guid SessionId { get; init; }
    public string OriginalPath { get; init; } = string.Empty;
    public string RecoveryFilePath { get; init; } = string.Empty;
    public DateTimeOffset CapturedUtc { get; init; }
}

public sealed class WorkspaceLayoutState
{
    public ThemeMode Theme { get; set; } = ThemeMode.Light;
    public bool IsLeftPanelVisible { get; set; } = true;
    public bool IsRightPanelVisible { get; set; } = true;
    public double LeftPanelWidth { get; set; } = 240;
    public double RightPanelWidth { get; set; } = 280;
    public int AutosaveIntervalSeconds { get; set; } = 120;
    public bool AiAssistantOptIn { get; set; } = false;
    public string OneDriveClientId { get; set; } = string.Empty;
    public string OneDriveTenantId { get; set; } = "common";
}
