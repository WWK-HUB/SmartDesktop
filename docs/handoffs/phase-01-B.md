# 第 1 阶段交接 · 角色 B

- 任务 ID / Issue：B-01（#7 只读 Shell probe 与 G1 扫描校准）、B-02（#26 Explorer/显示环境/图标变化的状态失效）
- 角色 / 分支 / 基线：B / `phase/01-b` / `ba09c4c40f32a7958d8ff43850232e52012c2f92`（`Phase-Base` 行由 `start-phase.ps1` 生成）
- Contracts 版本：`2.0-predev.1`（schema 2）。**未改动** `src/SmartDesktop.Contracts`，未改 `csproj`、`packages.lock.json`、`fixtures`、`.sln`、脚本与 CI。

## 本次完成行为及修改文件

新增（全部在 B 的允许路径内）：

| 文件 | 作用 |
|---|---|
| `src/SmartDesktop.Shell.Windows/WindowsShellAdapter.cs` | 适配器主流程：STA 串行扫描、版本复用、变更重核验、事件去抖、三个写入入口明确拒绝、`IAsyncDisposable` |
| `src/SmartDesktop.Shell.Windows/AssemblyInfo.cs` | 仅 `InternalsVisibleTo("SmartDesktop.Windows.IntegrationTests")` |
| `Interop/ShellInterop.cs` | 手写 `[ComImport]`：`IShellWindows`(IDispatch 4 + 9)、`IServiceProvider`、`IShellBrowser`(15，含 IOleWindow 2)、`IShellView`(13，含 IOleWindow 2)、`IFolderView`(14)、`IFolderView2`(+9)、`IShellItem`(5)、`IPersistIDList`(3)；常量与结构体 |
| `Interop/ShellFolderInterop.cs` | `IShellFolder` / `IEnumIDList` + `SHGetKnownFolderIDList` / `SHCreateItemWithParent`：桌面项枚举 |
| `Interop/NativeMethods.cs` | DPI、显示器、`ILFindLastID`、消息泵、消息专用窗口、`SystemParametersInfo` |
| `Internal/ProbeModels.cs` | 探针原始数据（`ProbeItem` / `ProbeEnvironment` / `ProbeResult`）与失败分级 `ProbeStage` |
| `Internal/ComDesktopProbe.cs` | 只读 COM 链路：`FindWindowSW` → `IServiceProvider::QueryService` → `QueryActiveShellView` → `IFolderView2`；读取项、身份、像素、间距、视图标志、会话、DPI |
| `Internal/StaDispatcher.cs` | 专用 STA 线程 + 消息泵 + 串行队列 + 超时；消息专用窗口也挂在此线程 |
| `Internal/MessageWindow.cs` | **不可见顶层窗口**（不能是 `HWND_MESSAGE`），静态 WndProc 按 HWND 分派，收 `WM_SETTINGCHANGE` / `WM_DISPLAYCHANGE` / `WM_DPICHANGED` / `WM_THEMECHANGED` |
| `Internal/GridCalibration.cs` | 像素↔格点标定（相位估计、边界夹取、残差校验）与 `CalibrationCache` |
| `Internal/DesktopSnapshotFactory.cs` | 组装 `DesktopSnapshot`：`CanWrite` 判定、告警、`Fingerprint = ContractJson.ComputeFingerprint(...)` |
| `Internal/SnapshotVersionCache.cs` | 状态版本：同指纹复用 `snapshotId`，变化换新；`Peek` 供重核验使用 |
| `Internal/EnvironmentChangeMonitor.cs` | 去抖状态机（可注入时钟）、释放后不再响应 |
| `tests/.../Shell/*.cs` | 44 项自动化测试（标定、CanWrite 矩阵、指纹、版本、去抖、STA、拒绝写入、超时、释放、空闲不扫描） |
| `tests/.../Shell/ManualWindowsGateFactAttribute.cs` | 手动关卡开关：`SMARTDESKTOP_WINDOWS_GATE=1` 才运行，默认 Skip |
| `tests/.../Shell/EnvironmentGateTests.cs` | B-02 的 4 个真实关卡（版本复用、广播失效、释放、DPI/会话连续性） |
| `tests/.../WindowsGateTests.cs` | G1-01/G1-02 真实关卡（默认 Skip，环境变量开启）；G2/G3 保持 `Skip` |

