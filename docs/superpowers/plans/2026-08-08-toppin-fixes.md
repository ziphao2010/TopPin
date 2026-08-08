# TopPin 缺陷修复 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 修复 TopPin 自动恢复匹配算法与状态管理的 6 项缺陷（B1 误置顶 / B2 路径大小写 / B3 记录抢占 / B4 同标题多窗口 / B5 气泡无限弹 / B6 Save 异常）。

**Architecture:** 方案 B：重构映射结构 + 策略类。MatchResolver 重写为纯函数策略（路径忽略大小写 → 标题精确匹配 → 相似度兜底）；PinManager 删除 `_hwndByRecord` 改为从 `_pinnedByHwnd` 推导占用集，增加按记录失败冷却与 `PersistFailed` 事件；SettingsStore.Save 返回 bool；TrayAppContext 订阅新事件。json 格式零变化。

**Tech Stack:** C# / .NET 8 / WinForms（`net8.0-windows`）/ xunit。

**参考设计文档:** `docs/superpowers/specs/2026-08-08-toppin-fixes-design.md`

---

## 文件结构

| 文件 | 职责 | 变更 |
|---|---|---|
| `TopPin/MatchResolver.cs` | 匹配策略（纯函数） | 重写 |
| `TopPin/PinManager.cs` | 核心状态机 | 重构 |
| `TopPin/SettingsStore.cs` | 持久化 | Save 返回 bool |
| `TopPin/TrayAppContext.cs` | 托盘 UI | 订阅 PersistFailed |
| `TopPin.Tests/MatchResolverTests.cs` | 匹配策略单测 | 全量改写 |
| `TopPin.Tests/SettingsStoreTests.cs` | 持久化单测 | 新增用例 |
| `scripts/regression-check.ps1` | 实时场景回归 | 新建 |

---

### Task 1: MatchResolver 匹配策略重写（TDD）

**Files:**
- Test: `TopPin.Tests/MatchResolverTests.cs`（全量替换）
- Modify: `TopPin/MatchResolver.cs`（全量替换）
- Modify: `TopPin/PinManager.cs:55-64`（TryRestore 调用点一行适配）

- [ ] **Step 1: 改写测试文件**

用以下内容**整体替换** `TopPin.Tests/MatchResolverTests.cs`：

```csharp
using Xunit;

namespace TopPin.Tests;

public class MatchResolverTests
{
    private static PinnedWindow Rec(string path, string title) => new(path, title);

    private static IReadOnlySet<PinnedWindow> InUse(params PinnedWindow[] records)
        => records.ToHashSet();

    [Fact]
    public void Resolve_ExactTitleMatch_Wins()
    {
        var records = new List<PinnedWindow>
        {
            Rec(@"C:\a.exe", "窗口A"),
            Rec(@"C:\a.exe", "窗口B"),
        };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "窗口B");
        Assert.Equal("窗口B", result!.Title);
    }

    [Fact]
    public void Resolve_ProcessPathCaseInsensitive_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\Windows\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"c:\windows\a.exe", "窗口A");
        Assert.Equal("窗口A", result!.Title);
    }

    [Fact]
    public void Resolve_ProcessPathMismatch_ReturnsNull()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\b.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_NoSimilarTitle_ReturnsNull()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "完全无关的标题");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AlreadyInUseRecord_Skipped()
    {
        var record = Rec(@"C:\a.exe", "窗口A");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { record }, InUse(record), @"C:\a.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AllInUse_ReturnsNull()
    {
        var r1 = Rec(@"C:\a.exe", "窗口A");
        var r2 = Rec(@"C:\a.exe", "窗口B");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { r1, r2 }, InUse(r1, r2), @"C:\a.exe", "窗口C");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_SimilarBySubstring_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\chrome.exe", "Gmail") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\chrome.exe", "Gmail - Google Chrome");
        Assert.Equal("Gmail", result!.Title);
    }

    [Fact]
    public void Resolve_SimilarByAppSegment_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\notepad.exe", "文档 - 记事本") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\notepad.exe", "文档1 - 记事本");
        Assert.Equal("文档 - 记事本", result!.Title);
    }

    [Fact]
    public void Resolve_NoSeparatorShortTitles_NotSimilar()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "TestWin-A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "TestWin-B");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_SimilarButInUse_Skipped()
    {
        var record = Rec(@"C:\chrome.exe", "Gmail");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { record }, InUse(record), @"C:\chrome.exe", "Gmail - Google Chrome");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AmbiguousSimilar_ReturnsNull()
    {
        var r1 = Rec(@"C:\a.exe", "文档 - 记事本");
        var r2 = Rec(@"C:\a.exe", "文档2 - 记事本");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { r1, r2 }, InUse(), @"C:\a.exe", "文档1 - 记事本");
        Assert.Null(result);
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test TopPin.Tests/TopPin.Tests.csproj --filter MatchResolverTests --nologo -v q`
Expected: 编译错误（`MatchResolver.Resolve` 现有签名接受 `Dictionary<PinnedWindow, IntPtr>`，测试传 `IReadOnlySet<PinnedWindow>` 不匹配）。

