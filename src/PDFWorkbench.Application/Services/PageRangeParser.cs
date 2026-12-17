namespace PDFWorkbench.Application.Services;

/// <summary>Parses user page selections like "1-3, 5, 8-10", clamped to the document.</summary>
public static class PageRangeParser
{
    public static List<(int Start, int End)> ParseRanges(string input, int totalPages)
    {
        var ranges = new List<(int, int)>();
        if (totalPages < 1) return ranges;
        foreach (var part in input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split('-', StringSplitOptions.TrimEntries);
            if (bits.Length == 1 && int.TryParse(bits[0], out var single))
                ranges.Add((Math.Clamp(single, 1, totalPages), Math.Clamp(single, 1, totalPages)));
            else if (bits.Length == 2 && int.TryParse(bits[0], out var start) && int.TryParse(bits[1], out var end))
                ranges.Add((Math.Clamp(Math.Min(start, end), 1, totalPages),
                            Math.Clamp(Math.Max(start, end), 1, totalPages)));
        }
        return ranges;
    }

    public static List<int> ParsePageList(string input, int totalPages)
    {
        var pages = new List<int>();
        foreach (var (start, end) in ParseRanges(input, totalPages))
            for (int p = start; p <= end; p++)
                if (!pages.Contains(p)) pages.Add(p);
        return pages;
    }
}