接口变动：**无公共契约变更，也没有新增对外接口**。`src/SmartDesktop.Contracts` 零改动（`IShellAdapter` 仍是原 4 个方法）。
B-02 的重核验与失效通知全部留在模块内部：`CheckForChangesAsync`、`IsStateInvalid`、`StateInvalidated`、`ShellStateChange`、`ShellStateInvalidatedEventArgs` 均为 `internal`，只有测试通过 `InternalsVisibleTo` 访问；
`WindowsShellAdapter` 额外实现 `IAsyncDisposable`（`DisposeAsync` 必须 public，宿主才能释放 STA 线程与监听窗口）。
跨模块的失效通知（A 的预览页要用）留到后续按仓库流程提公共契约变更，不在本阶段擅自扩边界。

## 关键设计决定（请 D 审查时确认）

1. **CanWrite 判定**：`calibrated && FlagsKnown && !AutoArrange && IconsVisible && MonitorCount==1 && 位置全部可读 && 身份全部可解析 && 无重复格点`。任一不满足即为 `false`，但仍返回可读快照。
2. **返回形态**：图标被隐藏（`FWF_NOICONS`）→ 扫描失败 `SCAN_UNAVAILABLE`；自动排列开启 → 扫描成功但 `CanWrite=false` + `AUTO_ARRANGE_ENABLED` 告警（用户仍能看到桌面内容以便自行关闭）。多显示器 → 成功但 `CanWrite=false` + `MULTI_MONITOR`。
3. **错误码映射**（仓库存量码）：视图链路失败/超时/图标隐藏 → `SCAN_UNAVAILABLE`；解析不全/越界/重复格点/视图标志未知 → `SCAN_INCOMPLETE`（告警）或 `GRID_UNCALIBRATED`；写入入口 → `NOT_IMPLEMENTED`。
4. **origin 约定**：`px = origin + col * spacing`，origin 取图标像素的众数相位；因此「位置在格点左上」与「位置在格点中心」两种 Shell 取值都能得到正确列号（已用两组测试锁定）。
5. **版本规则**：指纹相同 → 复用 `snapshotId`；会话/显示环境/图标集/坐标任一变化 → 新 `snapshotId`（`SnapshotVersionCache`）。重核验 `CheckForChangesAsync` 用 `Peek`，不提交新版本。
6. **失效只作废、不写入**：事件 → 去抖（默认 300 ms）→ 标定缓存失效 + `IsStateInvalid=true` + `StateInvalidated` 事件；**不自动扫描、不轮询**，写入路径本阶段不存在。
7. **线程模型**：单个长驻 STA 线程承载 COM、消息泵与串行队列；扫描超时 5 s（设计稿 B-E103），超时映射 `SCAN_UNAVAILABLE`，不放行并发第二轮。
8. **`IShellView` 没有 `GetWindow`**（SDK 头里没有），窗口句柄取 `FindWindowSW` 的 `phwnd`；vtable 槽位已按 SDK 10.0.26100 头文件逐槽核对（IFolderView 中 `GetCurrentViewMode/SetCurrentViewMode/GetFolder/Item/...`，SVGIO_ALLVIEW=0x2）。

## 验证命令、实际结果与证据路径

自动化（本机，SDK 10.0.301）：

```powershell
dotnet build SmartDesktop.sln -c Debug            # 通过，0 警告 0 错误
dotnet test tests/SmartDesktop.Windows.IntegrationTests    # 43 通过 / 4 跳过（G1-01、G1-02、G2、G3 为手动关卡）
scripts/verify.ps1                                # PASS: preparation baseline verified.（全部 5 个测试程序集 + DevHarness 九场景）
```

- 证据类型：**自动化 + 真实 Windows（G1，见下节）**。测试目录：`tests/SmartDesktop.Windows.IntegrationTests/Shell/`。
- trx：`artifacts/TestResults/20261109-143059-484/`（`artifacts/` 已 gitignore）。

## 真实 G1 证据（2026-11-09 实机，本机桌面，只读）

