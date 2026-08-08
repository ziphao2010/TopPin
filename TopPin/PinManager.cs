namespace TopPin;

public sealed class PinManager
{
    private readonly SettingsStore _store;
    private readonly Dictionary<IntPtr, PinnedWindow> _pinnedByHwnd = new();
    private readonly Dictionary<PinnedWindow, DateTime> _retryBlockedUntil = new();
    private List<PinnedWindow> _records = new();

    private static readonly TimeSpan RetryCooldown = TimeSpan.FromMinutes(10);

    public event Action<string>? PinFailed;
    public event Action? PersistFailed;

    public PinManager(SettingsStore store) => _store = store;

    public IReadOnlyList<IntPtr> PinnedHwnds => _pinnedByHwnd.Keys.ToList();

    private IReadOnlySet<PinnedWindow> InUseRecords => _pinnedByHwnd.Values.ToHashSet();

    public void LoadPersisted() => _records = _store.Load();

    public bool IsPinned(IntPtr hwnd) => _pinnedByHwnd.ContainsKey(hwnd);

    public void Toggle(WindowInfo w)
    {
        if (IsPinned(w.Hwnd)) Unpin(w.Hwnd);
        else Pin(w);
    }

    public void Pin(WindowInfo w)
    {
        if (!Win32.IsWindow(w.Hwnd)) return;
        if (!TrySetTopMost(w.Hwnd)) return;

        var record = new PinnedWindow(w.ProcessPath, w.Title);
        _pinnedByHwnd[w.Hwnd] = record;
        if (!_records.Contains(record)) _records.Add(record);
        SaveRecords();
    }

    public void Unpin(IntPtr hwnd)
    {
        SetTopMost(hwnd, topmost: false);
        if (_pinnedByHwnd.Remove(hwnd, out var record))
        {
            bool stillUsed = _pinnedByHwnd.Values.Contains(record);
            if (!stillUsed) _records.Remove(record);
            SaveRecords();
        }
    }

    public void RemoveWindow(IntPtr hwnd)
    {
        _pinnedByHwnd.Remove(hwnd);
    }

    public bool TryRestore(WindowInfo w)
    {
        var record = MatchResolver.Resolve(_records, InUseRecords, w.ProcessPath, w.Title);
        if (record is null) return false;
        if (_retryBlockedUntil.TryGetValue(record, out var blockedUntil) && DateTime.Now < blockedUntil)
            return false;
        if (!TrySetTopMost(w.Hwnd))
        {
            _retryBlockedUntil[record] = DateTime.Now.Add(RetryCooldown);
            return false;
        }

        _pinnedByHwnd[w.Hwnd] = record;
        _retryBlockedUntil.Remove(record);
        return true;
    }

    private void SaveRecords()
    {
        if (!_store.Save(_records))
            PersistFailed?.Invoke();
    }

    private bool TrySetTopMost(IntPtr hwnd)
    {
        bool ok = SetTopMost(hwnd, topmost: true);
        if (!ok) PinFailed?.Invoke(GetTitle(hwnd));
        return ok;
    }

    private static bool SetTopMost(IntPtr hwnd, bool topmost)
    {
        var insertAfter = topmost ? Win32.HWND_TOPMOST : Win32.HWND_NOTOPMOST;
        return Win32.SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0,
            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private static string GetTitle(IntPtr hwnd)
    {
        int length = Win32.GetWindowTextLength(hwnd);
        if (length <= 0) return string.Empty;
        var buffer = new char[length + 1];
        Win32.GetWindowText(hwnd, buffer, buffer.Length);
        return new string(buffer).TrimEnd('\0');
    }
}