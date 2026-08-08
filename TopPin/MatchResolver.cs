namespace TopPin;

public static class MatchResolver
{
    public static PinnedWindow? Resolve(
        IReadOnlyList<PinnedWindow> records,
        IReadOnlyDictionary<PinnedWindow, IntPtr> mapped,
        string processPath,
        string title)
    {
        var candidates = records.Where(r => r.ProcessPath == processPath).ToList();
        if (candidates.Count == 0) return null;

        return candidates.FirstOrDefault(r => r.Title == title && !mapped.ContainsKey(r))
            ?? candidates.FirstOrDefault(r => !mapped.ContainsKey(r));
    }
}
