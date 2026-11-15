# 第 2 阶段交接 · 角色 B

- 分支：`phase/02-b`（基线 `e3cbc84`，main 已开第 2 阶段）
- 本阶段任务：B-03 #8 → B-04 #9 → B-05 #27 → B-06 #29（审查人 D）
- 当前进度：**B-03 代码与单元测试完成**；B-04/B-05/B-06 未开始

## B-03（#8）单图标执行、回读与串行超时控制

### 实现

`WindowsShellAdapter.ExecutePlanAsync` 现在按固定顺序执行，任何一步不通过都**不产生写入**：

1. `_writeBlocked`（上次结果未知）→ `EXECUTION_UNKNOWN`，要求重新扫描；
2. `PlanGuard.Validate(source, plan)`（共享约束）；
3. 观察状态失效 / `PlanGuard.SameState(source, _current)` → `PLAN_STALE`；
4. 同一 `planId` 只执行一次 → `PLAN_BLOCKED`；
5. 确认校验：非空、未使用、`Action=Arrange`、绑定 `planId`/`sourceSnapshotId`/`digest` → `APPROVAL_INVALID`；
6. **持久快照核验**：`ISnapshotStore.LoadSnapshotAsync` 重新读取，校验 checksum（含重算）、`SnapshotId`、`fingerprint`、`Kind=PreArrange` → `SNAPSHOT_SAVE_FAILED`；
7. **现场环境复核**：写入前重新扫描，指纹与源快照不一致 → `PLAN_STALE`；
8. 消费确认与 `planId`（未知结果也不允许用同一确认重试，ADR-0001 第 11 条）；
9. 在 STA 线程上调用一次 `IFolderView::SelectAndPositionItems`（`SVSI_POSITIONITEM`），随后逐项 `GetItemPosition` 回读，按**半格容差**判定 Ok/Failed/Partial；
10. 写入后重新扫描刷新 `_current` 并返回 `ActualFingerprint`；结果未知时置 `_writeBlocked`。

并发控制：`_writeGate` 同时只允许一次执行，第二次立即返回 `BUSY`，不排队。

### 新增/修改文件

| 文件 | 说明 |
|---|---|
| `Internal/ShellWriter.cs` | `IShellWriter` / `ComShellWriter`：枚举子 PIDL 按 `persistentKey` 定位、一次批量写入、逐项回读 |
| `WindowsShellAdapter.cs` | 执行管线、审批/计划/快照/环境校验、未知状态锁定、并发门 |
| `tests/.../Shell/ShellExecutionTests.cs` | 11 项单元测试（成功、伪摘要、已用确认、快照不匹配、无存储、过期、超时未知、未发出、partial、并发 BUSY、重复计划） |
| `tests/.../Shell/ExecutionFakes.cs` | `FakeSnapshotStore` / `FakeShellWriter` / 计划构造工具 |
| `tests/.../Shell/G2GateTests.cs` | G2-01 真实关卡：移动一个图标 → 回读 → 恢复，双开关才运行 |
| `tests/.../Shell/TempFileSnapshotStore.cs` | G2 关卡用的临时文件快照存储（写 + 复读校验，只写 `%TEMP%`） |
| `tests/.../Shell/ManualWindowsGateFactAttribute.cs` | 新增 `ManualWindowsWriteFactAttribute`：必须同时设 `SMARTDESKTOP_WINDOWS_GATE=1` 和 `SMARTDESKTOP_G2_ALLOW_REAL_WRITE=1` |

### 公开面变化（需要 D / 组长确认）

- 新增公开构造函数 `WindowsShellAdapter(ISnapshotStore? snapshotStore)`：写入前必须能重新读取持久快照，否则只能失败关闭。
  这是具体适配器上的**组合入口**，`IShellAdapter` 契约未变；如果评审认为它应算公共契约变更，请指出，我改成内部工厂方法。
- 其余新增类型（`IShellWriter`、`ComShellWriter`、`ShellWriteOutcome` 等）全部 `internal`。

### 验证

```powershell
dotnet build SmartDesktop.sln -c Debug
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug
#   → 88 通过 / 9 跳过（跳过的是手动关卡）
```

- G2-01 真实关卡默认 **Skip**，只有在授权的独立测试账号/VM 里同时设置两个环境变量才会真实移动图标：
  ```powershell
  $env:SMARTDESKTOP_WINDOWS_GATE = "1"
  $env:SMARTDESKTOP_G2_ALLOW_REAL_WRITE = "1"
  dotnet test tests/SmartDesktop.Windows.IntegrationTests --filter "Category=ManualWindowsGate"
  ```
- **尚未在隔离环境执行 G2-01～G2-04**，因此 B-03 还不能记为验收通过。
- 提醒：`B02_04` 现在按设计「没有环境变化就判失败」，重复运行会红；需要先改一次缩放/分辨率再跑。

### 未完成（B-03 收尾）

1. 在隔离 VM/测试账号执行 G2-01（移动→回读→恢复），记录前后坐标、错误与恢复结果。
2. G2-02（预览后人工拖动图标 → `PLAN_STALE`、0 新写入）、G2-03（预览后 Explorer/显示环境变化）、G2-04（写入阻塞/超时 → 不并发新写入）仍需人工构造并记录。
3. D 审查后按意见修正；通过后再进入 B-04。

## 下一步

- B-04（#9）：`PrepareRestore` + `RestoreSnapshotAsync`，用 `persistentKey` 唯一核验身份、恢复前再备份、二次确认；复用本卡的写入/回读管线。
- B-05（#27）：批量、坐标边界、逐项失败报告（当前管线已支持批量调用，需补真实混合图标验证与 PIDL 边界）。
- B-06（#29）：跨会话恢复与身份/环境边界。
