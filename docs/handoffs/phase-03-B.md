# 第 3 阶段交接 · 角色 B

- 分支：`phase/03-b`（基线 `0a8a795`，main 已开第 3 阶段）
- 本阶段任务：B-07 #28（审查人 D）
- 状态：**代码与单元测试完成，真实挂起/超时证据待补**

## B-07（#28）串行 STA、超时诊断与未知写入解锁

### 实现

**调用追踪**（`Internal/WriteLifecycle.cs`）：

- `WriteAttempt`：`CallId`、`TraceId`、`Operation`、`SourceSnapshotId`、`StartedUtc`，以及两个关键标记
  - `Started`：STA 线程真的取到这个任务；
  - `Sent`：`SelectAndPositionItems` 即将调用（在 COM 调用前一刻标记）。
- `ShellWriteState`：`Idle / Sending / InFlight / Blocked`；`ShellWriteStatus` 暴露当前状态、调用号、traceId、是否已发出、最后错误码与**人工处理指引**。

**STA 串行**：任务在 STA 开始时标记 `Started`。排队中的取消或超时会撤销任务；已开始准备的任务在每批 COM 写入前核验撤销状态。等待方返回超时后，STA 线程仍等实际 COM 调用返回并释放该调用使用的资源。

**结果判定**（`RunAsync`）：

| 情况 | 处理 |
|---|---|
| 超时/异常/取消，且 `Sent=false` | 按原因返回失败码，撤销后续派发 |
| 超时/异常/取消，且 `Sent=true` | 返回 `Status=Unknown`，不推断实际位置，进入 `Blocked`，拒绝后续写入（`EXECUTION_UNKNOWN`） |
| 正常完成（含 Partial/Failed） | 状态回到 `Idle`，逐项结果照常返回 |

生产写入在 `%LOCALAPPDATA%\SmartDesktop\shell-write.pending` 持久记录未完成调用的 traceId。预写记录失败会拒绝写入，STA 仍在运行时由独占文件句柄阻止其他实例清除记录。正常返回已知结果后清除记录。锁文件不含图标名称、路径或坐标。

**解锁条件**（`TryUnlockAsync`）：

1. 当前必须是 `Blocked`，且没有仍在执行的写入；
2. 必须显式传入「已人工确认前次 Shell 调用终止」；
3. 必须用**重新扫描后的新快照**（`SnapshotId` 必须不同于阻塞时那一版，且等于当前观察版本）。

扫描可以发现重启前留下的锁，但会保留锁定状态。未知结果会作废原快照，即使位置未变化也会生成新扫描版本。解锁后须重新扫描、生成计划并确认。锁记录损坏、无法读取或仍被持有时保持失败关闭。第四阶段组合根负责接入显式确认和解锁交互。

**诊断（接入 D-05）**：写入生命周期写 `IDiagnosticLog`（`DiagnosticEvent`，无自由文本）：

| Operation / Code | 时机 |
|---|---|
| `lifecycle` / `BUSY` | 确认消费、进入 Sending |
| `execute` 或 `restore` / 既有结果码 | 正常结束（含失败/部分） |
| `execute` 或 `restore` / `EXECUTION_UNKNOWN` | 已发出后超时、异常或取消，进入 Blocked |
| `lifecycle` / `OK` | 人工确认 + 新快照解锁成功 |

诊断使用 D-05 白名单，和执行结果、未知锁、解锁共用 traceId。诊断写失败不改变写入结果。A 的 Native 组合根仍需注入 D-05 日志实例。

### 公开面变化

- 新增公开构造函数 `WindowsShellAdapter(ISnapshotStore?, IDiagnosticLog?)`（组合根注入 D-05 诊断）；
- 其余新增类型（`WriteAttempt`、`ShellWriteState`、`ShellWriteStatus`、`WriteDiagnostics`）均为 `internal`；
- `IShellAdapter` 契约未变，`Contracts` 零改动。

### 测试

`tests/.../Shell/WriteLifecycleTests.cs`：

| 场景 | 期望 |
|---|---|
| 写前超时（`Sent=false`） | 失败、`Idle`、未标记已发出 |
| 发出后超时 | `Unknown` + `Blocked`，第二次写入 `EXECUTION_UNKNOWN` |
| 解锁三条件 | 旧快照不行、未确认不行、确认 + 新快照才行；解锁后用新计划执行成功 |
| 重建适配器 | 保留本机临时目录中的锁，重扫和新确认后仍拒绝写入，显式解锁后才能继续 |
| 诊断生命周期 | 按 `PreferenceGuard` 校验白名单，三个事件共用同一个 traceId |
| 真实 STA 等待超时（替身 writer） | 超时报告返回后仍拒绝解锁，直到 STA 实际返回 |
| 准备中撤销（替身 writer） | 准备放行后写入调用数仍为 0 |
| 重入 | 第二个写入 `BUSY` |

```powershell
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug --filter FullyQualifiedName~SmartDesktop.Windows.IntegrationTests.Shell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
```

Shell 筛选验证通过 91 项，跳过 9 项真实 Windows 手动场景。全仓验证通过 369 项测试和 9 个 Mock 场景，跳过 13 项手动关卡。测试使用受控探针、writer 和临时锁文件。

### 未完成（B-07 收尾）

1. 真实「挂起/阻塞 → 超时 → Unknown → 解锁」证据（G2-04 遗留项），需在隔离环境制造阻塞并记录；
2. 真实 Explorer 卡死/恢复后的解锁演练（确认「重启程序不算解锁」的实际表现）；
3. D 审查；阶段 PR 合并前补齐第 2 阶段遗留的 G2-04、重启恢复、多显示器与 100% DPI 复验。
