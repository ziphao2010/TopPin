using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace SmokeHarness;

internal static class Program
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOPMOST = 0x00000008;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.WriteLine("用法: SmokeHarness <TopPin.exe 路径>");
            return 2;
        }

        string topPinPath = args[0];
        string configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TopPin");
        string configFile = Path.Combine(configDir, "pinned.json");
        bool jsonExistedBefore = File.Exists(configFile);
        string? backupJson = jsonExistedBefore ? File.ReadAllText(configFile) : null;

        try
        {
            using var form = new Form
            {
                Text = "TopPinSmokeWindow",
                Width = 300,
                Height = 200,
                ShowInTaskbar = true
            };
            form.Show();
            form.Refresh();
            IntPtr hwnd = form.Handle;

            Directory.CreateDirectory(configDir);
            var record = new
            {
                pinned = new[]
                {
                    new { processPath = Environment.ProcessPath!, title = form.Text }
                }
            };
            File.WriteAllText(configFile, JsonSerializer.Serialize(record));

            using var topPin = Process.Start(topPinPath);
            if (topPin is null)
            {
                Console.WriteLine("无法启动 TopPin");
                return 1;
            }

            PumpWait(4000);

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool topmost = (exStyle & WS_EX_TOPMOST) != 0;
            bool topPinAlive = !topPin.HasExited;

            if (!topPin.HasExited) topPin.Kill();

            Console.WriteLine($"TopPin 存活: {topPinAlive}");
            Console.WriteLine($"窗口 WS_EX_TOPMOST: {topmost}");

            return (topPinAlive && topmost) ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"冒烟测试异常: {ex.Message}");
            return 1;
        }
        finally
        {
            if (jsonExistedBefore && backupJson is not null)
                File.WriteAllText(configFile, backupJson);
            else if (File.Exists(configFile))
                File.Delete(configFile);
        }
    }

    private static void PumpWait(int milliseconds)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(50);
        }
    }
}
