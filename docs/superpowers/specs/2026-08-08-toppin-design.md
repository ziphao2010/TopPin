# TopPin 设计文档

> 轻量级窗口置顶小工具 —— 托盘菜单小程序
> 日期：2026-08-08
> 状态：已评审通过

## 1. 项目概述

TopPin 是一个常驻系统托盘的轻量级 Windows 小工具。用户右键托盘图标即可在弹出的菜单中看到所有可见窗口，点击任意窗口即可将其**置顶**（始终显示在所有窗口之上）；再次点击已置顶的窗口即可取消。工具会记住已置顶窗口的**进程路径与标题**，当应用关闭后重新打开时自动恢复置顶。

**定位**：菜单小程序。所有操作（置顶、取消置顶）全部通过托盘菜单完成，不弹独立主窗口。

## 2. 目标与非目标

### 目标
- 单文件 exe，体积小（约 1~2 MB），启动快，内存占用低
- 常驻托盘，右键菜单一键切换置顶
- 置顶状态跨应用重启自动恢复
- 零第三方依赖（仅 .NET BCL + Win32 P/Invoke）

### 非目标
- 不做全局热键（当前版本所有操作走菜单）
- 不做窗口尺寸/位置控制，仅置顶
- 不做虚拟桌面（多桌面）特殊处理，置顶为全局 HWND_TOPMOST 语义
- 不做多显示器特殊策略（Windows 原生行为即可）

## 3. 技术选型

| 项 | 选择 |
|---|---|
| 语言/框架 | C# + WinForms，.NET 8（`net8.0-windows`） |
| 发布方式 | `PublishSingleFile=true`，框架依赖（约 1~2 MB） |
| 备用发布 | 需要分发给无 .NET 运行时的机器时改为自包含（约 60~70 MB），代码零改动 |
| 窗口控制 | Win32 P/Invoke：`EnumWindows`、`SetWindowPos`、`SetWinEventHook`、`DwmGetWindowAttribute` |
| 持久化 | `%APPDATA%\TopPin\pinned.json`，`System.Text.Json` |
| 单实例 | `Mutex` 互斥，第二实例静默退出 |
| 托盘图标 | 自绘"图钉"风格 .ico（16/32 px），同时作为 exe 图标 |

## 4. 系统架构与模块划分

整体是**常驻托盘的 WinForms 应用（无主窗口）**，核心逻辑与 UI 分离，依赖单向。

```
TopPin/
├── Program.cs            入口：单实例互斥锁 + ApplicationContext 启动托盘
├── Win32.cs              纯 P/Invoke 声明层（EnumWindows、SetWindowPos、
│                         SetWinEventHook、DwmGetWindowAttribute 等）
├── WindowInfo.cs         数据模型：hwnd / 标题 / 进程路径 / 是否已置顶
├── WindowEnumerator.cs   枚举所有可见顶层窗口，过滤无用项，构建列表（无状态，可测）
├── PinManager.cs         核心状态机：置顶/取消置顶、置顶集合、自动恢复匹配
├── WindowTracker.cs      事件钩子（窗口创建/销毁）+ 2 秒轮询兜底 Timer
├── SettingsStore.cs      置顶记忆持久化（pinned.json）
├── TrayAppContext.cs     托盘图标 + 右键菜单（打开时实时重建列表）
└── TopPin.csproj         .NET 8 / 单文件发布
```

**模块职责与依赖：**

- **WindowEnumerator**：只回答"现在有哪些窗口可以置顶"。用 `EnumWindows` 枚举顶层窗口，过滤无标题窗口、工具窗口（`WS_EX_TOOLWINDOW`）、被 Cloak 的 UWP 后台窗口（`DWMWA_CLOAKED`）、资源管理器桌面（`Progman`）与自身。**不持有状态**。
- **PinManager**：核心状态机。运行时用 HWND 持有置顶集合，持久化用 `进程路径 + 标题`。置顶 = `SetWindowPos(HWND_TOPMOST)`；取消 = `HWND_NOTOPMOST`。负责将持久化记录在窗口出现时匹配到具体 HWND 并恢复置顶。
- **WindowTracker**：哨兵模块。注册 `SetWinEventHook` 监听 `EVENT_OBJECT_CREATE` / `EVENT_OBJECT_DESTROY`，窗口一出现即通知 PinManager 恢复置顶；另有 2 秒 Timer 兜底防漏报。事件回调走主线程消息泵（`WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS`），无跨线程同步问题。
- **SettingsStore**：纯 JSON 读写。写坏时把原文件改名 `.bak` 备份，再以空列表启动。
- **TrayAppContext**：纯表现层。菜单每次打开（`Opening` 事件）向 WindowEnumerator 取最新列表重建；已置顶项排最前带图钉图标，其余按标题排序；点击菜单项调用 PinManager.Toggle。

**依赖方向**：`TrayAppContext → PinManager → WindowTracker / WindowEnumerator / SettingsStore`。UI 不直接触碰 Win32。

