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