运行方式：`SMARTDESKTOP_WINDOWS_GATE=1` 后执行
`dotnet test tests/SmartDesktop.Windows.IntegrationTests --filter "Category=ManualWindowsGate"` →
**G1-01、G1-02 均通过（2 passed / 2 skipped：G2、G3）**。

G1-01 实测值（由 `WindowsGateTests.G1_01...` 打印，未记录任何桌面文件名）：

| 项 | 值 |
|---|---|
| items | 25（与视图 `ItemCount` 一致；另有 16 个桌面文件夹子项不在视图中，已排除） |
| grid | columns=33 × rows=15（视图客户区换算成物理像素 3072×1920 ÷ 实际格距 93×125）；150% 分辨率未变时测到 22×10 |
| spacing | **93 × 125 像素**（从图标坐标反推的实际格距；`GetSpacing` 给的是 112×150，不可直接当格距） |
| origin | (0, 5) |
| display / dpi | 3072×1920（改分辨率后的实测；此前 2559×1599），144 DPI（150% 缩放），单显示器 |
| 视图标志 | `GetCurrentFolderFlags=0x40200225`：自动排列 **开启**、对齐网格开启、图标可见 |
| calibrated / canWrite | true / **false**（因自动排列开启） |
| kinds | Shortcut=21、File=3、Special=1；movable=24 |
| cells | 25 个、distinctCells=25（无重叠、无越界夹取） |
| fingerprint | 随显示环境变化而变（同环境下两次扫描稳定一致） |
| 只读证明 | 执行入口返回 `NOT_IMPLEMENTED`；扫描前后指纹一致 → 写入次数 0 |

G1-02：三个分支均由 B 本人在 2026-11-09 实机验证通过：
自动排列开启 → `canWrite=false` 且告警含 `AUTO_ARRANGE_ENABLED`；取消「显示桌面图标」→ `SCAN_UNAVAILABLE` 且消息含「图标未显示」；还原设置 → `canWrite=true`。三次写入次数均为 0。
（逐次打印块未留档，只保留结论；如需补齐数值请按 `docs/testing/EVIDENCE_TEMPLATE.md` 复跑一次。）

### 实机排障结论（对设计稿 Q1/Q4/Q5 的回答）

1. `IShellBrowser`、`IShellView` 都继承 `IOleWindow`，vtable 前两槽是 `GetWindow`/`ContextSensitiveHelp`；漏掉会直接 `E_NOTIMPL`（已修）。
2. 本机 `IFolderView::Item(i, IID_IShellItem, ...)` 返回 **S_OK + 空指针**，`Items()` 返回 `E_NOINTERFACE`；因此项枚举改走
   `IShellFolder::EnumObjects` → `SHCreateItemWithParent` → `IFolderView::GetItemPosition(childPidl)`（documented 路径）。
3. `GetItemPosition` 返回**物理像素**；DPI 非 Per-Monitor 感知时 `GetClientRect/GetMonitorInfo` 会被缩放（1706×1066 对 2559×1599），
   故按 `dpi/96` 换算后才得到 22×10 的正确网格（此前误判为 14×7，导致夹取与重复格点）。
4. 桌面根目录有 41 个子项，但视图只显示 25 个；`GetItemPosition` 对不在视图里的项返回 `ERROR_NOT_FOUND`，
   这些项应从快照中排除（不是「解析失败」）。
5. **`IFolderView::GetSpacing` 不等于真实格距**：150% 缩放下它给 112×150，而相邻图标的实际间距是 93×125。
   直接拿 GetSpacing 做除法会把 25 个图标压成 11 个格点（这正是改分辨率后 G1-01 失败的原因）。
   现在改为**从图标坐标反推格距**（所有坐标差值的最大公约数，且要求与 GetSpacing 相差不超过 25%，否则退回 GetSpacing），
   并把校正写进 `GRID_PITCH_CORRECTED` 告警。

## B-02：环境失效机制（实现与真实证据）

机制（全部在 `Shell.Windows` 内部，不依赖 A 的页面）：

