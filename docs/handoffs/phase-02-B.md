# 第 2 阶段交接 · 角色 B

- 分支：`phase/02-b`（基线 `e3cbc84`，main 已开第 2 阶段）
- 本阶段任务：B-03 #8 → B-04 #9 → B-05 #27 → B-06 #29（审查人 D）
- 当前进度：**B-03、B-04、B-05 代码与单元测试完成**；B-06 未开始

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
- 2026-11-17 已在独立测试账号执行真实关卡：`G2_01`、`G2_05`、`G2_06`、`G2_07`、`G2_08` 全部通过（5/5，0 失败）。证据见 [phase-02-b-g2-20261117.md](../testing/phase-02-b-g2-20261117.md)。
- 提醒：`B02_04` 现在按设计「没有环境变化就判失败」，重复运行会红；需要先改一次缩放/分辨率再跑。

### 收尾（2026-11-17 更新）

1. ~~隔离账号执行 G2-01（移动→回读→恢复）~~：已通过，记录见证据摘要。
2. “预览后桌面变化 → `PLAN_STALE`、0 新写入”由 `G2_08` 真实覆盖（改名即环境变化）；G2-03 的 Explorer/显示变化分支仍只有自动化用例。
3. G2-04（写入阻塞/超时 → 不并发新写入）尚未在真实桌面构造，保留为第 3 阶段 B-07 的诊断关卡。

## B-04（#9）恢复预览与恢复

### 实现

`PrepareRestoreAsync(target, current)`（只读，不写桌面）：

1. 校验快照记录 checksum（重算比对）→ `STORAGE_CORRUPT`；
2. 空快照 → `STORAGE_CORRUPT`；
3. `target.Snapshot.Grid` 与 `current.Grid` 不一致（显示环境/会话变了）→ `RESTORE_CONFLICT`；
4. 逐项用 `persistentKey` 唯一匹配：历史项缺位置/缺身份、当前找不到、历史内重复、类型变化 → `RESTORE_IDENTITY_MISMATCH`；
5. 生成恢复计划（历史项回原格点，当前新增项保留当前位置）并 `PlanGuard.Validate` → 不合法则 `RESTORE_CONFLICT`；
6. 返回 `RestorePreview`，**不做任何写入**。

`RestoreSnapshotAsync(preview, current, snapshotRef, approval)`：复用 B-03 的写入管线（`RunAsync`），但要求
`Approval.Action = Restore`、执行前快照必须是 `SnapshotKind.PreRestore`（恢复前再备份），其余校验（计划摘要、
会话状态、现场复核、逐项回读、未知锁定、并发 BUSY）与 B-03 完全一致。

### 新增文件与测试

| 文件 | 说明 |
|---|---|
| `tests/.../Shell/RestoreTests.cs` | 9 项：预览成功、损坏校验、显示环境不一致、缺失项、同名不同身份、新图标保留、恢复成功回读、缺 PreRestore 备份拒绝写入、Arrange 确认不能用于恢复 |
| `tests/.../Shell/G2GateTests.cs` | 新增 `G2_05_restore_preview_and_restore_round_trip`：移动→预览→恢复；双开关才运行 |

### 验证

```powershell
dotnet build SmartDesktop.sln -c Debug
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug   # 97 通过 / 10 跳过
scripts/verify.ps1                                                # PASS
```

### 未完成（B-04 收尾）

1. 在隔离环境跑 `G2_05`（真实恢复往返）与 `G2-05/G2-06` 异常场景（快照保存/复读失败、身份变化、DPI 变化）；
2. D 审查；通过后进入 B-05。

## B-05（#27）批量执行、坐标边界与逐项失败报告

### 实现

新增纯逻辑 `ShellWritePlan`（`Internal/ShellWritePlan.cs`），把「计划 + 源快照 + 当前 PIDL 映射」拆成三类：

