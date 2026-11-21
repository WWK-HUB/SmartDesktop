# 隔离环境完整 G3 关卡记录（100% 与 125% 缩放）

- 测试 ID / Issue / 代码 Commit：G3-01、G3-02、G3-03a、G3-03b、G3-03c、G3-03d / A-11（#38）、D-07 分区视觉层 / `235a0fff935faca3e5ba48f0e0d6b3417dd30933`（已由 [PR #89](https://github.com/WWK-HUB/SmartDesktop/pull/89) 合入 `73ce67b`）
- 测试人角色与日期：代理实测（隔离虚拟机内驱动真实界面），2026-11-21 09:44 至 19:09（本地时间）；结果由组长复核归档，不代表他人审查
- 证据类型：真实 Windows（独立虚拟机、单显示器、真实 Explorer 与真实分区视觉窗口）
- 环境：Windows 11 Enterprise Evaluation 10.0.26100（VirtualBox 7.0.26，4 vCPU / 4 GB），本地隔离账号 `sdtest`（Administrators 组成员但被 UAC 过滤为 deny-only，实测提权不可用）；单显示器，两轮分别在 **100%（96 DPI）** 与 **125%（120 DPI）** 下执行；桌面排序关闭、图标可见；桌面仅含 6 个合成快捷方式、3 个合成文本文件、2 个合成文件夹（共 11 项，另加系统回收站）
- 前置条件与恢复措施：`--startup-check` 必须先返回 `mode=Native status=OK canWrite=True dispatchedWriteBatches=0`，否则不进入真实写入；每轮开始前 `stop-dialogbot` 与遗留进程清理；每轮结束关闭应用并核对无残留进程与无残留分区窗口；虚拟机保留快照并整体留存，便于复测
- 输入和操作步骤：
  1. 以隔离账号登录交互会话，脚本经 `sd-run.ps1` 投到 session 1（不是服务会话）
  2. 运行 `C:\SDTest\payload\guest\s4-g3.ps1 <tag>`，`tag=100` 或 `125`；第三参数可把 100 轮改成快速轮次
  3. 脚本按 G3-01 → G3-02 → G3-03a → G3-03b → G3-03c 顺序执行，每步截图并跑独立的桌面坐标探针
  4. G3-03d 由 `lock-test.ps1` 单独执行，宿主在锁屏后注入口令并核对 `LogonUI` 消失再放行 guest
- 预期结果：五个子项全部满足 `docs/testing/G1-G3.md` 的口径；视觉层不拦截输入、不抢焦点、不置顶、不写坐标；环境变化后旧预览失效；退出后无残留

## 实际结果

### G3-01 原生输入（100% 与 125% 均通过）

分区可见时对合成图标逐项验证：

| 检查 | 100%（`s4-g3/100`） | 125%（`s4-g3/125`） |
|---|---|---|
| 命中图标的是 Explorer 而非分区窗口 | `HitOnIconIsExplorer=True`（`SysListView32` / `FolderView`） | 同左 |
| 单击不改变前台、不吞事件 | `ForegroundAfterSingleClick=Progman` | 同左 |
| 双击能打开目标应用 | `NotepadBefore=0 → NotepadAfter=1`，`DoubleClickOpenedApp=True` | 同左 |
| 右键能出真实上下文菜单 | `ContextMenuAppeared=True`，新出现 2 个顶层窗口 | `ContextMenuAppeared=True` |
| 框选能选中图标 | `MarqueeAttempts="780,378 -> 2,2 selected=12"`，`MarqueeSelectedCount=12` | `MarqueeSelectedCount=12` |
| 拖动生效且能复位 | `DragFrom=13,208 → DragTo=313,620`，`DragMovedItem=True`、`DragRestored=True`（指纹回到拖动前） | `DragMovedItem=True`、`DragRestored=True` |
| 空白处点击不落在分区层 | `HitOnBlankIsNotZones=True` | 同左 |

分区窗口扩展样式实测 `ex=0x080800A0`，即同时带 `WS_EX_TRANSPARENT`、`WS_EX_NOACTIVATE`、`WS_EX_TOOLWINDOW`，`TOPMOST=False`，与 `src/SmartDesktop.Zones/WpfZonesWindow.cs:145` 的实现一致。

