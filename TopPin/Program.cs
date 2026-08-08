using System.Drawing;
using System.Windows.Forms;

namespace TopPin;

internal static class Program
{
    private const string MutexName = @"Local\TopPin_SingleInstance";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew) return;

        ApplicationConfiguration.Initialize();

        var store = new SettingsStore(SettingsStore.DefaultPath);
        var pinManager = new PinManager(store);
        pinManager.LoadPersisted();

        var tracker = new WindowTracker(pinManager);
        tracker.Start();

        using var stream = typeof(Program).Assembly.GetManifestResourceStream("TopPin.Assets.toppin.ico")
            ?? throw new InvalidOperationException("缺少托盘图标资源");
        using var trayIcon = new Icon(stream);

        Application.Run(new TrayAppContext(pinManager, tracker, trayIcon));
    }
}
