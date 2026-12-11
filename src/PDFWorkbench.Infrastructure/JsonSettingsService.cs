using System.Text.Json;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Infrastructure;

public sealed class JsonSettingsService : ISettingsService
{
    private readonly string _settingsPath;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public JsonSettingsService(string? customPath = null)
    {
        _settingsPath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PDFWorkbenchPro",
            "settings.json");
    }

    public async Task<WorkspaceLayoutState> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_settingsPath)) return new WorkspaceLayoutState();
        var json = await File.ReadAllTextAsync(_settingsPath, ct);
        return JsonSerializer.Deserialize<WorkspaceLayoutState>(json, JsonOptions) ?? new WorkspaceLayoutState();
    }

    public async Task SaveAsync(WorkspaceLayoutState state, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        var json = JsonSerializer.Serialize(state, JsonOptions);
        await File.WriteAllTextAsync(_settingsPath, json, ct);
    }
}
