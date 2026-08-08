$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$topPin = Join-Path $root 'publish\TopPin.exe'

Get-Process TopPin -ErrorAction SilentlyContinue | Stop-Process -Force

$tmpDir = Join-Path $env:TEMP ("TopPinSmoke_" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmpDir | Out-Null

try {
    Write-Output '发布 SmokeHarness...'
    dotnet publish "$root\tools\SmokeHarness\SmokeHarness.csproj" -c Release -r win-x64 --self-contained false -o $tmpDir --nologo -v q | Out-Null

    Write-Output '运行端到端冒烟测试（窗口创建 → 预置记录 → 启动 TopPin → 校验自动置顶）...'
    & (Join-Path $tmpDir 'SmokeHarness.exe') $topPin
    $exit = $LASTEXITCODE
    if ($exit -ne 0) { throw "SmokeHarness 返回非零退出码: $exit" }
    Write-Output 'OK: 自动恢复置顶端到端冒烟验证通过'
}
finally {
    Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
    Get-Process TopPin -ErrorAction SilentlyContinue | Stop-Process -Force
}