- [ ] **Step 3: 实现 MatchResolver 并适配调用点**

用以下内容**整体替换** `TopPin/MatchResolver.cs`：

```csharp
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
```

然后在 `TopPin/PinManager.cs` 中，将 `TryRestore` 方法（约第 55-64 行）的 `Resolve` 调用参数改为占用集（其余行暂不动，Task 3 清理）：

```csharp
    public bool TryRestore(WindowInfo w)
    {
        var record = MatchResolver.Resolve(_records, _pinnedByHwnd.Values.ToHashSet(), w.ProcessPath, w.Title);
        if (record is null) return false;
        if (!TrySetTopMost(w.Hwnd)) return false;

        _pinnedByHwnd[w.Hwnd] = record;
        _hwndByRecord[record] = w.Hwnd;
        return true;
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test TopPin.Tests/TopPin.Tests.csproj --filter MatchResolverTests --nologo -v q`
Expected: `已通过! - 失败: 0，通过: 11`。

- [ ] **Step 5: 全量构建**

Run: `dotnet build TopPin.sln --nologo -v q`
Expected: `Build succeeded`（主项目 + 测试项目）。

- [ ] **Step 6: 提交**

```bash
git add TopPin/MatchResolver.cs TopPin/PinManager.cs TopPin.Tests/MatchResolverTests.cs
git commit -m "fix: 匹配策略重写（忽略大小写/相似度兜底/歧义不匹配）"
```

---

### Task 2: SettingsStore.Save 容错（TDD）

**Files:**
- Test: `TopPin.Tests/SettingsStoreTests.cs`（追加用例）
- Modify: `TopPin/SettingsStore.cs:53-59`

- [ ] **Step 1: 追加失败测试**

在 `TopPin.Tests/SettingsStoreTests.cs` 的 `Load_CaseInsensitive_ReadsCamelCaseFile` 方法之后追加：

```csharp
    [Fact]
    public void Save_ReadOnlyFile_ReturnsFalse()
    {
        var path = Path.Combine(_dir, "pinned.json");
        File.WriteAllText(path, "{}");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var store = new SettingsStore(path);
            var result = store.Save(new List<PinnedWindow> { new(@"C:\app\a.exe", "窗口A") });
            Assert.False(result);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test TopPin.Tests/TopPin.Tests.csproj --filter Save_ReadOnlyFile_ReturnsFalse --nologo -v q`
Expected: 编译错误（`Save` 当前返回 `void`，无法赋给 `var result`）。

- [ ] **Step 3: 实现 Save 返回 bool**

将 `TopPin/SettingsStore.cs` 的 `Save` 方法（约第 53-59 行）替换为：

```csharp
    public bool Save(IReadOnlyList<PinnedWindow> pinned)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(new PinnedSettings { Pinned = pinned.ToList() }, JsonOptions);
            File.WriteAllText(_filePath, json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test TopPin.Tests/TopPin.Tests.csproj --filter SettingsStoreTests --nologo -v q`
Expected: `已通过! - 失败: 0，通过: 6`。

- [ ] **Step 5: 提交**

```bash
git add TopPin/SettingsStore.cs TopPin.Tests/SettingsStoreTests.cs
git commit -m "fix: Save 写入失败返回 false 而非抛异常"
```

---

### Task 3: PinManager 映射重构 + 失败冷却 + PersistFailed

**Files:**
- Modify: `TopPin/PinManager.cs`（全量替换）

- [ ] **Step 1: 重写 PinManager**

用以下内容**整体替换** `TopPin/PinManager.cs`：

```csharp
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
```

**改动说明**：删除 `_hwndByRecord` 字段（B4）；`Unpin` 仅在其他窗口不再使用同一记录时删除记录（B4）；`TryRestore` 增加按记录 10 分钟冷却（B5）；`SaveRecords` 在保存失败时触发 `PersistFailed`（B6）。

- [ ] **Step 2: 全量构建**

