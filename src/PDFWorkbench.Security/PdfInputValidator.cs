using System.Text;
using PDFWorkbench.Domain.Exceptions;

namespace PDFWorkbench.Security;

public static class PdfInputValidator
{
    private const long MaxDefaultPdfBytes = 1024L * 1024L * 1024L; // 1 GB safety ceiling
    private static readonly byte[] PdfMagicHeader = Encoding.ASCII.GetBytes("%PDF-");

    public static void ValidateExistingPdf(string filePath, long maxBytes = MaxDefaultPdfBytes)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new PdfSecurityException("File path cannot be empty.");

        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("PDF file does not exist.", fullPath);

        var info = new FileInfo(fullPath);
        if (info.Length < 8)
            throw new PdfSecurityException("File is too small to be a valid PDF document.");

        if (info.Length > maxBytes)
            throw new PdfSecurityException($"File exceeds maximum permitted size ({maxBytes / (1024 * 1024)} MB).");

        Span<byte> header = stackalloc byte[5];
        using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bytesRead = fs.Read(header);
        if (bytesRead < 5 || !header.SequenceEqual(PdfMagicHeader))
            throw new PdfSecurityException("Invalid or corrupted PDF file: missing '%PDF-' header signature.");
    }

    public static string EnsurePathWithinDirectory(string baseDirectory, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory) || string.IsNullOrWhiteSpace(candidatePath))
            throw new PdfSecurityException("Directory and target path are required.");

        var fullBase = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                       + Path.DirectorySeparatorChar;
        var combined = Path.IsPathRooted(candidatePath)
            ? Path.GetFullPath(candidatePath)
            : Path.GetFullPath(Path.Combine(baseDirectory, candidatePath));

        if (!combined.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            throw new PdfSecurityException($"Path traversal blocked: '{candidatePath}' resolves outside '{baseDirectory}'.");

        return combined;
    }
}
