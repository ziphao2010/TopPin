# TopPin

轻量级窗口置顶小工具 —— 托盘菜单小程序。

## 用法

1. 运行 `TopPin.exe`，常驻系统托盘（无窗口）。
2. 右键托盘图标，菜单列出所有可见窗口（带程序图标）。
3. 点击任意窗口项即置顶（带勾选标记，排在"已置顶"分组下）；再次点击取消置顶。
4. 已置顶窗口按「进程路径 + 标题」记忆：应用关闭后重新打开会自动恢复置顶。

## 构建与测试

```bash
dotnet build TopPin.sln
dotnet test TopPin.sln
dotnet publish TopPin/TopPin.csproj -c Release -r win-x64 --self-contained false -o publish
```

发布产物为 `publish/TopPin.exe`（单文件，约 176 KB，需 .NET 8 Desktop Runtime）。

## 自动化验证

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/auto-smoke.ps1
```

端到端冒烟测试：预置置顶记录 → 启动 TopPin → 校验自建窗口被自动置顶（WS_EX_TOPMOST）。

## 配置

置顶记忆保存在 `%APPDATA%\TopPin\pinned.json`，格式：

```json
{
  "pinned": [
    { "processPath": "C:\\Windows\\System32\\notepad.exe", "title": "文档 - 记事本" }
  ]
}
```

文件损坏时自动备份为 `.bak` 并以空列表启动。

## 局限

- 对以管理员身份运行的应用窗口无法置顶（非提权进程），会以托盘气泡提示。
- 需要目标机器安装 .NET 8 Desktop Runtime（框架依赖发布）。