Run: `dotnet build TopPin.sln --nologo -v q`
Expected: `Build succeeded`，0 错误。

- [ ] **Step 3: 提交**

```bash
git add TopPin/PinManager.cs
git commit -m "fix: 映射结构重构/失败冷却/PersistFailed 事件"
```

---

### Task 4: TrayAppContext 订阅 PersistFailed

**Files:**
- Modify: `TopPin/TrayAppContext.cs`（两处）

- [ ] **Step 1: 订阅事件**

在 `TopPin/TrayAppContext.cs` 构造函数中（`_pinManager.PinFailed += OnPinFailed;` 之后）追加一行：

```csharp
        _pinManager.PinFailed += OnPinFailed;
        _pinManager.PersistFailed += OnPersistFailed;
```

- [ ] **Step 2: 新增事件处理方法**

在 `TopPin/TrayAppContext.cs` 的 `OnPinFailed` 方法之后追加：

```csharp
    private void OnPersistFailed()
    {
        if ((DateTime.Now - _lastBalloonAt).TotalSeconds < 30) return;
        _lastBalloonAt = DateTime.Now;
        _trayIcon.BalloonTipTitle = "TopPin";
        _trayIcon.BalloonTipText = "置顶状态保存失败，下次启动可能无法自动恢复。";
        _trayIcon.ShowBalloonTip(3000);
    }
```

- [ ] **Step 3: 全量构建**

Run: `dotnet build TopPin.sln --nologo -v q`
Expected: `Build succeeded`，0 错误。

- [ ] **Step 4: 提交**

```bash
git add TopPin/TrayAppContext.cs
git commit -m "feat: 保存失败气泡提示"
```

---

### Task 5: 全量回归验证

**Files:**
- Create: `scripts/regression-check.ps1`

- [ ] **Step 1: 发布并运行全部单元测试**

Run:
```bash
dotnet publish TopPin/TopPin.csproj -c Release -r win-x64 --self-contained false -o publish --nologo -v q
dotnet test TopPin.sln --nologo -v q
```
Expected: 构建发布成功；`已通过! - 失败: 0，通过: 17`。

- [ ] **Step 2: 官方端到端冒烟**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/auto-smoke.ps1
```
Expected: 输出 `TopPin 存活: True`、`窗口 WS_EX_TOPMOST: True`、`OK: 自动恢复置顶端到端冒烟验证通过`。

- [ ] **Step 3: 创建实时回归脚本**

创建 `scripts/regression-check.ps1`（覆盖 B1/B2/B3 三个实锤场景，自动备份/恢复 pinned.json）：

```powershell
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$topPinExe = Join-Path (Resolve-Path "$PSScriptRoot\..") 'publish\TopPin.exe'
$configDir = Join-Path $env:APPDATA 'TopPin'
$configFile = Join-Path $configDir 'pinned.json'
$backupFile = Join-Path $env:TEMP ("toppin-backup-" + [guid]::NewGuid().ToString('N') + '.json')
$hadConfig = Test-Path $configFile
if ($hadConfig) { Copy-Item $configFile $backupFile -Force }

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class RegW
{
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint a, bool b, uint c);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint f, System.Text.StringBuilder sb, ref uint n);
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x8;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
}
'@
function Get-CanonicalPath([uint32]$procId) {
    $h = [RegW]::OpenProcess([RegW]::PROCESS_QUERY_LIMITED_INFORMATION, $false, $procId)
    if ($h -eq [IntPtr]::Zero) { return $null }
    try {
        $sb = New-Object System.Text.StringBuilder 1024
        $size = [uint32]$sb.Capacity
        if ([RegW]::QueryFullProcessImageName($h, 0, $sb, [ref]$size)) { return $sb.ToString() }
        return $null
    } finally { [RegW]::CloseHandle($h) | Out-Null }
}
$me = Get-CanonicalPath ([uint32]$PID)
$meLower = $me.ToLowerInvariant()

function Write-Config([object[]]$records) {
    $items = foreach ($r in $records) { '{"processPath":"' + $r.path.Replace('\','\\') + '","title":"' + $r.title + '"}' }
    Set-Content -Path $configFile -Value ('{"pinned":[' + ($items -join ',') + ']}') -Encoding UTF8
}
function Restart-TopPin {
    Get-Process TopPin -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    Start-Process -FilePath $topPinExe | Out-Null
    Start-Sleep -Milliseconds 1500
}
function New-TestForm([string]$title) {
    $f = New-Object System.Windows.Forms.Form
    $f.Text = $title; $f.Width = 300; $f.Height = 200
    $f.Show(); $f.Refresh(); return $f
}
function Pump-For([int]$ms) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $ms) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
}
function Is-TopMost($hwnd) { (([RegW]::GetWindowLong($hwnd, [RegW]::GWL_EXSTYLE)) -band [RegW]::WS_EX_TOPMOST) -ne 0 }
function Report([string]$name, [bool]$expect, [bool]$actual) {
    $ok = ($expect -eq $actual)
    Write-Output ("[REGRESSION] " + $name + " | expect=" + $expect + " actual=" + $actual + " | " + $(if ($ok) { 'PASS' } else { 'FAIL' }))
    if (-not $ok) { $script:failed = $true }
}

