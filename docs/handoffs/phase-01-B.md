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
| `Interop/ShellInterop.cs` | 手写 `[ComImport]`：`IShellWindows`(IDispatch 4 + 9)、`IServiceProvider`、`IShellBrowser`(13)、`IShellView`(11)、`IFolderView`(14)、`IFolderView2`(+9)、`IShellItem`(5)、`IPersistIDList`(3)；常量与结构体 |
| `Interop/NativeMethods.cs` | DPI、显示器、`ILFindLastID`、消息泵、消息专用窗口、`SystemParametersInfo` |
| `Internal/ProbeModels.cs` | 探针原始数据（`ProbeItem` / `ProbeEnvironment` / `ProbeResult`）与失败分级 `ProbeStage` |
| `Internal/ComDesktopProbe.cs` | 只读 COM 链路：`FindWindowSW` → `IServiceProvider::QueryService` → `QueryActiveShellView` → `IFolderView2`；读取项、身份、像素、间距、视图标志、会话、DPI |
| `Internal/StaDispatcher.cs` | 专用 STA 线程 + 消息泵 + 串行队列 + 超时；消息专用窗口也挂在此线程 |
| `Internal/MessageWindow.cs` | `HWND_MESSAGE` 窗口，收 `WM_SETTINGCHANGE` / `WM_DISPLAYCHANGE` / `WM_DPICHANGED` |
| `Internal/GridCalibration.cs` | 像素↔格点标定（相位估计、边界夹取、残差校验）与 `CalibrationCache` |
| `Internal/DesktopSnapshotFactory.cs` | 组装 `DesktopSnapshot`：`CanWrite` 判定、告警、`Fingerprint = ContractJson.ComputeFingerprint(...)` |
| `Internal/SnapshotVersionCache.cs` | 状态版本：同指纹复用 `snapshotId`，变化换新；`Peek` 供重核验使用 |
| `Internal/EnvironmentChangeMonitor.cs` | 去抖状态机（可注入时钟）、释放后不再响应 |
| `tests/.../Shell/*.cs` | 42 项自动化测试（标定、CanWrite 矩阵、指纹、版本、去抖、STA、拒绝写入、超时、释放） |
| `tests/.../WindowsGateTests.cs` | G1 改为可执行的真实关卡（仍 `Skip`）；G1-02/G2/G3 保持 `Skip` |

接口变动：**无公共契约变更**。`WindowsShellAdapter` 在原 `IShellAdapter` 之上新增 `CheckForChangesAsync`、`IsStateInvalid`、`StateInvalidated` 事件与 `IAsyncDisposable`（只在具体类型上，不动接口）；`ShellStateChange` / `ShellStateInvalidatedEventArgs` 为模块内 public 记录，未进入 Contracts。是否提升为公共契约留给 A-03/评审决定。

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
dotnet build SmartDesktop.sln -c Release          # 通过，0 警告 0 错误
# 本机 vstest testhost 无法在受限令牌下 OpenProcess 父进程，dotnet test 会在 testhost 启动阶段中止；
# 因此用等价的反射运行器直跑全部 5 个测试程序集：
#   passed=76 failed=0 skipped=4（4 项均为 ManualWindowsGate）
dotnet run --project tools/SmartDesktop.DevHarness -c Release -- all   # Mock 九场景未受影响
```

- 证据类型：**自动化 / Mock**。测试目录：`tests/SmartDesktop.Windows.IntegrationTests/Shell/`。
- `scripts/verify.ps1`：restore、build、validate-backlog/phase-plan 全部通过；在 `dotnet test` 处中断，原因是本机 testhost 环境限制（见下），**不是代码失败**。因此 **未把 verify 记成通过**。
- trx 残留：`artifacts/TestResults/20261109-125946-004/`（`artifacts/` 已 gitignore）。

## 仍未完成 / 未验证

1. **G1-01、G1-02 真实证据未取得**：没有独立测试账号或可回退 VM，且本机在当前受限环境下所有自建进程激活 `ShellWindows`（LocalServer32 = `rundll32 shell32.dll,SHCreateLocalServerRunDll`）都返回 `E_ACCESSDENIED`；`Engine\powershell.exe` 内可激活，说明是本机进程沙箱限制而非代码路径。**不把 Mock 或未执行当作通过。**
2. **真实 COM 链路未做运行时验证**：vtable 已按 SDK 头逐槽核对，但 `FindWindowSW` 的实际返回、`GetItemPosition` 的坐标原点、`GetSpacing` 语义、`FWF_NOICONS` 的实际置位，全部仍需 G1 实测确认（设计稿 Q1/Q4/Q5）。
3. **`DisplayInfo` 的 DPI 依赖宿主进程**：`Shell.Windows` 是库，不能替 App 设 Per-Monitor V2；若 A 的 App 不是 PMv2，扫描坐标可能被虚拟化。已按「不自改 DPI」处理，需要 A 确认清单。
4. 未修改 `WindowsGateTests` 的 G2/G3（按分工仍为 Skip）。

## 阻塞项及需要谁解决

- **组长**：提供独立 Windows 11 测试账号或可回退 VM（G1 前提）；确认 `src/SmartDesktop.Shell.Windows/*.csproj` 是否允许改依赖（本轮按只读处理，未新增包）。
- **D（审查人）**：确认上面第 1、2 条返回形态与错误码映射。
- **A**：确认 App 的 DPI 感知级别（PMv2）。

## 下一步可直接执行的动作

在**普通交互式终端**（非受限沙箱）里，于 `phase/01-b` 分支执行：

```powershell
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Release --filter "Category=ManualWindowsGate"
```

若 G1 通过，把 `WindowsGateTests.G1_real_scan_and_grid_calibration` 的 `Skip` 去掉并按 `docs/testing/EVIDENCE_TEMPLATE.md` 记录 `count / 身份 / 坐标 / 间距 / origin / 指纹 / 截图对照 / 写入次数 0`；G1-02 再分别手动切换自动排列、隐藏图标并记录返回码。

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