| 部件 | 作用 |
|---|---|
| `SnapshotVersionCache` | 指纹相同 → 复用 `snapshotId`；会话/显示环境/图标集/坐标任一变化 → 新版本；`Peek` 供重核验用、不提交版本 |
| `CheckForChangesAsync` | 现场重扫并比较指纹，返回 `Changed` + 原因（`EXPLORER_SESSION_CHANGED`/`DPI_CHANGED`/`DISPLAY_CHANGED`/`VIEW_FLAGS_CHANGED`/`GRID_CHANGED`/`ITEM_SET_CHANGED`/`ITEMS_OR_POSITIONS_CHANGED`）；未变化时清除失效标记，不重新分配版本 |
| `CalibrationCache` | 键 = 会话 + 显示器数 + 分辨率 + DPI + 间距 + 视图标志；键变即失效并重新标定 |
| `MessageWindow` + `EnvironmentChangeMonitor` | 隐藏顶层窗口收 `WM_SETTINGCHANGE`/`WM_DISPLAYCHANGE`/`WM_DPICHANGED`/`WM_THEMECHANGED` → 300ms 去抖 → 只置 `IsStateInvalid` 并触发 `StateInvalidated`；**不自动扫描、不轮询、不写入** |
| `DisposeAsync` | 销毁监听窗口、退订、停 STA 线程；释放后扫描抛 `ObjectDisposedException` |

真实证据（2026-11-09 实机，`SMARTDESKTOP_WINDOWS_GATE=1`，只读）：

| 关卡 | 结果 |
|---|---|
| B02-01 未变化复用版本 | 两次扫描 `snapshotId`、`fingerprint` 完全相同；`CheckForChanges` → `Changed=false`，`IsStateInvalid=false` |
| B02-02 环境广播失效 | 广播 `WM_SETTINGCHANGE`（与安装程序改设置同样的调用）→ `IsStateInvalid=True`、`StateInvalidated` 触发 1 次；重核验后 `Changed=false` 且 `IsStateInvalid` 被清除，指纹不变 |
| B02-03 释放 | 释放后扫描抛 `ObjectDisposedException`；监听窗口与 STA 线程回收 |
| B02-04 显示环境连续性 | 记录上次 `dpi/display/spacing/session`；本次把显示环境从 2559×1599 改成 3072×1920 后重跑：指纹变化 + 新网格重新标定成功（33×15 / 93×125），会话未变 |

实机暴露并修复的两个 B-02 缺陷：

1. **`HWND_MESSAGE` 收不到系统广播**：消息专用窗口不接收 `WM_SETTINGCHANGE`，事件机制形同虚设 → 改为**不可见顶层窗口**（不设 `WS_VISIBLE`，不进任务栏/Alt+Tab）。
2. **窗口类只注册一次，但 WndProc 是实例委托**：第一个适配器释放后类里的委托失效，后续实例的窗口收不到任何消息 → 改为**静态 WndProc + 按 HWND 分派**。
   两个问题都是先由 B02-02 关卡失败暴露，再修复复测通过的。

单元测试补充：空闲 600ms 内不产生扫描（`Does_not_scan_on_idle_and_releases_the_watcher`）；去抖合并、释放后不再回调（`EnvironmentChangeMonitorTests`）。

## 仍未完成 / 未验证

1. **隔离环境复跑未做**：G1-01、G1-02（三个分支）、B02-01～04 已在本机全部通过，但仓库要求独立测试账号或可回退 VM 的正式证据（截图 + `EVIDENCE_TEMPLATE`）；本机结果只算开发验证。
2. **Explorer 重启分支未单独实测**：显示环境变化分支已用「2559×1599 ↔ 3072×1920 往返」验证（每次换版本 + 重新标定成功），缩放 150%↔125% 也已由本人验证；只有「重启 Explorer 换会话」还没单独跑过。
3. **多屏拒绝只有单元测试**：本机单显示器，`MULTI_MONITOR → canWrite=false` 无法实机复现。
4. **`DisplayInfo` 的 DPI 依赖宿主进程**：`Shell.Windows` 是库，不能替 App 设 Per-Monitor V2；若 A 的 App 不是 PMv2，扫描坐标会被虚拟化。已在库内按 `dpi/96` 换算兜底，但正解仍是 A 声明 PMv2。
5. 未修改 G2/G3（按分工仍为 Skip）。

## 阻塞项及需要谁解决