### G3-02 窗口与焦点（100% 与 125% 均通过）

| 检查 | 结果 |
|---|---|
| `Win+D` 显示桌面 | 前台变为 `Progman`，分区窗口数仍为 1 |
| `Alt+Tab` 切换 | 前台回到应用；不得抢焦点这一条由前台归属判定 |
| 普通窗口在前台 | 记事本真实属主 pid 在前台（`ForegroundWithNotepadIsNotepad=True`），命中其编辑区 `RichEditD2DPT`，`HitOverNotepadIsNotepad=True` |
| 全屏窗口 | 画图最大化到 `rect=-8,-8,1032,728`（100%）/ `-9,-9,1289,749`（125%），`ForegroundFullscreenIsFullscreenApp=True`，`HitOverFullscreenIsNotZones=True`，分区窗口数仍为 1 |

### G3-03a 显示变化与旧预览失效（两轮均通过）

| 检查 | 100%（`s4-g3/100`） | 125%（`s4-g3/125`） |
|---|---|---|
| 分辨率真实改变 | `1280x800 → 1024x768`，`SetModeResult="OK 1024x768x32 (flags=0 rc=0 now=1024x768x32)"` | `1024x768 → 1280x800`，`SetModeResult="OK 1280x800x32 (...)"` |
| `ResolutionChanged` | True | True |
| 旧预览失效 | `PreviewInvalidated=True`（`ConfirmEnabledAfter=False`） | 同左 |
| 新增坐标写入为 0 | `HistoryBeforeChange=24 = HistoryAfterChange=24`，`ZeroWritesOnChange=True` | 同左 |
| 新分辨率下重新标定 | `GridLineAfterChange="12 个桌面图标 · 13 × 7 格点 · 可规划"` | 同左 |

分辨率经 Win32 `EnumDisplaySettings` / `ChangeDisplaySettingsEx` 改变并回读校验。`VBoxControl setvideomode` 在 headless + VBoxSVGA 下虽然返回 0 但实际不生效，未采用。

### G3-03b 100 次显隐（两轮均 100/100）

| 检查 | 100% | 125% |
|---|---|---|
| 目标轮次 | 100 | 100 |
| 完成轮次 | 100 | 100 |
| 错误轮次 | 0 | 0 |
| 重试次数 | 0 | 0 |
| 每轮判定方式 | 点击真实按钮后轮询分区窗口实际数量 | 同左 |
| 结束后分区窗口 | 1 | 1 |
| 循环期间坐标写入 | `ZeroWritesAcrossCycles=True` | 同左 |

循环日志逐 10 轮一行，100% 那轮为 `g303b-cycle-log.txt`（`10:31:52 cycle 90 ok=90 err=0` 至 `10:34:11 cycles done=100 errors=0`），125% 那轮为 `17:39:57 cycle 1` 至 `17:42:18 cycle 100`、末行 `cycles done=100 errors=0 lastErr=`。

### G3-03c 分区可见时重启 Explorer（两轮均通过）

| 检查 | 100% | 125% |
|---|---|---|
| Explorer PID 变化 | `8448 → 8148` | `4576 → 5136` |
| 应用存活 | True | True |
| 重启后分区窗口 | 0 | 0 |
| 确认按钮 | 被禁用（`ConfirmEnabledAfterExplorerRestart=False`） | 同左 |

### G3-03d 锁屏与解锁（125% 下通过）

| 检查 | 结果 |
|---|---|
| 锁屏前分区窗口 | 2（一层全屏覆盖 + 一个临时窗口） |
| 锁屏后前台 | `Windows Default Lock Screen`（`Windows.UI.Core.CoreWindow`） |
| 锁屏期间分区窗口 | 0（安全隐藏） |
| 锁屏期间应用存活 | True |
| 解锁确认方式 | 宿主注入口令并核对 `LogonUI` 进程消失后写 `unlocked.txt`，guest 只在看到该标记后才继续 |
| 解锁后应用存活 | True |
| 解锁后分区窗口 | 1（重新显示） |
| 跨锁屏坐标写入 | 0（指纹 `93671263babe…` 前后一致） |
| 重新核验后分区窗口 | 2 |
| 退出后残留 | 应用已退出（退出码 0），分区窗口 0 |

### 退出与残留（两轮均通过）