| 类别 | 处理 |
|---|---|
| 已在目标格点 | **不写入**，仍逐项返回 `Ok`（跳过无变化项） |
| 找不到图标（无 PIDL / 解析失败） | 返回 `Failed`，不计入写入批次 |
| 需要移动 | 按 **≤32 项一批** 切分 |

`ComShellWriter` 据此改成**分批写入**：

1. 每批一次 `SelectAndPositionItems`，批后立即逐项 `GetItemPosition` 回读（半格容差）；
2. 某批 `HRESULT` 失败 → 后续批次不再执行，剩余项如实报告为未执行（失败隔离，不做循环重试）；
3. 全部结果按计划 `TargetCells` 顺序整理，保证界面逐项展示稳定；
4. PIDL 与 COM 对象生命周期：子 PIDL 写入后统一释放，`IEnumIDList`/`IShellFolder`/`IFolderView` 用 `Marshal.ReleaseComObject` 回收。

适配器侧：结果聚合为 `Ok / Partial / Failed`，**只有逐项回读全部命中才算 Ok**，不会因为 HRESULT 成功就整体报成功；计划一旦执行（含 Partial）即记入已执行集合，不能重复执行。
另外补了一条：计划里全部图标已在目标位时，返回成功的「无需移动」报告，而不是失败。

### 测试

| 文件 | 说明 |
|---|---|
| `tests/.../Shell/ShellWritePlanTests.cs` | 7 项：跳过已就位、缺失项不写、只规划需要移动的项、33 项切成 32+1、空列表、按计划顺序整理、全部就位时返回成功 |
| `tests/.../Shell/G2GateTests.cs` | 新增 `G2_06_batch_move_readback_and_restore`：5 个图标批量移动 → 逐项回读 → 还原；双开关才运行 |

```powershell
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug   # 104 通过 / 11 跳过
```

### 未完成（B-05 收尾）

1. 隔离环境跑 `G2_06`，记录批量规模、逐项坐标、回读结果；
2. 人工验证 HRESULT 失败/部分移动/图标中途增删的场景（G2-06 相关）；
3. D 审查后进入 B-06。

## B-06（#29）跨应用会话恢复与身份/环境边界

### 实现

恢复时的环境比较不再用整份 `Grid` 的校验和，而是只看**稳定显示参数**：

- 比较：显示器数、像素宽高、DPI、格距、origin、自动排列、图标可见；
- **忽略** `ShellSessionId`：Explorer 重启/应用重开后它必然变化，不应因此拒绝恢复（设计稿 2.4.3：允许恢复，重新枚举按解析名对应）；
- 分辨率/DPI/显示器数任一变化 → `RESTORE_CONFLICT`，不猜测、不自动重映射。

身份侧：历史快照里的 `itemId` 可能来自旧会话，**一律不作为凭据**；只按 `persistentKey` 唯一匹配，
生成的新计划全部使用当前会话的 `itemId`。路径变化/重名/多身份 → `RESTORE_IDENTITY_MISMATCH`；
历史目标格点被新图标占用 → 计划冲突，`RESTORE_CONFLICT`。

### 测试

`tests/.../Shell/CrossSessionRestoreTests.cs`（6 项）：

| 场景 | 期望 |
|---|---|
| 旧会话快照（itemId 全旧、SessionId 不同，显示参数一致） | 恢复预览成功，计划只用当前 itemId |
| DPI 变化 | `RESTORE_CONFLICT` |
| 分辨率变化 | `RESTORE_CONFLICT` |
| 身份（persistentKey）变化 | `RESTORE_IDENTITY_MISMATCH` |
| 历史格点被新图标占用 | `RESTORE_CONFLICT` |
| 多显示器（不支持环境） | `RESTORE_CONFLICT` |

```powershell
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Debug   # 110 通过 / 11 跳过
```

### 未完成（B-06 收尾）

