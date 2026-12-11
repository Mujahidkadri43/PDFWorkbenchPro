using PDFWorkbench.Domain.Interfaces;

namespace PDFWorkbench.Security;

public sealed class SafeFileSaveService : ISecureFileService
{
    public void ValidatePdfInput(string filePath) => PdfInputValidator.ValidateExistingPdf(filePath);

    public string EnsureSafePath(string baseDirectory, string relativeOrUserPath)
        => PdfInputValidator.EnsurePathWithinDirectory(baseDirectory, relativeOrUserPath);

    public async Task AtomicSaveAsync(string tempSourcePath, string targetPath, bool keepBackup = true, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var fullSource = Path.GetFullPath(tempSourcePath);
        var fullTarget = Path.GetFullPath(targetPath);
        var targetDir = Path.GetDirectoryName(fullTarget)
                        ?? throw new InvalidOperationException("Target directory cannot be resolved.");

        Directory.CreateDirectory(targetDir);
        var stagedTemp = Path.Combine(targetDir, $".{Path.GetFileName(fullTarget)}.{Guid.NewGuid():N}.tmp");
        var backupPath = fullTarget + ".bak";

        try
        {
            await using (var src = new FileStream(fullSource, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var dst = new FileStream(stagedTemp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await src.CopyToAsync(dst, ct);
                await dst.FlushAsync(ct);
            }

            if (File.Exists(fullTarget))
            {
                File.Replace(stagedTemp, fullTarget, keepBackup ? backupPath : null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(stagedTemp, fullTarget);
            }
        }
        catch
        {
            if (File.Exists(stagedTemp))
            {
                try { File.Delete(stagedTemp); } catch { /* best-effort cleanup */ }
            }
            throw;
        }
    }
}