$script:failed = $false
try {
    Write-Config @(@{ path = $me; title = 'auto-smoke-dummy' })
    Restart-TopPin
    $f1 = New-TestForm 'OnScreenKeyboard'
    Pump-For 3500
    Report 'B1 ghost record must NOT pin unrelated window' $false (Is-TopMost $f1.Handle)
    $f1.Close(); $f1.Dispose(); Pump-For 1000

    Write-Config @(@{ path = $meLower; title = 'TestWin-Case' })
    Restart-TopPin
    $f2 = New-TestForm 'TestWin-Case'
    Pump-For 3500
    Report 'B2 case-insensitive path restore' $true (Is-TopMost $f2.Handle)
    $f2.Close(); $f2.Dispose(); Pump-For 1000

    Write-Config @(@{ path = $me; title = 'TestWin-A' }, @{ path = $me; title = 'TestWin-B' })
    Restart-TopPin
    $fA1 = New-TestForm 'TestWin-A'
    Pump-For 3000
    Report 'B3a first A window pinned' $true (Is-TopMost $fA1.Handle)
    $fA2 = New-TestForm 'TestWin-A'
    Pump-For 3000
    Report 'B3b second A window NOT pinned (no stealing)' $false (Is-TopMost $fA2.Handle)
    $fB = New-TestForm 'TestWin-B'
    Pump-For 3000
    Report 'B3c real B window restored' $true (Is-TopMost $fB.Handle)
    $fA1.Close(); $fA1.Dispose(); $fA2.Close(); $fA2.Dispose(); $fB.Close(); $fB.Dispose()
}
finally {
    Get-Process TopPin -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($hadConfig) { Copy-Item $backupFile $configFile -Force } else { Remove-Item $configFile -Force -ErrorAction SilentlyContinue }
    Remove-Item $backupFile -Force -ErrorAction SilentlyContinue
}

if ($script:failed) { Write-Output 'REGRESSION FAILED'; exit 1 }
Write-Output 'REGRESSION PASSED'
```

- [ ] **Step 4: 运行实时回归脚本**

Run:
```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/regression-check.ps1
```
Expected: 5 项 `[REGRESSION] ... PASS`，最后输出 `REGRESSION PASSED`，退出码 0。

> 说明：脚本执行期间会临时替换 `%APPDATA%\TopPin\pinned.json` 并在 finally 中恢复原样；结束时会停止 TopPin 进程。

- [ ] **Step 5: 提交回归脚本**

```bash
git add scripts/regression-check.ps1
git commit -m "test: 实时场景回归脚本（B1/B2/B3）"
```

- [ ] **Step 6: 恢复运行环境**

Run:
```bash
Start-Process -FilePath publish\TopPin.exe
```
Expected: TopPin 重新常驻托盘。

---

## 自查记录

- **规格覆盖**：B1/B2/B3（匹配策略）→ Task 1；B4（映射重构）→ Task 3；B5（失败冷却）→ Task 3；B6（Save 容错 + 气泡）→ Task 2 + Task 3 + Task 4；测试策略 → Task 1/2 单测 + Task 5 回归。设计文档第 5 节全部用例均有对应任务，无遗漏。
- **占位符扫描**：所有步骤含完整代码或确切命令，无 TBD/TODO。
- **类型一致性**：`Resolve(IReadOnlyList<PinnedWindow>, IReadOnlySet<PinnedWindow>, string, string)` 在 Task 1 定义，Task 1/3 调用点一致；`AreSimilar`/`SplitByLastSeparator`/`Levenshtein` 仅 Task 1 定义与使用；`InUseRecords` 属性 Task 3 引入并在 `TryRestore` 使用；`PersistFailed` 事件 Task 3 定义、Task 4 订阅；`Save` 返回 bool Task 2 定义、Task 3 的 `SaveRecords` 消费。`PinnedWindow(ProcessPath, Title)` 不变，json 格式零变化。
