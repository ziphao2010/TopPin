namespace TopPin;

public sealed class PinManager
{
    private readonly SettingsStore _store;
    private readonly Dictionary<IntPtr, PinnedWindow> _pinnedByHwnd = new();
    private readonly Dictionary<PinnedWindow, IntPtr> _hwndByRecord = new();
    private List<PinnedWindow> _records = new();

    public event Action<string>? PinFailed;

    public PinManager(SettingsStore store) => _store = store;

    public IReadOnlyList<IntPtr> PinnedHwnds => _pinnedByHwnd.Keys.ToList();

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
        _hwndByRecord[record] = w.Hwnd;
        if (!_records.Contains(record)) _records.Add(record);
        _store.Save(_records);
    }

    public void Unpin(IntPtr hwnd)
    {
        SetTopMost(hwnd, topmost: false);
        if (_pinnedByHwnd.Remove(hwnd, out var record))
        {
            _hwndByRecord.Remove(record);
            _records.Remove(record);
            _store.Save(_records);
        }
    }

    public void RemoveWindow(IntPtr hwnd)
    {
        if (_pinnedByHwnd.Remove(hwnd, out var record))
            _hwndByRecord.Remove(record);
    }

    public bool TryRestore(WindowInfo w)
    {
        var record = MatchResolver.Resolve(_records, _pinnedByHwnd.Values.ToHashSet(), w.ProcessPath, w.Title);
        if (record is null) return false;
        if (!TrySetTopMost(w.Hwnd)) return false;

        _pinnedByHwnd[w.Hwnd] = record;
        _hwndByRecord[record] = w.Hwnd;
        return true;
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
