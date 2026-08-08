using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace TopPin;

public sealed class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _menu;
    private readonly PinManager _pinManager;
    private readonly WindowTracker _tracker;
    private DateTime _lastBalloonAt = DateTime.MinValue;

    public TrayAppContext(PinManager pinManager, WindowTracker tracker, Icon trayIcon)
    {
        _pinManager = pinManager;
        _tracker = tracker;
        _pinManager.PinFailed += OnPinFailed;
        _pinManager.PersistFailed += OnPersistFailed;

        _menu = new ContextMenuStrip();
        _menu.Opening += OnMenuOpening;

        _trayIcon = new NotifyIcon
        {
            Icon = trayIcon,
            Text = "TopPin - 窗口置顶",
            ContextMenuStrip = _menu,
            Visible = true
        };
    }

    private void OnMenuOpening(object? sender, CancelEventArgs e) => RebuildMenu();

    private void RebuildMenu()
    {
        _menu.SuspendLayout();
        foreach (ToolStripItem item in _menu.Items)
            item.Image?.Dispose();
        _menu.Items.Clear();

        var windows = WindowEnumerator.Enumerate();
        var pinned = windows.Where(w => _pinManager.IsPinned(w.Hwnd)).OrderBy(w => w.Title).ToList();
        var others = windows.Where(w => !_pinManager.IsPinned(w.Hwnd)).OrderBy(w => w.Title).ToList();

        if (pinned.Count > 0)
        {
            _menu.Items.Add(new ToolStripMenuItem("已置顶（点击取消）") { Enabled = false });
            foreach (var w in pinned) _menu.Items.Add(CreateWindowItem(w, pinned: true));
            _menu.Items.Add(new ToolStripSeparator());
        }

        foreach (var w in others) _menu.Items.Add(CreateWindowItem(w, pinned: false));

        if (windows.Count == 0)
            _menu.Items.Add(new ToolStripMenuItem("没有可置顶的窗口") { Enabled = false });

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("退出", null, (_, _) => ExitApp()));

        _menu.ResumeLayout();
    }

    private ToolStripMenuItem CreateWindowItem(WindowInfo w, bool pinned)
    {
        var item = new ToolStripMenuItem(w.Title)
        {
            Checked = pinned,
            Image = WindowEnumerator.TryGetIcon(w)
        };
        item.Click += (_, _) => _pinManager.Toggle(w);
        return item;
    }

    private void OnPinFailed(string title)
    {
        if ((DateTime.Now - _lastBalloonAt).TotalSeconds < 30) return;
        _lastBalloonAt = DateTime.Now;
        _trayIcon.BalloonTipTitle = "TopPin";
        _trayIcon.BalloonTipText = $"“{title}”置顶失败，可能需要管理员权限。";
        _trayIcon.ShowBalloonTip(3000);
    }

    private void OnPersistFailed()
    {
        if ((DateTime.Now - _lastBalloonAt).TotalSeconds < 30) return;
        _lastBalloonAt = DateTime.Now;
        _trayIcon.BalloonTipTitle = "TopPin";
        _trayIcon.BalloonTipText = "置顶状态保存失败，下次启动可能无法自动恢复。";
        _trayIcon.ShowBalloonTip(3000);
    }

    private void ExitApp()
    {
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _tracker.Dispose();
        Application.Exit();
    }
}