## 5. 核心数据流

### 5.1 启动
1. `Program` 获取单实例 Mutex，失败则退出
2. `SettingsStore` 读取 pinned.json，加载持久化记录（窗口此时可能未打开，记录先驻留）
3. `PinManager` 持有记录；`WindowTracker` 注册 WinEvent 钩子并启动兜底 Timer
4. 立即枚举一次窗口，尝试恢复所有能匹配的记录
5. 托盘图标常驻，应用无可见窗口

### 5.2 置顶 / 取消（用户操作）
1. 右键托盘 → `ContextMenuStrip.Opening` 触发，`WindowEnumerator` 重新枚举，重建菜单
2. 点击某菜单项 → `PinManager.Toggle(hwnd)`
3. 置顶：`SetWindowPos(HWND_TOPMOST)`；取消：`HWND_NOTOPMOST`
4. 更新内存集合并增量写回 pinned.json

### 5.3 自动恢复置顶（无人操作）
1. 外部程序创建窗口（如重启后的记事本）→ WinEvent 钩子收到 `EVENT_OBJECT_CREATE`（毫秒级）
2. `PinManager.FindMatch(hwnd)`：按进程路径 + 标题对照持久化记录
3. 命中 → 立即 `SetWindowPos` 恢复置顶，并用新 HWND 更新内存集合
4. 兜底：2 秒 Timer 重扫一次，防止事件漏报（两机制互不依赖）

## 6. 匹配算法（自动恢复）

持久化记录：`{ processPath, title }`。候选匹配规则：

1. **进程路径**过滤：真实窗口的进程路径与记录一致才进入候选
2. 候选多于一个时，优先**标题完全一致**的窗口（应对多窗口应用，如浏览器开多个窗口只置顶选中的一个）
3. 标题都对不上时，取该进程**第一个**可见窗口（尽力而为，宁少勿错）

同一个进程可有多条记录（不同标题 = 多个窗口分别置顶），按记录逐一匹配。

## 7. 边界情况与错误处理

| 场景 | 处理策略 |
|---|---|
| 置顶的窗口被关闭 | 从内存集合移除；持久化记录保留，等待窗口再次出现时恢复置顶 |
| 应用重启（进程换新） | 进程路径匹配到新 HWND，无缝恢复 |
| 管理员权限窗口（UAC） | 非管理员进程置顶失败，`SetWindowPos` 返回 false → 托盘气泡提示一次"该窗口需要管理员权限"，不做强制提权 |
| 系统窗口混入菜单 | 枚举时过滤：无标题、工具窗口、Cloak 窗口、桌面、自身 |
| pinned.json 损坏 | 改名 `.bak` 备份，以空列表启动，不崩溃 |
| 重复启动 | Mutex 单实例，第二实例静默退出 |
| 进程路径读取失败（个别系统进程） | 该条记录跳过匹配，保留待后续重试 |

## 8. 持久化格式

`%APPDATA%\TopPin\pinned.json`：

```json
{
  "pinned": [
    { "processPath": "C:\\Windows\\System32\\notepad.exe", "title": "文档 - 记事本" }
  ]
}
```

- 仅在置顶/取消置顶时增量写入
- 每条记录以 `进程路径 + 标题` 区分

## 9. 测试策略

**单元测试（xunit，仅覆盖纯逻辑层）：**
- `SettingsStore`：JSON 往返读写、损坏文件 → `.bak` 备份并空列表启动、增量保存
- 匹配算法：标题精确匹配 / 多候选取第一窗口 / 进程路径不匹配则跳过

**手工冒烟清单（Win32 交互，文档化清单）：**
- 置顶后窗口压在所有窗口之上，点其他窗口不遮挡
- 取消置顶后层级恢复正常
- 关闭置顶应用 → 重新打开 → 自动恢复置顶
- 退出并重启 TopPin 本身 → 记录保留且窗口仍置顶
- 多窗口应用（如 Chrome 开 3 个窗口）→ 只置顶选中的那一个
- 新开窗口后立即打开托盘菜单 → 列表已包含（实时性）
- 管理员窗口 → 气泡提示置顶失败，不崩溃
- 重复启动第二个实例 → 无异常

## 10. 交付物清单

```
TopPin.sln + TopPin 项目（含上述模块）
TopPin.Tests 测试项目
README.md（使用说明）
.gitignore + 首次 git commit
```

## 11. 关键决策记录

| 决策 | 选择 | 理由 |
|---|---|---|
| 交互方式 | 托盘菜单单层列表 + 图钉标记 | 用户明确要求"菜单小程序"形式 |
| 窗口变化跟踪 | WinEvent 事件驱动 + 2 秒轮询兜底 | 事件驱动零延迟，轮询兜底防漏报 |
| 置顶记忆 | 进程路径 + 标题，自动恢复 | 应用重启后无缝恢复 |
| 管理员权限 | 不默认提权，失败时气泡提示 | 保持轻量，避免常驻管理员运行 |
