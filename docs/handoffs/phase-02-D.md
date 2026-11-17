# 第二阶段 D 交接：持久化、诊断与 Zones 生命周期

更新日期：2026-11-14。任务顺序 D-04 → D-05 → D-06 → D-07 → D-08，对应 #33～#37；分支 `phase/02-d`。

Phase-Base: e3cbc84d282080968a7cb7c94c2ffa3bd2d5fe7f

第一阶段已经全部合并并通过阶段闸门。本分支由 `start-phase.ps1 -Role D -Phase 2 -Offline` 在刚克隆的 `origin/main` 创建；没有拉取同阶段其他成员未合并实现，也没有覆盖旧工作目录的未提交内容。

采用已合并公共边界 `2.0-predev.1+preferences.1`。不修改 Contracts、Mocks、共享 fixtures、项目/锁文件、CI/脚本或 A/B/C 代码。以下新增恢复/导出入口属于 D 模块自身能力，不是擅自增加公共接口要求；后续 A 按阶段计划接线。

本轮范围经用户确认：**完成代码与自动化验证，D-06 实机复验待安排**。第一阶段 G3 的原作者报告继续有效，但不冒充此次新增监测逻辑的实机证据。生产默认保持 `ZonesOverlayOptions.Disabled`。

## D-04 设置、规则与人工覆盖

`JsonStore` 实现 `ISettingsStore`、`IUserRuleStore`。沿用注入的绝对根目录和 `IStorageFileSystem`；生产默认 `%LOCALAPPDATA%/SmartDesktop`，与程序安装目录分离。

| 文件 | 版本与内容 | 缺文件行为 |
|---|---|---|
| settings.json | AppSettings，schemaVersion=1 | UsedDefaults=true，Native、AI关闭、不自动显示分区 |
| rules.json | UserRuleSet，schemaVersion=1 | 空规则集 |
| overrides.json | ManualOverrideSet，schemaVersion=1 | 空覆盖集 |
| snapshots/snap-GUID.json | 原 SnapshotRecord，schemaVersion=2 | 不可恢复 |
| templates/tpl-SHA256.json | 原 TemplateEnvelope，schemaVersion=2 | 不可读取 |
| index.json | 原 SnapshotIndexDocument，indexSchemaVersion=1 | 只读枚举核验快照，不自动写盘 |

偏好文档直接使用冻结 DTO，不另造跨模块信封。拒绝缺字段、未知字段、重复键、数字枚举、坏 JSON、非法值和未知版本。三种偏好文件各限 8 MiB，规则/覆盖数量与标识准入复用 `PreferenceGuard`。现有文件损坏时返回失败，不以默认值覆盖。

写入流程：冻结输入 → 公共准入校验 → 校验现有文档 → 保存并复读旧字节 `.bak` → 同目录临时文件、Flush(true)、原子替换 → 精确复读新字节。提交或复读失败则恢复旧字节；回滚也失败时仍保留已复读的 `.bak`，返回失败，不能显示“已保存”。提交前支持取消；进入提交后恢复一致性的工作不受取消打断。

人工覆盖仅保存 persistentKey、ItemKind、类别、启用状态和覆盖ID。重新扫描后通过 `PreferenceGuard.Resolve` 唯一匹配当前 itemId；同名不同身份、缺失或类型改变被拒绝。D 不负责规则分类算法。设置值仅为偏好，不生成 Approval，不写启动项、不改变系统设置、不调用 Shell。

同一进程、同一规范化根目录的所有 JsonStore/LocalDiagnosticLog 实例共用串行门，读、写、删除、重建相互排斥。**未提供跨进程事务锁**；生产组合根须由后续 A-10 单实例约束保证一个进程拥有该根，不能让多个程序进程同时写同一数据目录。

## D-05 本地诊断

`LocalDiagnosticLog` 实现冻结的 `IDiagnosticLog`。文件位于 `logs/diagnostics-0.json` 至 `diagnostics-4.json`，封装版本1；默认每段最多1 MiB、保留5段。轮转只写固定编号日志段，不调用历史删除、不枚举/清理快照，也不接受任意输出路径。