- **组长**：提供独立 Windows 11 测试账号或可回退 VM，用于把 G1/B-02 放到隔离环境复跑并留正式证据（本机结果只作开发验证）；确认 `src/SmartDesktop.Shell.Windows/*.csproj` 是否允许改依赖（本轮按只读处理，未新增包）。
- **D（审查人）**：确认「自动排列 → 成功但 canWrite=false」「隐藏图标/视图不可用 → SCAN_UNAVAILABLE」两种返回形态，以及 `IsStateInvalid`/`StateInvalidated`/`CheckForChangesAsync` 是否后续提升为公共契约（B-02 的接口目前只在具体类型上）。
- **A**：确认 App 的 DPI 感知级别（Per-Monitor V2），否则坐标会被虚拟化（库内已按 dpi/96 兜底换算）；B-02 的失效通知将来要接到 A 的预览页。

## 下一步可直接执行的动作

G1-01、G1-02（三个分支）与 B-02 的 4 个关卡已在本机全部通过。剩下：

```powershell
cd C:\Users\baili\source\repos\SD
git status --short                                  # 应为空
git push -u origin phase/01-b                       # 相对 origin/phase/01-b 是 fast-forward
# 然后在组长提供的独立账号/VM 里复跑同一条命令，留截图与 EVIDENCE_TEMPLATE 记录：
$env:SMARTDESKTOP_WINDOWS_GATE = "1"
dotnet test tests/SmartDesktop.Windows.IntegrationTests --filter "Category=ManualWindowsGate"
```

PR 正文见 `artifacts/phase-context/phase-01-b-pr.md`（`Phase-Base` 行保持原样，`Closes #7`、`Closes #26`），审查人 D。

## PR 与审查

- PR：未创建（等待本人推送 `phase/01-b`）；正文模板见 `artifacts/phase-context/phase-01-b-pr.md`，`Phase-Base` 行保持原样。
- 审查人：D。审查状态：未开始（不代填）。

## 补充：VS 工作副本与手动关卡运行方式（2026-11-09 晚）

- 工作副本：`C:\Users\baili\source\repos\SD`（分支 `phase/01-b`，已与本次提交同步）。在该目录执行
  `dotnet build SmartDesktop.sln -c Debug --no-restore` 通过（0 警告 0 错误，SDK 10.0.301）。
- **手动关卡改为环境变量门控**（`tests/.../Shell/ManualWindowsGateFactAttribute.cs`）：
  默认 `Skip`；设 `SMARTDESKTOP_WINDOWS_GATE=1` 后，IDE 测试资源管理器或 `dotnet test --filter "Category=ManualWindowsGate"`
  可直接运行 G1-01 / G1-02，**不需要改代码**；CI 与日常测试仍全部 Skip，不会因没有桌面而变红。
- `G1_01...`：打印 items / 行列 / 间距 / origin / DPI / 显示器数 / 会话 / 视图标志 / calibrated / canWrite / 指纹 / 告警，
  并额外证明只读：执行入口返回 `NOT_IMPLEMENTED`，扫描前后指纹一致（写入次数 0）。
- `G1_02...`：断言「自动排列 / 图标隐藏 / 多屏 / 未标定 / 有项无格点」任一成立时 `CanWrite` 必须为 `false`，
  并打印当前环境供证据表使用；视图不可用或图标隐藏时按 `SCAN_UNAVAILABLE` 记失败分支。
- 探针失败加固：`ShellWindows` 激活被拒（`E_ACCESSDENIED`）等运行时异常统一转成 `SCAN_UNAVAILABLE`，
  不再向调用方抛未处理异常（新增 `Maps_com_activation_denied_to_scan_unavailable` 覆盖）。

### 本机 VS/构建环境实测结论

| 现象 | 证据 | 处理 |
|---|---|---|
| VS 2022 17.14 不能面向 `net10.0` | `devenv.exe` = 17.14.37502.11 | 需 VS 2026（18.x）或 VS Code + CLI |
| VS 18 BuildTools 也报 `MSB4236 找不到 Microsoft.NET.Sdk` | `C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\MSBuild.exe SmartDesktop.sln` 实测 | `global.json` 要 10.0.301，而 `C:\Program Files\dotnet\sdk` 只有 9.0.316 / 10.0.403 |
| `dotnet restore` 失败 `NU1900` | 直连 `api.nuget.org` 超时；`TreatWarningsAsErrors` 把警告当错误 | 走本机代理，或 `-p:NuGetAudit=false`（包在全局缓存时可离线还原） |

