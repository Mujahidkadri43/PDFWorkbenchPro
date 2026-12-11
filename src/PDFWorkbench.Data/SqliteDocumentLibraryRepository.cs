using Microsoft.Data.Sqlite;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Data;

public sealed class SqliteDocumentLibraryRepository : IDocumentLibraryRepository, IRecoveryRepository
{
    private readonly string _connectionString;

    public SqliteDocumentLibraryRepository(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string ddl = @"
            CREATE TABLE IF NOT EXISTS RecentDocuments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FilePath TEXT NOT NULL UNIQUE,
                DisplayName TEXT NOT NULL,
                LastOpenedUtc TEXT NOT NULL,
                IsCloudDocument INTEGER NOT NULL DEFAULT 0,
                CloudItemId TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS LibraryDocuments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FilePath TEXT NOT NULL UNIQUE,
                Title TEXT NOT NULL,
                Category TEXT NOT NULL DEFAULT 'General',
                TagsCsv TEXT NOT NULL DEFAULT '',
                PageCount INTEGER NOT NULL DEFAULT 0,
                AddedUtc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS RecoverySnapshots (
                SessionId TEXT PRIMARY KEY,
                OriginalPath TEXT NOT NULL,
                RecoveryFilePath TEXT NOT NULL,
                CapturedUtc TEXT NOT NULL
            );
            ";

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = ddl;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AddOrUpdateRecentAsync(RecentDocumentRecord record, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO RecentDocuments (FilePath, DisplayName, LastOpenedUtc, IsCloudDocument, CloudItemId)
            VALUES ($path, $name, $opened, $isCloud, $cloudId)
            ON CONFLICT(FilePath) DO UPDATE SET
                DisplayName = excluded.DisplayName,
                LastOpenedUtc = excluded.LastOpenedUtc,
                IsCloudDocument = excluded.IsCloudDocument,
                CloudItemId = excluded.CloudItemId;
            ";
        cmd.Parameters.AddWithValue("$path", record.FilePath);
        cmd.Parameters.AddWithValue("$name", record.DisplayName);
        cmd.Parameters.AddWithValue("$opened", record.LastOpenedUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$isCloud", record.IsCloudDocument ? 1 : 0);
        cmd.Parameters.AddWithValue("$cloudId", (object?)record.CloudItemId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<RecentDocumentRecord>> GetRecentDocumentsAsync(int limit = 20, CancellationToken ct = default)
    {
        var results = new List<RecentDocumentRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, FilePath, DisplayName, LastOpenedUtc, IsCloudDocument, CloudItemId FROM RecentDocuments ORDER BY LastOpenedUtc DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new RecentDocumentRecord
            {
                Id = reader.GetInt64(0),
                FilePath = reader.GetString(1),
                DisplayName = reader.GetString(2),
                LastOpenedUtc = DateTimeOffset.Parse(reader.GetString(3)),
                IsCloudDocument = reader.GetInt32(4) == 1,
                CloudItemId = reader.IsDBNull(5) ? null : reader.GetString(5)
            });
        }
        return results;
    }

    public async Task UpsertLibraryDocumentAsync(LibraryDocumentRecord record, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO LibraryDocuments (FilePath, Title, Category, TagsCsv, PageCount, AddedUtc)
            VALUES ($path, $title, $cat, $tags, $pages, $added)
            ON CONFLICT(FilePath) DO UPDATE SET
                Title = excluded.Title,
                Category = excluded.Category,
                TagsCsv = excluded.TagsCsv,
                PageCount = excluded.PageCount;
            ";
        cmd.Parameters.AddWithValue("$path", record.FilePath);
        cmd.Parameters.AddWithValue("$title", record.Title);
        cmd.Parameters.AddWithValue("$cat", record.Category);
        cmd.Parameters.AddWithValue("$tags", string.Join(",", record.Tags));
        cmd.Parameters.AddWithValue("$pages", record.PageCount);
        cmd.Parameters.AddWithValue("$added", record.AddedUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<LibraryDocumentRecord>> SearchLibraryAsync(string? query = null, string? category = null, string? tag = null, CancellationToken ct = default)
    {
        var list = new List<LibraryDocumentRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, FilePath, Title, Category, TagsCsv, PageCount, AddedUtc FROM LibraryDocuments ORDER BY AddedUtc DESC;";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var tags = reader.GetString(4).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            var rec = new LibraryDocumentRecord
            {
                Id = reader.GetInt64(0),
                FilePath = reader.GetString(1),
                Title = reader.GetString(2),
                Category = reader.GetString(3),
                Tags = tags,
                PageCount = reader.GetInt32(5),
                AddedUtc = DateTimeOffset.Parse(reader.GetString(6))
            };

            if (!string.IsNullOrWhiteSpace(category) && !rec.Category.Equals(category, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(tag) && !rec.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(query) &&
                !rec.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !rec.FilePath.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

            list.Add(rec);
        }
        return list;
    }

    public async Task SaveSnapshotAsync(RecoverySnapshot snapshot, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO RecoverySnapshots (SessionId, OriginalPath, RecoveryFilePath, CapturedUtc)
            VALUES ($id, $orig, $rec, $ts)
            ON CONFLICT(SessionId) DO UPDATE SET RecoveryFilePath = excluded.RecoveryFilePath, CapturedUtc = excluded.CapturedUtc;
            ";
        cmd.Parameters.AddWithValue("$id", snapshot.SessionId.ToString());
        cmd.Parameters.AddWithValue("$orig", snapshot.OriginalPath);
        cmd.Parameters.AddWithValue("$rec", snapshot.RecoveryFilePath);
        cmd.Parameters.AddWithValue("$ts", snapshot.CapturedUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RemoveSnapshotAsync(Guid sessionId, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM RecoverySnapshots WHERE SessionId = $id;";
        cmd.Parameters.AddWithValue("$id", sessionId.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<RecoverySnapshot>> GetPendingSnapshotsAsync(CancellationToken ct = default)
    {
        var list = new List<RecoverySnapshot>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SessionId, OriginalPath, RecoveryFilePath, CapturedUtc FROM RecoverySnapshots;";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new RecoverySnapshot
            {
                SessionId = Guid.Parse(reader.GetString(0)),
                OriginalPath = reader.GetString(1),
                RecoveryFilePath = reader.GetString(2),
                CapturedUtc = DateTimeOffset.Parse(reader.GetString(3))
            });
        }
        return list;
    }
}