每条记录仅含冻结合同的 UTC、32位小写GUID traceId、level、operation、code、可选数量。所有字符串槽位经 `PreferenceGuard` 白名单验证，没有文件名、完整路径、正文、异常栈、模型密钥或自由消息槽位。损坏/未知字段/版本文件拒绝读取和导出，不直接复制原始字节。

`ReadTraceAsync(traceId)` 跨段查询并去重；D本地 `ExportAsync(explicitlyConfirmed)` 仅在显式操作后返回重新验证的 DTO 数组，由后续 UI 决定保存位置。导出失败不回传可能带个人文本的原文件。

后续 A/B 接线约定：同一业务操作把既有 traceId 原样用于 `scan → backup → execute → restore → zones`；也支持冻结白名单中的分类、计划、设置、历史等事件。状态使用现有 level/code 记录，不新增 DiagnosticEvent 字段；业务仍以 Result 与 ExecutionResult.Status 为准，尤其 partial/unknown 不能由日志OK推断执行成功。写日志失败返回 `DIAGNOSTIC_WRITE_FAILED`，不得改写业务失败、替代 SnapshotRef 或放行未备份执行。

本轮以真实临时目录验证上述整条 trace 链；App/Shell 的生产调用接线属于后续 A-11/B-07，没有越界修改其他成员代码。

## D-06 Zones 生命周期与环境失效

继续使用第一阶段 G3 的非激活、透明、桌面底部 WPF 窗口路径，不重新接管图标。仅操作自有窗口；没有 Shell 写入、Explorer 重启、跨进程重排窗口或全局置顶代码。标题和背景保留原渲染，横/纵像素分别按窗口 DPI 转为 DIP。

`WindowsZonesOverlay` 新实现 `IZonesStateProvider`：

- 显示先核对计划摘要、完整成功报告、逐项回读、实际快照指纹、网格及分区。成功缓存计划副本和实际状态ID/指纹；调用者修改返回数组不能污染缓存。
- 纯 Hide 保持 N 并保留视觉缓存；Invalidate 隐藏并清空缓存，记录失效时间。失效前采集的实际状态不得再次 Show，必须重新扫描与核验；不通过移动图标修补视觉错误。
- 每次 Show 用代次检查防止同步重入的环境失效被随后“显示成功”覆盖。显示失败、隐藏/释放失败均报告 F，不把仍可见的窗口声称为隐藏成功；释放可重试。
- 生产适配器须在应用 STA UI Dispatcher 构造并在该 Dispatcher 关闭前 Dispose。异步续体调用先派发到所属 Dispatcher，再进入状态锁，避免 UI/锁互等。测试窗口无需 WPF Dispatcher。
- 正常 Dispose 解除环境回调、WPF HwndSource hook、WTS会话通知、定时器订阅并关闭自有窗口；纯 Hide 保留环境监测，以便隐藏期间的缓存也能失效。

`ZoneEnvironmentMonitor` 在自有 HWND 上监听 Display/DPI/Settings/WTS/TaskbarCreated 消息，并每250ms只读复核桌面宿主句柄/PID、分辨率、DPI、显示器数、输入桌面可用性和前景全屏窗口。环境租约只能显式核验后建立；变化立即消费租约、隐藏并清缓存，不自动重显、抢层级或重启 Explorer。全屏判定采用保守几何边界，覆盖整个桌面的窗口可能被安全隐藏处理。

