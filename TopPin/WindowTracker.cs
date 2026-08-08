namespace TopPin;

public sealed class WindowTracker : IDisposable
{
    private readonly PinManager _pinManager;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private Win32.WinEventDelegate? _hookDelegate;
    private IntPtr _hook;
    private bool _disposed;

    public WindowTracker(PinManager pinManager)
    {
        _pinManager = pinManager;
        _pollTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _pollTimer.Tick += OnPollTick;
    }

    public void Start()
    {
        _hookDelegate = OnWinEvent;
        _hook = Win32.SetWinEventHook(
            Win32.EVENT_OBJECT_CREATE,
            Win32.EVENT_OBJECT_DESTROY,
            IntPtr.Zero,
            _hookDelegate,
            0, 0,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
        _pollTimer.Start();
        ScanAll();
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != 0 || idChild != 0) return;

        if (eventType == Win32.EVENT_OBJECT_CREATE)
        {
            if (WindowEnumerator.TryBuild(hwnd) is { } info)
                _pinManager.TryRestore(info);
        }
        else if (eventType == Win32.EVENT_OBJECT_DESTROY)
        {
            _pinManager.RemoveWindow(hwnd);
        }
    }

    private void OnPollTick(object? sender, EventArgs e) => ScanAll();

    private void ScanAll()
    {
        foreach (var hwnd in _pinManager.PinnedHwnds.ToList())
            if (!Win32.IsWindow(hwnd))
                _pinManager.RemoveWindow(hwnd);

        foreach (var info in WindowEnumerator.Enumerate())
            _pinManager.TryRestore(info);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hook != IntPtr.Zero)
        {
            Win32.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
        _pollTimer.Stop();
        _pollTimer.Dispose();
    }
}
