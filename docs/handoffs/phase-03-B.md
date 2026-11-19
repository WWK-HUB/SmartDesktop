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

**STA 串行**：`StaDispatcher.InvokeAsync` 增加 `onStarted` 回调，任务在 STA 线程真正开始执行时才标记 `Started`；
排队中被取消/超时的任务不会晚点启动，也不会被误记为「已发出」。

**结果判定**（`RunAsync`）：

| 情况 | 处理 |
|---|---|
| 超时/异常，且 `Sent=false` | 干净失败 `SHELL_WRITE_FAILED`，状态回到 `Idle`，桌面未被修改 |
| 超时/异常，且 `Sent=true` | 返回 `Status=Unknown`，进入 `Blocked`，拒绝后续写入（`EXECUTION_UNKNOWN`） |
| 正常完成（含 Partial/Failed） | 状态回到 `Idle`，逐项结果照常返回 |

**解锁条件**（`TryUnlockAsync`）：

1. 当前必须是 `Blocked`，且没有仍在执行的写入；
2. 必须显式传入「已人工确认前次 Shell 调用终止」；
3. 必须用**重新扫描后的新快照**（`SnapshotId` 必须不同于阻塞时那一版，且等于当前观察版本）。

三条缺一不可。**扫描本身不再自动解锁**（原先扫描会清 `_writeBlocked`，已移除）；重启程序也不会自动解锁旧确认——
用旧快照/旧确认执行会得到 `PLAN_STALE`。

**诊断（接入 D-05）**：写入生命周期写 `IDiagnosticLog`（`DiagnosticEvent`，无自由文本）：

| Code | 时机 |
|---|---|
| `WRITE_QUEUED` | 确认消费、进入 Sending |
| `WRITE_COMPLETED` / `WRITE_COMPLETED:<code>` | 正常结束（含失败/部分） |
| `WRITE_UNKNOWN_BLOCKED` | 已发出后超时/异常，进入 Blocked |
| `WRITE_UNLOCKED` | 人工确认 + 新快照解锁成功 |

诊断写失败不影响写入结果。

### 公开面变化

- 新增公开构造函数 `WindowsShellAdapter(ISnapshotStore?, IDiagnosticLog?)`（组合根注入 D-05 诊断）；
- 其余新增类型（`WriteAttempt`、`ShellWriteState`、`ShellWriteStatus`、`WriteDiagnostics`）均为 `internal`；
- `IShellAdapter` 契约未变，`Contracts` 零改动。

### 测试

`tests/.../Shell/WriteLifecycleTests.cs`（6 项）：

| 场景 | 期望 |
|---|---|
| 写前超时（`Sent=false`） | 失败、`Idle`、未标记已发出 |
| 发出后超时 | `Unknown` + `Blocked`，第二次写入 `EXECUTION_UNKNOWN` |
| 解锁三条件 | 旧快照不行、未确认不行、确认 + 新快照才行；解锁后用新计划执行成功 |
| 重启程序 | 旧快照/旧确认 → `PLAN_STALE`，不会被当成安全解锁 |
| 诊断生命周期 | 记录 `WRITE_QUEUED`、`WRITE_UNKNOWN_BLOCKED`、`WRITE_UNLOCKED` |
| 重入 | 第二个写入 `BUSY` |

```powershell
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug   # 132 通过 / 13 跳过
scripts/verify.ps1                                               # PASS
```

### 未完成（B-07 收尾）

1. 真实「挂起/阻塞 → 超时 → Unknown → 解锁」证据（G2-04 遗留项），需在隔离环境制造阻塞并记录；
2. 真实 Explorer 卡死/恢复后的解锁演练（确认「重启程序不算解锁」的实际表现）；
3. D 审查；阶段 PR 合并前补齐第 2 阶段遗留的 G2-04、重启恢复、多显示器与 100% DPI 复验。