订阅与注销依据 Microsoft [WTSRegisterSessionNotification](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsregistersessionnotification) 文档；只读输入桌面检查参考 Microsoft [IsOnInputDesktop 示例](https://devblogs.microsoft.com/oldnewthing/20201202-00/?p=104504)。未知桌面结构、通知注册失败或环境探测失败均保持隐藏；兼容性结论见下述复验记录。

### 隔离实机复验（G3 自动化与执行人确认项已记录）

不得在日常桌面重启 Explorer、修改缩放或测试图标写入。使用独立账号/可回退VM，在原第一阶段 G3 工具中引用本分支 Zones DLL；构造入口保持在 STA，并显式选择 Prototype。记录代码提交、Windows build、DPI、显示器数、执行人、逐项结果与脱敏证据。

| 场景 | 本轮实机状态 | 预期 |
|---|---|---|
| 100次真实显隐及退出 | **96%/125% 自动化通过**：2026-11-14 17:09:10、17:22:45 两轮 `-Manual`，`cycles` failures=0；17:02:20、17:23:21 两轮 Explorer `cycles` 也通过；`dispose` 0窗口 | 一个自有窗口，无可见残留，退出后无监测订阅/计时器 |
| 单击、双击、右键、框选、拖拽、键盘 | **执行人确认通过（2026-11-14，A）**：均实际尝试；工具不记录人工项 | 原生桌面输入不受影响，标题可辨，无焦点窃取 |
| Win+D、Alt+Tab、普通/最大化窗口 | **执行人确认通过（2026-11-14，B）**：均实际尝试 | 视觉层不出现在切换列表，不覆盖应用 |
| Explorer 重启 | **96%/125% 自动化通过**：2026-11-14 17:02:20、17:23:21，`explorer-reshow`/`explorer-no-stale` PASS；旧状态拒绝由自动化覆盖，实机旧计划未单独复核 | 隐藏并清缓存，旧状态拒绝；重扫核验后才能再显示 |
| 100%↔125% DPI/分辨率变化 | **96%/125% 自动化通过**（@96/@120，两轮各自 `zones-rendered` PASS、`cycles` 0）；旧坐标残影**执行人确认无** | 隐藏失效，无旧坐标残影，重扫后对齐 |
| 锁屏/解锁、会话断开 | **执行人确认通过（2026-11-14，C）**：锁屏隐藏、解锁不自动重显 | 隐藏失效，解锁不自动重显 |
| 全屏进入/退出 | **执行人确认通过（2026-11-14，D）**：全屏隐藏、退出不自动重显 | 隐藏失效，退出不自动重显 |
| Show中变化、重复退出与释放 | 自动化覆盖（重入/失效/释放失败测试）；**执行人确认实机重复显隐/退出无异常** | 不产生迟到成功、异常残留或自动图标重排 |

2026-11-14 实机记录（测试账号 `SmartDesktopTest`，Windows 10.0.26300，3840×2160，单显示器）：

- 96%：`-Manual` 报告 `artifacts/g3-runs/20261114-170910/report.md`（`cycles failures=0 elapsed=271ms`，`manual-hold` 44s）；`-RestartExplorer` 报告 `artifacts/g3-runs/20261114-170220/report.md`（`explorer-reshow` PASS）。两轮 `commit` 当时为 `unknown`（测试副本缺 `.git`）。
- 125%：`-DryRun` 17:22:04 探测 `3840x2160@120`，宿主找到；`-Manual` 报告 `artifacts/g3-runs/20261114-172245/report.md`（DPI 120，commit `81a7b5b`，`cycles failures=0 elapsed=299ms`，`zones-rendered` 49/60=0.82，`manual-hold` 7s）；`-RestartExplorer` 报告 `artifacts/g3-runs/20261114-172321/report.md`（DPI 120，commit `81a7b5b`，`cycles` 0、`explorer-reshow` PASS）。
- **人工项**：执行人于 2026-11-14 确认 A（输入）、B（切换）、C（锁屏）、D（全屏）均实际做过并通过；`manual-hold` 时长（96%=44s，125%=7s）只是工具记录，不作为人工证据。
- 证据与提交的绑定：125% 两轮报告自带 `commit 81a7b5b`；96% 两轮报告本身没有提交号（冒烟副本缺 `.git`），这是记录缺口，不回填。`81a7b5b` 与其父提交 `915bcd4` 均只改本文档，`git diff 81a7b5b^ 049b9b0 -- src/SmartDesktop.Zones tests/SmartDesktop.Windows.IntegrationTests/Zones` 为空，因此 96%/125% 四轮与当前分支跑的是逐字节相同的 Zones 源码；但“报告未写提交号”这一点仍按原样保留。
- 证据范围边界：本节只覆盖 G3 视觉层的自动化项与执行人确认项；真实满盘/断电、安装包替换、真实图标写入与恢复不在此节，仍按下方验证表待安排。原始 report 位于测试机 `artifacts/g3-runs/`，按仓库政策不入库、不提交个人路径与截图。
- 结论：**G3 自动化覆盖 100/125% DPI、100 次显隐、退出清理、Explorer 重启；执行人确认 A-D 人工项通过。D-06 的证据记录以本节为准，不存在“另有未完成的 D-06 复验”；PR 使用 `Closes #35`。**
- 2026-11-17 组长复核：确认上述证据记录可作为 D-06 阶段依据（依据为用户当日指令“帮我补齐所有缺陷，并合并，直到能够进入第三阶段”）；真实满盘/断电与安装包替换仍为后续选项，不计为已通过。

## D-07 显式删除与保留

`JsonStore` 实现 `ISnapshotHistoryMaintenance`。删除要求真实明确确认、非空一次性RequestId、指定RecordId及当前checksum完全匹配；不接受任意路径。损坏/缺失/未登记记录不获得删除授权。请求绑定快照记录，不是桌面图标或磁盘原文件。

事务顺序：核验请求和索引/记录 → 持久化并复读请求凭据 → 持久化并复读删除标记 → 删除该记录文件 → 原子更新并复读索引 → 标记完成。请求凭据与标记位于应用自有 `deletions/`，文件名由GUID生成；RequestId跨重开仍不得重复使用。

部分提交返回 `HISTORY_DELETE_FAILED`，说明记录文件/删除标记实际是否存在及索引提交尚未确认。只要删除标记存在（包括损坏标记），Load/List/只读及显式索引重建均不得恢复该记录。修复IO问题后，未完成的有效标记允许用户用**新的RequestId重新明确确认**继续删除；已完成记录/损坏标记不自动清理。

快照数量达到上限明确拒绝新增，绝不按时间或日志轮转自动删快照。显式删除释放容量。标记和请求凭据不自动裁剪，以维持旧引用及一次性请求语义；大量历史的磁盘占用仍由用户显式管理。

## D-08 版本、备份与索引恢复

实现冻结 `IDataMaintenance`。`InspectVersionAsync` 检查实际文档版本和内容；批量快照/模板混合版本返回 DetectedVersion=-1 且 CanRead=false。支持版本见上表，诊断元数据为1。

仓库未发布可转换的旧设置/快照格式，因此**不存在虚构的0→1或1→2迁移**。`MigrateAsync` 仅接受明确确认的当前版本验证，报告 Changed=false、OriginalPreserved=true、BackupId=null；未知/未来版本及未定义转换返回 `UNSUPPORTED_DATA_VERSION`，不覆盖原件、不生成假备份。未来定义真实旧格式后需按公共契约流程增加转换与回归。

`RebuildSnapshotIndexAsync(true)` 逐条验证文件名/recordId、schema、checksum、fingerprint，再纳入索引；不可信记录及仍在旧索引中但缺失的记录ID列入 UnavailableRecords。跳过临时残片和删除标记记录。坏索引原字节先保存并复读到 `index.json.bak`，再提交和复读新索引；未来版本索引拒绝重写。失败回滚旧索引，不把坏快照改成可恢复。

### 可复现恢复步骤（仅 D 模块入口；正式界面后续接入）

1. 对 Settings/Rules/Overrides/SnapshotIndex 调用 `InspectBackupAsync(kind)`，显示其 SavedAtUtc、CanRestore 和checksum。备份可保留损坏原件用于排查，但 CanRestore=false 不能恢复。
2. 用户选择后，把所见checksum和明确确认传给 `RestoreBackupAsync(kind, checksum, true)`。该方法再次读取并核对所选字节、版本与内容，拒绝已变化的备份；索引备份还逐条核对现存快照并排除删除标记。
3. 被恢复的原文件先保留到 `.bak`；选中的有效备份另保留在固定 `.recovery` 文件后再提交，因此二次IO故障仍有恢复源。未来版本的当前文件不允许被旧备份覆盖。成功后重新 Load，不能只凭按钮事件显示成功。
4. 若需要回退一次成功的偏好修改，先 Inspect `.bak` 并确认其可读，再按第2步恢复。若 `.bak` 本身是损坏原件，则不可用作回退；`.recovery` 为人工故障排查保留，不自动加载/提升为正式数据。
5. 索引缺失或损坏时，先用 List/Load 只读核验；需要落盘修复再显式 Rebuild。临时 `.tmp` 不自动采用。应用目录替换后继续使用同一数据根即可；自动化覆盖新JsonStore实例重开，真实安装包替换/断电测试没有冒称已完成。

## 验证与边界

使用 SDK 10.0.301，所有存储测试均在独立临时目录、合成数据运行；Windows自动化用自有窗口假件/环境观察值，不执行真实桌面移动。无外发桌面数据。

最终验证执行于2026-11-14（审查修复后在独立副本复跑，未提交原始日志/个人路径）。共286通过、0失败、8跳过；跳过的是既有 G1/G2/G3 和 B-02 实机关卡，不计为通过。

| 验证项 | 结果 |
|---|---|
| 锁定依赖、Release全方案构建 | 通过；0警告、0错误 |
| Storage 自动化（含A-03五类合同语义） | 81通过、0失败 |
| Windows 自动化（含Zones生命周期与环境租约） | 92通过、0失败、8实机关卡跳过 |
| 原 Contracts/App/Planning 测试、9个Mock场景 | 分别38/45/30通过；Mock 9/9通过 |
| scripts/verify.ps1、git diff --check | 通过 |
| D-06 真实满盘/断电、安装包替换 | 待安排；不计入自动化通过数（G3 显隐/DPI/Explorer 复验见上节） |

故障证据覆盖：只读/满盘/读失败注入；保存与重建后复读损坏及回滚；未知版本保留；临时文件/坏索引重开；删除中断/只读记录/旧请求重放/24实例并发；日志脱敏、轮转与快照保留负例；失效后的旧视觉拒绝、重入事件、100循环订阅释放、释放失败重试。

## 2026-11-14 审查修复

- `InspectBackupAsync` 现在同时检查当前文档版本：当前为未来版本或不可读时返回 `CanRestore=false`，避免 UI 先显示“可恢复”再在恢复时失败。
- `SaveSnapshotAsync`/`LoadSnapshotAsync`/`ListSnapshotsAsync` 保留 `StoreDataException` 的 `UNSUPPORTED_DATA_VERSION`，不再统一落成 `STORAGE_CORRUPT`/`SNAPSHOT_SAVE_FAILED`（Rebuild 原本已保留）。
- `InvalidateAsync` 在释放失败（`State=F`、窗口可能仍可见）后拒绝把状态改回 `N`。
- 生产构造增加校验：存在 WPF `Application` 时必须在它的 UI Dispatcher 构造，避免把调用派发到没有消息循环的 Dispatcher。
- 覆盖项沿用 `RULES_*` 错误码的原因写入代码注释：Contracts 没有覆盖专用错误码，新增属于 A-03 合同变更，不在本阶段擅自改公共契约。
- 新增/调整测试：混合快照版本返回 `DetectedVersion=-1` 且不可读；200 条历史删除后重建一致；释放失败后 Invalidate 不改回 N；当前文件为未来版本时备份 `CanRestore=false`。
- 复跑结果：Storage 81、Windows 92（+8 跳过）、Contracts 38、App 45、Planning 30，共 **286 通过 / 0 失败 / 8 跳过**；Release 0 警告 0 错误；`scripts/verify.ps1` PASS。

剩余集成：A-07设置界面、B-07诊断调用、A-10单实例/退出编排、A-11完整接线按后续阶段执行。审查角色B；没有代填成员审查结论，没有把实机待执行写成通过。

2026-11-17 委托审查修复。读写诊断遇到超限或无效段统一返回失败。中断后重试快照删除前复读仍存在的记录并核对 checksum，内容被替换时保留文件。回归仅使用独立临时目录。本轮修复涉及存储模块。D-06 的 125% 报告关联 81a7b5b，96 DPI 的报告未记录提交；已在上节按可核对事实说明四轮共用同一份 Zones 源码，并由组长于 2026-11-17 确认该记录可作为阶段依据，未回填缺失的提交号。
