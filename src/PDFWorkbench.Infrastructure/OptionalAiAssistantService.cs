using System.Text.RegularExpressions;
using PDFWorkbench.Domain.Exceptions;
using PDFWorkbench.Domain.Interfaces;

namespace PDFWorkbench.Infrastructure;

/// <summary>
/// Strictly opt-in document assistant. Runs extractive summarization and entity/date extraction
[GeneratedRegex(@"(?<=[\.!\?])\s+")]
    private static partial Regex SentenceSplitRegex();

    [GeneratedRegex(@"\b(\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{2,4})\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"\b([A-Z]{2,5}-\d{3,8})\b")]
    private static partial Regex ReferenceRegex();
}
/// </summary>
public sealed partial class OptionalAiAssistantService : IAiDocumentAssistant
{
    public bool IsConsentGranted { get; private set; }

    public void SetConsent(bool granted) => IsConsentGranted = granted;

    public Task<string> SummarizeLocallyAsync(string extractedText, CancellationToken ct = default)
    {
        EnsureConsent();
        ct.ThrowIfCancellationRequested();
        var sentences = SentenceSplitRegex().Split(extractedText.Trim())
            .Where(s => s.Length > 25)
            .Take(4)
            .ToList();

        var summary = sentences.Count == 0
            ? "No extractable prose found in this document."
            : string.Join(" ", sentences);

        return Task.FromResult(summary);
    }

    public Task<IReadOnlyList<string>> ExtractKeyDatesAndReferencesLocallyAsync(string extractedText, CancellationToken ct = default)
    {
        EnsureConsent();
        ct.ThrowIfCancellationRequested();
        var findings = new List<string>();
        foreach (Match m in DateRegex().Matches(extractedText))
            findings.Add($"Date: {m.Value}");
        foreach (Match m in ReferenceRegex().Matches(extractedText))
            findings.Add($"Ref: {m.Value}");
        return Task.FromResult<IReadOnlyList<string>>(findings.Distinct().Take(25).ToList());
    }

    private void EnsureConsent()
    {
        if (!IsConsentGranted)
            throw new PdfSecurityException("AI Document Assistant is disabled. Enable consent in Settings before processing document text.");
    }

    [GeneratedRegex(@"(?<=[\.!\?])\s+")]
    private static partial Regex SentenceSplitRegex();

    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{2,4})")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"([A-Z]{2,5}-\d{3,8})")]
    private static partial Regex ReferenceRegex();
}
