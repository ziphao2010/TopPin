namespace TopPin;

public static class MatchResolver
{
    private const int MaxEditDistance = 2;

    public static PinnedWindow? Resolve(
        IReadOnlyList<PinnedWindow> records,
        IReadOnlySet<PinnedWindow> inUse,
        string processPath,
        string title)
    {
        var candidates = records
            .Where(r => !inUse.Contains(r))
            .Where(r => string.Equals(r.ProcessPath, processPath, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (candidates.Count == 0) return null;

        var exact = candidates.FirstOrDefault(r => string.Equals(r.Title, title, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        var similar = candidates.Where(r => AreSimilar(title, r.Title)).ToList();
        return similar.Count == 1 ? similar[0] : null;
    }

    public static bool AreSimilar(string a, string b)
    {
        a = a.Trim();
        b = b.Trim();
        if (a.Length == 0 || b.Length == 0) return false;
        if (a.Contains(b, StringComparison.OrdinalIgnoreCase)) return true;
        if (b.Contains(a, StringComparison.OrdinalIgnoreCase)) return true;
        return HasSameAppSegment(a, b);
    }

    private static bool HasSameAppSegment(string a, string b)
    {
        var (docA, appA) = SplitByLastSeparator(a);
        var (docB, appB) = SplitByLastSeparator(b);
        if (!string.Equals(appA, appB, StringComparison.OrdinalIgnoreCase)) return false;
        return Math.Abs(docA.Length - docB.Length) <= MaxEditDistance
            && Levenshtein(docA, docB) <= MaxEditDistance;
    }

    private static (string Doc, string App) SplitByLastSeparator(string title)
    {
        int idx = title.LastIndexOf(" - ", StringComparison.Ordinal);
        if (idx < 0) return (title, title);
        return (title[..idx], title[(idx + 3)..]);
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }
        return prev[b.Length];
    }
}
