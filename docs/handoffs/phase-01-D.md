# 第一阶段交接：角色 D（Storage / Zones）

- 任务 ID / Issue：D-01 [#13](https://github.com/WWK-HUB/SmartDesktop/issues/13)、D-02 [#14](https://github.com/WWK-HUB/SmartDesktop/issues/14)、D-03 [#15](https://github.com/WWK-HUB/SmartDesktop/issues/15)
- 角色、分支、基于的 main Commit：D；`phase/01-d`；基线 `ba09c4c40f32a7958d8ff43850232e52012c2f92`
- Contracts 版本：`2.0-predev.1`，本阶段未修改 Contracts/Mocks/fixtures/工程文件；未使用 A-03 新增 API

## D-01 实现可核验的 JSON 快照存储

实现行为：

- `JsonStore` 接受注入根目录（`JsonStoreOptions.RootPath`，生产默认 `%LOCALAPPDATA%\SmartDesktop`），测试只写临时目录。
- 文件名只由应用生成的 GUID 组成（`snap-<32位小写hex>.json`），用户标题/路径文本从不参与路径；索引里的文件名也要与 recordId 重新推导一致才被采用，避免借索引做目录穿越。
- 保存前校验：schema=2、SnapshotId 非空、itemId 唯一、`Fingerprint` 与 `ContractJson.ComputeFingerprint` 一致、类型枚举有效、超过大小/数量上限即拒绝。
- 写入：同目录新临时文件 → `FileOptions.WriteThrough` → `Flush(true)` → 关闭句柄 → `File.Move(overwrite:true)` 原子替换；索引同样原子写。
- checksum 按 ADR-0001 覆盖整个 `SnapshotRecord`（checksum 字段置空），保存后重新读文件、重算 checksum 和指纹；索引写完后再次读回并确认记录存在。任一步失败：删除刚写的快照文件、不写索引、返回 `SNAPSHOT_SAVE_FAILED` 且 `Data=null`。
- 文件系统通过 `IStorageFileSystem` 注入，测试用装饰器制造“写失败 / 写后损坏 / 读失败”的真实磁盘故障，而不是用 Mock 成功冒充。
- 说明写入保障边界：rename 在同一目录内原子；未实现目录 fsync，掉电瞬间的目录项一致性由 NTFS 负责，未在真实断电场景验证。

修改文件：

- `src/SmartDesktop.Storage/JsonStore.cs`（实现 `ISnapshotStore`/`ITemplateStore` 入口）
- `src/SmartDesktop.Storage/JsonStoreOptions.cs`、`IStorageFileSystem.cs`、`PhysicalStorageFileSystem.cs`
- `src/SmartDesktop.Storage/JsonStore.Index.cs`、`JsonStore.Templates.cs`、`JsonStoreModels.cs`
- 删除占位断言 `tests/SmartDesktop.Storage.Tests/StorageSeamTests.cs`，改为真实用例（占位测试已不能代表实现）

## D-02 实现快照历史、索引与模板接口

实现行为：

- `ListSnapshots`/`LoadSnapshot` 同时以 `index.json` 和 `snapshots/` 目录为准：坏 JSON、缺文件、版本不支持、checksum 不一致、指纹不一致、索引未登记都返回可解释的 `UnavailableReason`，`Load` 不返回任何可恢复对象，绝不生成空布局。
- 索引损坏或缺失时按快照目录**只读重建**（列出时重写 `index.json` 视为越权，本卡不做）；保存时在内存合并重建结果再写索引，并把旧索引保留为 `index.json.bak`；写后复读确认新记录存在。
- 模板：`tpl-<sha256(templateId)>.json`，内容为 `{schemaVersion, checksum, template}` 信封；读取校验版本、大小、checksum、TemplateId 与文件名一致、区域/类别/锁定键基本有效性；损坏模板在 `List` 中跳过、在 `Load` 返回 `STORAGE_CORRUPT`。
- 模板写入同样原子替换：新版本失败时旧文件保持可读（有测试）。
- 与 B 的契约往返：`SnapshotRef.SourceSnapshotId == snapshot.SnapshotId`、`SnapshotRef.Checksum == SnapshotRecord.Checksum`、`Load` 回来的 `SnapshotRecord.Snapshot` 满足 `PlanGuard.SameState`；另用 B 的替身 `MockShellAdapter.PrepareRestoreAsync` 验证“D 保存的恢复前备份能被 B 的恢复入口接受”，以及 checksum 被篡改的记录会被拒绝（`RestoreContractTests`）。

已知契约缺口：`ErrorCodes` 没有模板专用失败码，模板保存/读取失败暂用 `STORAGE_CORRUPT`。是否由 A-03 增补 `TEMPLATE_SAVE_FAILED` 之类错误码，请契约负责人确认；本阶段不擅自改公共契约。

## D-03 验证 Zones B1 视觉原型与 G3

实现行为：

- `WindowsZonesOverlay` 状态机 N（隐藏）→ P（准备）→ Z（可见），任何校验或显示异常都回到隐藏的 F；`Hide`/`Dispose` 幂等。
- 显示前重新校验：必须 `LayoutMode.Zones`、计划 `Valid` 且无阻断项、`ExecutionStatus.Ok`、实际快照指纹自洽且等于执行回读指纹、计划内每个图标实际格点与目标格点一致、分区不重复且不越界；不满足就隐藏并返回 `ZONES_UNAVAILABLE`。
- 视觉层（`WpfZonesWindow`）采用设计里的**候选 2：非激活视觉窗口**——顶层透明 WPF 窗口，`WS_EX_TRANSPARENT|NOACTIVATE|TOOLWINDOW`，通过 `SetWindowPos(HWND_BOTTOM)` 停在桌面之上、所有应用窗口之下；点击穿透、非激活、不置顶。先以 `Opacity=0` 创建并置底，再显示，避免闪一下。
- 为什么不用候选 1（WorkerW 子窗口）：`HwndSource` 作为跨进程 `WS_CHILD` + 分层透明窗口时**不渲染**（隔离账号实测 `zones-rendered=0/60`，截图全空）；顶层窗口的 `SetParent` 则会被 WPF 退回顶层。宿主选择代码保留在 `DesktopHostSelection`/`DesktopHostFinder`，作为将来候选 1 与诊断用，当前不参与显示；不发送 `0x052C`、不重排 Explorer。
- 2026-11-07 隔离测试账号（`SmartDesktopTest`，3840×2160）四轮：150% 自动 12/12；125% `-Manual` 保持 148s + 自动 13/13；125% 手动重启 Explorer 后 15/15（`explorer-desktop-ready`、`explorer-reshow` 通过，恢复截图正常）；100% `-Manual` + 自动 13/13。本人确认 **G3-01/02/03 全部通过**，G3 记录完成。证据草稿 `artifacts/g3-20261107/G3-evidence-draft.md`（不入库）。
- 默认 `ZonesOverlayOptions.Disabled`：G3 已记录（2026-11-07），但生产入口仍不显示真实分区，只保持 Native；测试用 `Prototype` + 注入窗口假件驱动真实状态机。
- overlay 不引用 `IShellAdapter`，不移动图标、不重启 Explorer、不抢焦点（T14 的自动化部分是“重复显隐 100 次、只创建一个窗口、结束隐藏、无 Shell 调用”）。

修改文件：

- `src/SmartDesktop.Zones/WindowsZonesOverlay.cs`、`IZonesWindow.cs`、`ZonesOverlayOptions.cs`、`WpfZonesWindow.cs`
- `src/SmartDesktop.Zones/DesktopHostSelection.cs`、`AssemblyInfo.cs`
- `tests/SmartDesktop.Windows.IntegrationTests/Zones/`（`ZonesFixture.cs`、`FakeZonesWindow.cs`、`ZonesOverlayTests.cs`、`DesktopHostSelectionTests.cs`）

**G3 已在隔离账号完成**：G3-01/02/03 由本人在 `SmartDesktopTest` 账号逐项确认（含 100%/125% DPI、锁屏、手动重启 Explorer），自动化四轮全 PASS。产品默认仍为 `ZonesOverlayOptions.Disabled`，真实 Zones 是否在 App 侧启用由 A 的集成任务决定，且需 B 评审合并后再谈。

## 验证命令、实际结果、证据路径

在仓库副本 `D:\sm-work`（`phase/01-d` 同一提交）执行，SDK 10.0.301：

| 命令 | 结果 |
|---|---|
| `dotnet build SmartDesktop.sln -c Release --no-restore` | 0 警告 0 错误 |
| `dotnet test SmartDesktop.sln -c Release --no-build --no-restore` | 通过 88、跳过 3（G1/G2/G3 人工关卡）、失败 0；其中 Storage 36、Zones 21 |
| `powershell -File scripts/verify.ps1` | PASS：backlog/phase 校验、restore --locked-mode、Release build、全部测试、DevHarness 9 个 Mock 场景、`git diff --check` 全过 |

对应验收点：

- T11（错误 JSON/不支持版本）：`Load_reports_json_corruption_and_list_marks_the_record_unavailable`、`Load_reports_an_unsupported_version_without_returning_a_record`
- T12（保存后复读失败）：`Save_returns_no_reference_when_the_read_back_checksum_differs`
- T13（ID 含路径符号）：`Saved_file_is_named_from_the_record_id_and_ignores_display_text`、`Template_id_with_path_characters_never_escapes_the_root`
- T14（重复 Show/Hide）：`Hundred_show_hide_cycles_keep_one_window_and_end_hidden`、`Hide_is_idempotent`、`Dispose_is_idempotent_and_releases_the_window`
- 索引/模板：`List_rebuilds_when_the_index_is_corrupt_without_rewriting_it`、`Snapshot_file_that_the_index_does_not_know_is_listed_as_unavailable`、`Index_entry_that_points_outside_the_snapshot_directory_is_ignored`、`Failed_template_save_keeps_the_previous_version`、`Saving_the_same_template_replaces_the_previous_content`
- B 恢复对接：`Saved_pre_restore_snapshot_is_accepted_by_the_shell_restore_contract`、`Restore_preview_rejects_a_record_whose_checksum_no_longer_matches`
- 限额：`Save_rejects_more_snapshots_than_the_configured_limit`

证据类型：以上全部为**自动化单元/集成测试（合成数据）**，不含真实 Windows 桌面写入，也不含真实 G3。

验证环境备注：本机 `D:\deepc` 由宿主沙箱打了 Low 完整性标签，从该目录启动的任何可执行文件都以 Low IL 运行，VSTest 测试宿主因此无法打开父进程而崩溃；所以本次在**工作区外的同一提交副本**运行构建与测试。CI/其他机器无此限制，PR 前请在正常目录复跑一次 `scripts/verify.ps1`。

## 仍未完成或未验证

- D-03 的 G3-01/02/03 已在隔离测试账号执行并通过；真实 Zones 对外仍默认关闭（`Disabled`），Native 不受影响。
- D-04 设置持久化、D-05 诊断日志、D-06 Zones 长期生命周期/环境变化降级、D-07 历史删除与磁盘异常、D-08 数据升级/备份恢复/索引重建，均属第二～四阶段，本阶段未做。
- 删除能力按设计“只允许用户显式删除”，本阶段没有删除 API；`index.json.bak` 只是索引备份，不是快照保留策略。
- 存储写入假设单进程（`JsonStore` 内部用信号量串行化；同一根目录被两个进程同时写索引未做跨进程锁）。
- 未做目录 fsync；未在真实断电/磁盘满场景验证，只做了注入的 IO 异常与写后损坏。
- 模板错误码复用 `STORAGE_CORRUPT`，待契约确认。
- Zones 只实现“后置桌面窗口”一路；非激活置顶窗口方案未实现（会遮挡全屏应用，G3-02 风险），WorkerW/Progman 结构变化时按失败隐藏。
- 原作者报告125%缩放实测通过（见上述四轮摘要）；本轮Agent未取得原始截图/逐项记录，也未复跑真实视觉层；多显示器不在基线。
- 未接入 A 的正式页面与组合根（A-11/A-12 之前仍默认 Mock）。

## 阻塞项及需要谁解决

- 审查：B（按安排 B↔D）。未代填审查结论。
- G3真实证据：原作者已报告在隔离账号完成，原始artifacts未提交；本轮仅核对提交中的报告，不冒称由Agent复验。真实Zones继续默认Disabled。
- 模板错误码：需要契约负责人（A-03/组长）确认是否新增。

## 下一步可直接执行的动作

1. 审查本分支 diff，重点看 `JsonStore.SaveSnapshotAsync` 的失败回滚、索引只读重建、`WindowsZonesOverlay.Validate` 的前置条件。
2. `git switch main && git pull --ff-only`，在正常目录执行 `scripts/verify.ps1` 复核。
3. 若要做真实 G3：在测试账号/VM 中按**附录 A** 的清单执行，逐项记录；任一项失败即保持 Disabled 并把缺陷写回本交接。
4. 第二阶段按 `docs/members/D.md` 顺序开 D-04～D-08。

## PR 链接、真实审查人和审查状态

- PR：[#59](https://github.com/WWK-HUB/SmartDesktop/pull/59)（open，head 以 PR 页面为准）
- 审查人：B；状态：未审查（0 条 review）

## 附录 A：G3 执行清单（2026-11-07 已在隔离账号执行）

> 状态：**已执行**（四轮，证据草稿 `artifacts/g3-20261107/G3-evidence-draft.md`，不入库）。以下清单保留供复测；
> 任一子项失败即隐藏视觉层、保持 Zones 禁用，**不能用 Mock / 假件结果替代真实验收**。
> 记录字段对齐 `docs/testing/EVIDENCE_TEMPLATE.md`。

### A.0 先填环境（复制到证据文件开头）

| 项目 | 填写 |
|---|---|
| 测试日期 / 执行人 | |
| Windows build（`winver`） | |
| 是否独立账号 / VM | 账号：______　VM 快照名：______ |
| 分辨率 / DPI | 1920×1080 / 100%：____　125%：____ |
| 显示器数量 | 1（基线只支持单显示器） |
| Explorer 会话 / 自动排列 / 显示图标 | |
| 代码 Commit | `git rev-parse HEAD`：__________ |
| 程序入口 | `dotnet run --project src/SmartDesktop.App -c Release`（Mock 数据） |
| 恢复手段 | 系统还原点 / VM 回滚 / 删除临时账号 |

### A.1 建立可测环境（只在本机临时改，不提交）

1. 确认 `git status` 干净，记录当前 commit。
2. 临时修改 `src/SmartDesktop.App/DemoSession.cs`：
   - 顶部加 `using SmartDesktop.Contracts;`、`using SmartDesktop.Zones;`
   - `public MockZones Zones { get; } = new();`
     → `public IZonesOverlay Zones { get; } = new WindowsZonesOverlay(ZonesOverlayOptions.Prototype);`
3. 临时注释 `src/SmartDesktop.App/MainWindow.xaml.cs:75` 的 `_session.Zones.FailShow = ...`（真实 overlay 没有该属性；这一行只服务 Mock 的 zones-failure 场景）。
4. `dotnet run --project src/SmartDesktop.App -c Release`，模式选 **Zones** → 预览 → 确认；应看到半透明分区出现在**图标后方**。
5. 测试结束必须还原：
   ```powershell
   git checkout -- src/SmartDesktop.App/DemoSession.cs src/SmartDesktop.App/MainWindow.xaml.cs
   git status   # 必须干净
   ```

> 不想改 A 的文件时，用 A.6 的独立小工具；两者都只验证视觉层，不能代替 A.2–A.4 的人工输入测试。

### A.2 G3-01 桌面输入：视觉层不得拦截

| # | 操作 | 预期 | 实际 / 截图 | 判定 |
|---|---|---|---|---|
| 1 | 单击桌面图标 | 正常选中；图标仍在分区前景 | | |
| 2 | 双击图标 | 正常打开程序 | | |
| 3 | 右键图标 / 右键桌面空白 | 正常弹出原生菜单 | | |
| 4 | 空白处按住拖出框选 | 正常框选多个图标 | | |
| 5 | 把一个图标拖到另一格 | 图标跟随移动，不被分区挡住 | | |

### A.3 G3-02 系统切换与焦点

| # | 操作 | 预期 | 实际 / 截图 | 判定 |
|---|---|---|---|---|
| 6 | 分区可见时在记事本输入 | 光标/输入都在记事本，不抢焦点 | | |
| 7 | Win+D 显示桌面 | 分区仍在图标后；不遮挡任务栏 | | |
| 8 | Alt+Tab（按住观察列表） | 分区不出现在切换列表，不抢焦点 | | |
| 9 | 打开普通窗口并最大化 | 分区不覆盖窗口 | | |
| 10 | 打开全屏内容（视频全屏 / 浏览器 F11） | 分区完全不可见或不遮挡 | | |

### A.4 G3-03 环境变化与反复显隐

| # | 操作 | 预期 | 实际 / 截图 | 判定 |
|---|---|---|---|---|
| 11 | 任务管理器重启 Explorer | 无残留分区；程序不崩溃；能重新显示 | | |
| 12 | Win+L 锁屏再解锁 | 安全隐藏或重新验证，无残影 | | |
| 13 | 显示设置改 125% | 分区仍与图标网格对齐（不偏移） | | |
| 14 | 改回 100% | 同上 | | |
| 15 | 连续显隐 20 次（隐藏 / 确认交替） | 每次状态正确，无窗口残留 | | |
| 16 | 关闭程序 | Alt+Tab / 任务管理器无残留窗口，桌面恢复 | | |

> 严格“100 次显隐”可用 A.6 循环工具跑，记录实际次数与结果；只做 20 次就如实写 20 次。

### A.5 判定、证据与收尾

- **全部通过**：在本交接和 Issue #15 写“G3-01/02/03 通过 + 证据路径 + commit”，Zones 才能对外称支持（仍需 D-06 的生命周期与环境变化处理）。
- **任一失败**：立即点“隐藏”或结束程序 → 记录现象、错误码（应为 `ZONES_UNAVAILABLE`）、截图 → 保持 `ZonesOverlayOptions.Disabled` → 在本交接写缺陷并通知组长/B；**不得修改测试或跳过**。
- 证据：截图/录屏放 `artifacts/g3-YYYYMMDD/`（`.gitignore` 已忽略，不入库）；截图前关掉与个人内容相关的窗口，路径信息打码。
- 收尾：恢复 DPI、还原 A 的两处临时改动、按需回滚 VM / 删除测试账号。

### A.6 可选：循环显隐小工具（不改 A 的文件）

在仓库外建一个临时 WPF 程序，引用构建出的 `SmartDesktop.Zones.dll`、`SmartDesktop.Mocks.dll`、`SmartDesktop.Contracts.dll`，按钮里执行：

```csharp
var overlay = new WindowsZonesOverlay(ZonesOverlayOptions.Prototype);
var snapshot = DemoFixture.Snapshot();
var plan = DemoFixture.Plan(snapshot, LayoutMode.Zones);
var state = new VerifiedActualState(snapshot, new ExecutionResult(plan.PlanId, ExecutionStatus.Ok,
    [.. plan.TargetCells.Select(t => new ItemExecutionResult(t.ItemId, t.Cell, t.Cell, ExecutionStatus.Ok, null))],
    Guid.NewGuid().ToString("N"), snapshot.Fingerprint));
for (var i = 0; i < 100; i++)
{
    await overlay.ShowZonesAsync(plan, state);
    await overlay.HideZonesAsync();
}
await overlay.DisposeAsync();
```

只记录“窗口是否出现/消失、是否残留”，输入的 G3-01/02 仍必须按 A.2–A.4 人工做。


## 2026-11-10 授权 Agent 审查与修复

组长在本次会话明确授权Codex审查/修复全部PR。本节不是B本人签署，也不是新G3通过记录。

- LoadSnapshot现在与List一致核对有效索引中的唯一登记、checksum、源ID、kind、版本与时间，拒绝孤立或与索引不符的文件；缺失/坏索引仍只读重建。
- 持久化JSON使用模块私有严格选项，拒绝缺少必填构造参数和null必需字段；坏记录/子结构返回不可用，不抛空引用。
- 模板List校验哈希文件名，保存后比较本次预期内容；复读损坏时恢复旧字节，回滚失败明确报错，不能声称保存成功。
- Zones新增摘要、PlanId、完整目标/逐项回读、实际网格、分区重叠核验；无效输入不创建窗口。只用旧Contracts，本阶段不依赖A-03新Guard。
- 回归：Storage46项通过；Zones28项通过、1项G3手动Skip。完整verify见PR审查记录。
- 本轮没有修改真实窗口渲染/输入/层级路径，没有启动真实overlay、改变系统设置或重启Explorer；原作者G3报告仅作为原始开发证据保留，不扩大兼容性结论。

- 补充修复：Hide与Dispose均失败时返回ZONES_UNAVAILABLE，不能把仍可见的窗口报告为成功隐藏；已加入故障回归。