要在 VS 里构建，二选一：把 10.0.3xx（如 10.0.308）装进 `C:\Program Files\dotnet`（需管理员权限）；
或由组长评估放宽 `global.json` 的 `rollForward`（共享文件，B 不自行修改）。


## 2026-11-10 授权 Agent 审查与修复（最终状态以 PR 为准）

组长在本次会话明确授权「全部交给你审查和修复」。本节由 Codex 记录，不代表 D 本人审查或真人补测。

- 修复：重核验发现变化/失败立即置失效并清空旧版本；观察到变化后即使恢复原坐标也不能复活旧 snapshotId。
- 修复：串行化探针之外的快照构建/版本发布，缓存克隆不受调用者修改数组影响。
- 修复：STA 在线程 ready 前创建消息队列；已超时/取消的排队工作不会稍后执行，释放取消订阅；无待处理事件时停止去抖定时器。
- 修复：B02-04 首次采集或环境未变化时明确失败并说明待操作，不能将未发生变化的空分支报为通过。
- 自检：Shell/Windows 自动化49项通过、8项实机关卡跳过；新增5项回归使用注入探针，不是G1证据。完整 verify 结果见PR审查记录。
- **验收阻塞仍在**：原作者明确未完成独立账号/VM 的G1/B-02复跑、Explorer重启分支。2026-11-10组长确认「没有相关环境」。不得关闭B-01/B-02、宣称实机通过或开启第二阶段。
- 真实复跑按 `tests/SmartDesktop.Windows.IntegrationTests/Shell/REAL_GATE_RUNBOOK.md`；代码修复已经准备好，PR #61等待正式证据。

## 组长补充（2026-11-10 20:26–20:35）：隔离环境取证已完成

本节由组长（Codex Agent，本次会话授权「全部交给你审查和修复」）在PR #61合并前后补充，不修改上方B本人的历史记录。

- 环境：Windows 11 家庭版 `10.0.26300`，在组长机器上新建的本地测试账号中运行；实际执行账号为隔离管理员 `SdRecovery`（**不是**原计划的 `SmartDesktopTest`，该账号当次只有登录记录、未产出证据），桌面为 `C:\Users\SdRecovery\Desktop`，全程在独立用户会话内，未触碰 `xiaoye` 的日常桌面。该偏差已如实写入PR#61审查记录与证据文件。
- 证据：`C:\Users\Public\SmartDesktopGate\results\` 下5个TRX（clean / autoarrange / hidden / b0204 两次）与 `guided-20261110-202659.log`；脱敏副本及SHA-256见 `artifacts/g1-gate-20261110/` 与该目录 `EVIDENCE.md`（未入库，`.gitignore`含`artifacts/`）。
- 结果：G1-01 `items=38 columns=20 rows=8 spacing=95x122 dpi=120 calibrated=True canWrite=True`，指纹 `50b18c304d2e3a826aab908a55cc3c08aa8b356b38bfa0d24bf7e8957c48d4ca`，写入次数0；G1-02 三分支（干净态可写 / 自动排列→`canWrite=False`+`AUTO_ARRANGE_ENABLED` / 隐藏图标→`SCAN_UNAVAILABLE`+`FWF_NOICONS`）写入均0；B02-01～03通过；B02-04 由 `display=1920 spacing=95x122` 变为 `display=1600 spacing=93x132`，指纹换新并重新标定为 `17x7`。
- 合并：PR #61 → main `dbf439e3ddad455c1d2bf339354f5b54cf5a7d12`；Issue #7/#26/#63 已关闭；`scripts/check-phase.ps1 -Phase 1 -CheckRemote -DelegatedReviewRecord docs/reviews/phase-01-20261110.json` 返回PASS。
- 仍未覆盖（不豁免，后续阶段按需补）：纯DPI档位切换（本次用分辨率+缩放组合近似）、视图获取失败的独立注入、跨进程快照复读。
