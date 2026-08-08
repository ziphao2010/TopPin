# TopPin 缺陷修复设计文档

> 修复自动恢复匹配算法与状态管理缺陷
> 日期：2026-08-08
> 状态：已评审通过（用户逐节确认）

## 1. 背景与已确认问题

TopPin 全面检查（静态审查 + 单测 + 实时场景验证）确认了以下核心缺陷：

| # | 严重度 | 问题 | 实测情况 |
|---|---|---|---|
| B1 | 严重 | 陈旧记录导致**不相关窗口被自动置顶** | 残留记录 `osk("auto-smoke-dummy")` 导致真实 osk 窗口（标题"屏幕键盘"）被自动置顶 |
| B2 | 严重 | 进程路径**大小写敏感**比较 | `Get-Process.Path` 返回 `C:\windows\...`，TopPin 的 `QueryFullProcessImageName` 返回 `C:\Windows\...`，`==` 失败导致手动编辑 json 后恢复静默失效 |
| B3 | 重要 | 兜底匹配**抢占记录**，真正匹配的窗口无法恢复 | 记录 A 占用时，标题同为 A 的新窗口通过兜底抢占记录 B，后续真实 B 窗口无法恢复置顶 |
| B4 | 中等 | 同进程同标题多窗口状态不一致 | `_hwndByRecord` 以值类型 `PinnedWindow` 为键，双开同标题窗口时映射互相覆盖 |
| B5 | 中等 | 无法置顶的窗口触发**气泡每 30 秒无限弹出** | 管理员窗口匹配记录后，2 秒轮询持续失败，气泡节流只能挡瞬时重复 |
| B6 | 中等 | `SettingsStore.Save` 异常未处理，直穿 UI | 磁盘满/文件占用时异常冒泡到菜单 Click，出现未处理异常对话框且 json 不落盘 |

## 2. 修复目标与非目标

### 目标
- 修复 B1~B6 六项缺陷，每项打在根因上
- 匹配规则全部收敛为纯函数，可单元测试
- json 持久化格式**零变化**（无需迁移）
- 保持"只测纯逻辑层"的既有测试策略

### 非目标
- 不做陈旧记录自动清理（用户决策：仅靠相似度门槛拦截误匹配）
- 不引入 Win32 抽象层（方案 C 被否，避免过度设计）
- 不修复低危问题（菜单图标 GDI 泄漏、`DwmGetWindowAttribute` 参数、菜单长度限制）——留待后续
- 不改变用户主动置顶（Pin）的即时反馈语义

## 3. 架构决策

采用方案 B：**重构映射结构 + 策略类**，保持整体架构与 json 格式不变。

```
改动面：
MatchResolver.cs     匹配策略重写（纯函数，可测）
PinManager.cs        映射结构重构 + 失败冷却 + PersistFailed 事件
SettingsStore.cs     Save 返回 bool（容错）
TrayAppContext.cs    订阅 PersistFailed，复用节流气泡
TopPin.Tests/        MatchResolverTests 改造 + SettingsStoreTests 新增
```

## 4. 详细设计

### 4.1 匹配规则（MatchResolver 重写）—— 修 B1/B2/B3

**新签名**：

```csharp
public static PinnedWindow? Resolve(
    IReadOnlyList<PinnedWindow> records,
    IReadOnlySet<PinnedWindow> inUse,   // 当前已占用（有活窗口）的记录
    string processPath,
    string title)
```

**规则（按优先级）**：

1. **路径过滤**：`ProcessPath` 与记录 `ProcessPath` 忽略大小写相等（修 B2）
2. **精确匹配**：`Title` 忽略大小写相等 且 记录未被占用 → 命中（最高优先）
3. **相似度兜底**：在「同路径 + 未占用」记录中，找标题与窗口标题「相似」的记录：
   - `AreSimilar(a, b)`：先 trim、忽略大小写，满足任一：
     - (a 包含 b) 或 (b 包含 a) —— 覆盖浏览器 `Gmail` vs `Gmail - Google Chrome`
     - **末段（应用名）相同 且 首段（文档名）编辑距离 ≤ 2** —— 按最后一个 `" - "` 分隔符拆分后比较；覆盖记事本 `文档 - 记事本` vs `文档1 - 记事本`（应用名段均为"记事本"）
   - 恰好 **1 条**相似 → 命中；**0 条或 ≥2 条（歧义）→ 不匹配**（宁缺毋滥，修 B3）
4. 以上都不满足 → null（不自动置顶，修 B1）

**已知残余风险**：同进程两条记录"文档名"仅差 1~2 字符（如 `文档 - 记事本` 与 `文档2 - 记事本`，同时出现 `文档1 - 记事本`）时可能歧义不匹配——宁缺毋滥，接受；无分隔符的短标题（如 `TestWin-A` vs `TestWin-B`）不会被误判为相似。

### 4.2 映射结构重构（PinManager）—— 修 B4

- **删除 `_hwndByRecord` 字段**，"记录是否占用"从单一事实来源推导：

```csharp
private IReadOnlySet<PinnedWindow> InUseRecords
    => _pinnedByHwnd.Values.ToHashSet();
```