`Residue`：`AppExited=True`、`AppExitCode=0`、`RemainingAppProcesses=0`、`ZoneWindowsAfterExit=0`，退出后前台为 `Progman`。

## 通过 / 失败 / 未执行 / 无法确认

- **通过**：G3-01、G3-02、G3-03a、G3-03b（100/100）、G3-03c、G3-03d，在 100% 与 125% 两个缩放下均实测；本轮未发现遗留缺陷。
- **未执行**：多显示器场景（虚拟机只配了单显示器）；真实 Explorer 自身挂起（不是被主动结束）后的恢复；程序在写入未决状态下的跨进程重启。
- **无法确认**：真实用户桌面（本次只用合成项目）；UAT。

## 本轮发现并修复的两个缺陷

两个缺陷都在 125% 缩放下必然触发，96% 不会，因此此前 100% 的实测没有暴露。

1. **坐标快照把屏幕尺寸放大 1.25 倍**。`src/SmartDesktop.Shell.Windows/Internal/ComDesktopProbe.cs` 的 `DpiScale` 把「System DPI Aware」（WPF 默认的 awareness=1）误当成不感知，于是把 `GetClientRect` 的 1024×768 乘成 1280×960，快照记录与真实窗口尺寸不一致，`ZoneEnvironmentLease.Arm` 直接拒绝显示分区。修复为只对真正不感知（awareness=0）的进程乘以 `dpi/96`。
2. **把本应用自己的窗口误判成全屏应用**。`src/SmartDesktop.Zones/ZoneEnvironmentMonitor.cs` 的 `fullScreen` 判据只排除覆盖层句柄与 Shell 进程，没有排除本进程。125% 下应用窗口物理尺寸放大到 1300×900，盖住 1024×768 的桌面，于是被判成全屏应用遮挡。修复为抽出 `IsForeignFullScreen` 并增加本进程排除。

两处修复连同 `DpiScaleTests`（15 个断言组）、`FullScreenDetectionTests`（9 个用例）由 PR #89 合入，`scripts/verify.ps1` 在合入后全绿。

## 脱敏证据路径与校验

原始证据保存在本地忽略目录 `artifacts/smartdesktop-win11-revalidation-20261120/`（未入库），清单见同目录 `sha256-manifest.txt`（257 项，清单本身 SHA-256 `711dcfb5d529b1efb7384e41100fd8e91a6ada9c3d79c16d5dd66cf4146f79dd`）。

- `s4-g3/100/summary.json` · SHA-256 `a72d83d255a82aa9a4c6ddf7aa3ab9f96f7261aa2e412d71dc93480be8c01fb7`
- `s4-g3/125/summary.json` · SHA-256 `0b335248daad2a3d50e85751c8c9f76245ac9690e03e32af001fe3bae55a32be`
- `g3-03d/summary.json` · SHA-256 `9b8a7978243b8ab02f868b1b567976331ea84ef3768e52df27f051d08da08337`
- `s4-g3/100/g303b-cycle-log.txt`、`s4-g3/125/g303b-cycle-log.txt`：100 轮显隐的逐 10 轮记录
- `g3-03d/locked-screen.png`、`s4-g3/125/zones-shown.png`：锁屏画面与 125% 下分区已显示的界面
- 环境与前置：`s0-prep/environment.json`、`s0-prep/startup-check.txt`、`s0-prep/dpi-registry.json`、`s0-prep/explorer-before.json`

## 仍未覆盖的情况、关联缺陷与下一步

- 多显示器、真实 Explorer 自发挂起、真实用户桌面、UAT 均未覆盖，不得据此宣称这些条件已通过。
- G3 只在隔离虚拟机通过，验收口径按 [G1-G3.md](G1-G3.md) 仍需真实他人审查；本记录的审查条件按 [单人维护者授权](../deviations/maintainer-closeout-20261121.md) 登记为 `permanently-unmet`。
- 本轮同时确认：Explorer 进程被结束并重启时，应用不会主动把旧预览作废（`PreviewInvalidated=False`），但确认时会因 Shell 会话标识变化返回 `PLAN_STALE` 且坐标零写入。该行为已记入 [B-07 记录](b-07-explorer-revalidation-20261121.md)，是否补充主动监听 shell 重建信号是后续缺陷判断项。