1. 真实跨会话证据：关闭重开应用后从历史快照恢复；重启 Explorer 后再恢复；记录支持/拒绝边界（**仍未执行**，`G2_05` 为同一进程内往返）；
2. 历史快照里旧 `itemId` 不参与匹配的实机确认（`G2_07`/`G2_08` 已真实覆盖改名后拒绝，匹配策略仍只有自动化用例）；
3. ~~D 审查；阶段 PR 合并前补齐 G2-01～06 证据~~：证据已补齐，D 审查意见已按委托流程处理。

## 下一步

- 第 2 阶段 B 的四张卡代码完成，剩余全部是隔离环境的 G2 证据与 D 审查；
- 之后进入第 3 阶段 B-07（串行 STA、超时诊断、未知写入解锁条件）。




2026-11-17 委托审查修复。扫描和受控执行共用状态串行边界，备份复读绑定记录 ID、时间、版本与内容。恢复执行重新读取目标历史文件并核对重算布局和身份映射。识别歧义 PIDL 时拒绝写入，任一批读回失败停止后续批次，无需移动的成功报告绑定当前指纹。自动化覆盖删除或变更历史后零派发。G2-01～06、真实批量和跨会话仍待隔离环境执行。

### 2026-11-17 补齐真实负例关卡（G2_07 / G2_08）

审查意见指出真实关卡只覆盖了两条成功路径，负例需要单独证据。新增 `tests/.../Shell/G2NegativeGateTests.cs`，同样受 `ManualWindowsWriteFact` 双开关保护、默认 Skip：

| 关卡 | 真实操作 | 期望 |
|---|---|---|
| `G2_07_restore_preview_rejects_after_real_identity_change` | 拍历史快照后真实重命名一个桌面快捷方式 | `PrepareRestoreAsync` 返回 `RESTORE_IDENTITY_MISMATCH`，不产生写入；测试结束改回原名 |
| `G2_08_batch_plan_rejected_after_real_desktop_change` | 生成批量计划后真实重命名其中一个图标 | `ExecutePlanAsync` 返回 `PLAN_STALE`，复扫确认所有图标仍在原位（0 写入） |

隔离账号中的执行命令与证据要求：

```powershell
$env:SMARTDESKTOP_WINDOWS_GATE = '1'
$env:SMARTDESKTOP_G2_ALLOW_REAL_WRITE = '1'
dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Release --filter 'Category=ManualWindowsGate' `
  --logger 'trx;LogFileName=g2.trx' --results-directory artifacts/g2-isolated
```

原始 TRX 与控制台输出留在隔离机的 `artifacts/`，入库只放脱敏摘要（账号类型、Windows build、分辨率/DPI、commit、每项实际结果）。负例期间桌面被临时改名，结束后必须复扫确认恢复原名。

### 2026-11-17 真实关卡执行结果

隔离账号 `SdG2Gate`（非管理员）、Windows 10.0.26300、单显示器、125% 缩放、commit `e7ec4ae`：

| 关卡 | 覆盖 | 结果 |
|---|---|---|
| `G2_01` | 单图标移动 → 逐项回读 → 恢复 | 通过 |
| `G2_05` | 恢复预览 → 确认恢复 → 坐标回原值 | 通过 |
| `G2_06` | 批量移动 → 逐项回读 → 恢复 | 通过 |
| `G2_07` | 改名后恢复预览被拒（`RESTORE_IDENTITY_MISMATCH`） | 通过 |
| `G2_08` | 计划后改名执行被拒（`PLAN_STALE`），复扫 0 写入 | 通过 |

汇总：passed 5 / failed 0 / skipped 0。脱敏摘要与哈希见 [docs/testing/phase-02-b-g2-20261117.md](../testing/phase-02-b-g2-20261117.md)；原始报告不入库。

仍未覆盖：真实满盘/断电、安装包替换、跨会话（重启应用/Explorer）恢复、写入阻塞与超时的真实构造，以及多显示器与 100% 缩放组合。上述不计入本次通过数，保留到第 3 阶段 B-07 与后续实机复验。