`PinnedWindow` 为 record（值语义），`ToHashSet()` 自动去重，天然支持同标题多窗口共享一条记录。

- **各操作调整**：
  - `Pin`：写入 `_pinnedByHwnd[hwnd]=record`，`_records` 去重加入，保存。不再维护 `_hwndByRecord`。
  - `Unpin`：移除该 hwnd；**仅当没有其他 hwnd 使用同一 record 值时**才从 `_records` 删除该记录。
  - `RemoveWindow`：仅移除 hwnd 映射，记录保留在 `_records`（语义不变）。
- **调用点**：`MatchResolver.Resolve(_records, InUseRecords, ...)`。

### 4.3 失败冷却（PinManager）—— 修 B5

```csharp
private readonly Dictionary<PinnedWindow, DateTime> _retryBlockedUntil = new();
private static readonly TimeSpan RetryCooldown = TimeSpan.FromMinutes(10);
```

- `TryRestore` 流程：
  1. 该记录在冷却期内 → 直接返回 false，静默跳过（不触发 PinFailed/气泡）
  2. 否则尝试 `SetWindowPos`；失败 → 写入 `now + 10min`，触发一次 `PinFailed`
- **冷却仅作用于自动恢复（TryRestore）**；用户主动 `Pin` 始终尝试并提示。

### 4.4 持久化容错（SettingsStore + PinManager + TrayAppContext）—— 修 B6

- `SettingsStore.Save` 改为返回 `bool`：

```csharp
public bool Save(IReadOnlyList<PinnedWindow> pinned)
{
    try { /* 原有逻辑 */ return true; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
}
```

- PinManager 新增事件 `PersistFailed`；`Pin`/`Unpin` 中 `Save` 返回 false 时触发，**内存状态保持不变**。
- TrayAppContext 订阅 `PersistFailed`，复用 30 秒节流气泡：`"置顶状态保存失败，下次启动可能无法自动恢复。"`

### 4.5 数据流变化

- 持久化格式不变：`{ processPath, title }`，`PinnedWindow` record 不变，无迁移。
- `MatchResolver.Resolve` 参数从 `mapped` 字典变为 `inUse` 集合（唯一破坏性接口变化，同步更新唯一调用点与测试）。

## 5. 测试策略

### 单元测试（纯逻辑层）

**MatchResolverTests 改造**：
- 适配保留：精确匹配优先、路径不匹配返回 null、已占用跳过、全部占用返回 null
- 改写：`Resolve_NoExactMatch_FallsBackToFirstUnmapped` → "无相似标题 → 返回 null"

**新增用例**：

| 用例 | 验证点 |
|---|---|
| 路径大小写不同仍匹配 | B2 |
| `Gmail` vs `Gmail - Google Chrome`（子串） | 相似度·包含 |
| `文档 - 记事本` vs `文档1 - 记事本`（应用名段匹配） | 相似度·末段匹配 |
| `TestWin-A` vs `TestWin-B`（无分隔符短标题） | 相似度·不误判 |
| 两条记录都相似 → null（歧义不猜） | B3 防抢占 |
| 相似但已占用 → 跳过 | 防重复占用 |

**SettingsStoreTests 新增**：
- `Save` 在只读/非法路径下返回 false、不抛异常（B6）

### 实时场景回归（不写单测的部分，Win32 依赖）

1. 幽灵记录 `osk("auto-smoke-dummy")` + 真实 osk("屏幕键盘") → **不再误置顶**
2. 路径大小写不同 → **正常恢复**
3. 记录抢占场景（真 B 窗口）→ **恢复成功**
4. 官方 `scripts/auto-smoke.ps1` → **仍通过**
5. `dotnet test` 全绿

## 6. 交付物清单

```
TopPin/MatchResolver.cs          匹配策略重写
TopPin/PinManager.cs             映射重构 + 冷却 + PersistFailed
TopPin/SettingsStore.cs          Save 返回 bool
TopPin/TrayAppContext.cs         订阅 PersistFailed 气泡
TopPin.Tests/MatchResolverTests.cs   用例改造与新增
TopPin.Tests/SettingsStoreTests.cs   新增 Save 失败用例
```

## 7. 关键决策记录

| 决策 | 选择 | 理由 |
|---|---|---|
| 匹配策略 | 精确 + 相似度兜底（包含 / 应用名段匹配） | 用户选定；覆盖浏览器与记事本两类标题变化；无分隔符短标题不误判 |
| 陈旧记录 | 不清理 | 用户选定；相似度门槛已可拦截幽灵记录误匹配 |
| 映射结构 | 删 `_hwndByRecord`，占用集推导 | 根治 B4 键覆盖问题，支持同标题多窗口 |
| 失败冷却 | 按记录 10 分钟，仅自动恢复 | 用户主动操作保持即时反馈；自动恢复静默退避 |
| Save 容错 | 返回 bool + PersistFailed 事件 | 与 Load 的容错对称，不改变内存状态 |
| 修复范围 | 核心 6 项（B1~B6） | 用户选定；低危项留待后续 |
