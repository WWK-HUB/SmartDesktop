# 第三阶段 A 角色交接（A-07 / A-08 / A-09）

- 分支：`phase/03-a`（起点 `9421ff8`，第 2 阶段合并后的 main）
- 任务卡：A-07 #22、A-08 #24、A-09 #16
- 审查：A-07/A-08 由 C 审；A-09 由 B、D 审
- 结论口径：**Mock 证据与界面自检已全绿；真实 Native 整理/恢复链尚未在隔离实机执行**（见“未完成项”）。本卡只证明基础闭环，不代表完整产品可交付。

## 本阶段做了什么

### A-07 设置、规则与人工修正的持久编辑

- `WorkspacePreferences` 现在同时承载设置草稿、用户规则与人工覆盖：
  - `PendingSettings` 是草稿，只有 `SaveSettingsAsync` 成功才提升为 `Settings`；`HasUnsavedSettings` 驱动“有未保存改动”。
  - `PersistenceLabel` 明确当前组合的落点（Mock 会话内存 / Native 本机用户目录），避免把临时修改当成已保存。
  - `AddOrUpdateRuleAsync` / `RemoveRuleAsync` / `SaveRulesAsync` + `ValidateRules`：校验 schema、数量（≤1000）、规则 ID 唯一、类别标识、匹配方式、模式长度 1–256、拒绝重复 (类别, 方式, 内容)。
  - `LoadAsync` 同时加载设置与规则；读取失败保留安全默认值并给出 `LoadWarning`，不覆盖磁盘上的坏数据。
- `DesktopWorkspace.Settings.cs`（新 partial）提供测试可驱动的属性和动作：`RuleRows`、`OverrideRows`、`RuleCategoryId`、`SelectedRuleMatchKind`、`RulePattern`、`RulePriority`、`RuleEnabled`、`ShowZonesWhenValid`、`SaveSettingsAsync`、`AddRuleAsync`、`UpdateRuleAsync`、`RemoveRuleAsync`、`RemoveOverrideAsync`、`ReloadPreferencesAsync`。
- 规则真正进入分类：`DesktopWorkspace.CurrentOptions` 用启用规则按优先级构造 `ClassificationOptions.UserRules`；契约里 `ClassificationRule(MatchExtension)` 只有扩展名开关，所以“精确名称 / 包含关键字”两种匹配都按字面包含处理——这是当前契约的已知限制，已在交接与界面提示中说明。
- 保存失败不伪装成功：`SettingsFeedback` 写明“设置未保存：CODE · 原因（界面继续显示上次已保存值）”，`Fail` 补齐 `SETTINGS_*` / `RULES_*` 的下一步文案；设置或规则变化只作废旧预览与旧分区，不触发扫描或后台整理。
- AI 仍默认关闭，本阶段没有启用入口；界面明示“AI 已关闭”。

### A-08 统一导航、焦点、失败恢复与诚实结果

- 新增 `WorkspacePage.Settings` 并同步七个页面的 `Title`/`PageHint`；设置页可从侧栏、错误页和 Alt+7 到达。
- `MainWindow` 增加了 `Start(...)` 的重入保护（`Workspace.IsBusy` 时忽略重复点击）、`SyncScroll`（换页回到顶部，失败信息不会被滚出视野）、`Window_PreviewKeyDown`（Alt+1..7 换页、F5 重新扫描，不可用目标直接跳过）。
- 错误页不再是单色文字：红底横幅 + Consolas 错误码 + “下一步”恢复建议 + 重新扫描/返回模板/查看历史/打开设置；`Fail()` 的恢复文案覆盖无效设置/规则、计划失效、保存失败、恢复冲突、未知写入与 Zones 不可用。
- 结果页新增真实计数与逐项差异：`MovedSummary = 实际移动 N 项 · 保留原位 N 项 · 未完成 N 项`；每行 `Change` 为 `移动 (c, r) → (c, r)` / `未移动` / `位置未知` / `未完成（状态）`，数字来自 `ExecutionResult.ItemResults`。
- 取消文案明确“未执行位置写入”，不宣称撤销已经发出的 Shell 操作；未知写入状态仍禁用新写入，只保留历史与隐藏分区。
- 最小窗口 1040×720 下确认/取消控件不被裁切；`MinHeight=720`、`SnapsToDevicePixels`、DPI 比例读取在自检中断言。

### A-09 生产适配器接入与可切换边界

- `IAppSession` / `AdapterMode` / `AppSessionFactory` 把组合根固定为一处：
  - 默认 `DemoSession`（Mock 桌面、内存快照、Mock 分区）；
  - `--native` 才启用 `NativeSession`：`JsonStore`（`--settings=<目录>` 或 `%LOCALAPPDATA%\SmartDesktop`）+ `WindowsShellAdapter` + `RuleBasedPlanner` + 真实 `WindowsZonesOverlay`（仍禁用，原因在界面与 `ZonesAvailability` 中写明）。
  - 旧 `--real` 不再静默回退 Mock：提示改用 `--native` 并以退出码 2 结束。
- 适配器身份进入界面：徽标、侧栏摘要、页脚（Mock：不读写真实桌面；Native：写入必须逐次确认、快照在本机数据目录）、窗口标题；Mock 故障注入面板在 Native 下隐藏。
- `NativeChain`（`--native-chain <报告路径>`）用与 UI 相同的 `DesktopWorkspace`/`AppCoordinator` 跑完整 P0 链：扫描 → 分类 → 模板 → 预览 → **未确认零写入** → 再次预览 → 确认整理 → 历史 → 恢复预览 → 确认恢复 → 预览 → **环境变化后过期零写入**；输出 JSON 报告。真实写入受 `SMARTDESKTOP_A09_ALLOW_REAL_WRITE=1` 门控，未设置时拒绝执行并退出 3。

## 证据与验证

| 项 | 结果 |
| --- | --- |
| `scripts/verify.ps1 -WpfSmoke` | PASS：0 警告 / 0 错误；Contracts 38、Planning 38、App 76、Windows 126（+13 Skip）、Storage 83；9 个 Mock DevHarness 场景通过 |
| WPF 界面自检（`--ui-self-test`） | 145 项通过，含设置页、规则增删校验、最小窗口、错误页横幅、Alt/F5 可达性、Mock 全链 |
| Mock P0 链（`artifacts/phase-03-a-ui/chain-mock.json`，git 忽略） | 12 步全部通过：scan、classify、templates、preview、refuse-without-approval、preview-again、confirm-arrange、history、restore-preview、confirm-restore、preview-before-stale、refuse-stale-plan（PLAN_STALE，写入 1→1） |
| 真实 Native 链 | **未执行**：需要独立测试账号交互登录（同 G2 的做法），并显式设置 `SMARTDESKTOP_A09_ALLOW_REAL_WRITE=1` |

复现命令：

```
# Mock 全链
dotnet run --project src/SmartDesktop.App -- --native-chain artifacts/a09-chain-mock.json

# 隔离实机全链（账号交互登录后）
$env:SMARTDESKTOP_A09_ALLOW_REAL_WRITE = "1"
dotnet run --project src/SmartDesktop.App -c Release -- --native --settings C:\Users\Public\a09-data --native-chain C:\Users\Public\a09-evidence\chain.json
```

## 未完成项（不得当作已通过）

1. **A-09 真实 P0 闭环证据**：尚未在隔离账号/VM 跑 `--native` 全链，因此“真实桌面移动 + 恢复 + 过期零写入”的实机记录为空。本 PR 只提供 Mock 链与自动化证据；实机执行前不得宣称真实闭环已验收。
2. **A-08 物理键盘与真实 DPI**：自检是离屏合成输入；100% / 125% DPI、真实 Tab 遍历、真实显示器缩放仍需人工（或 G3 同类）复验。
3. **规则匹配精度**：`ClassificationRule` 契约没有“精确名称”语义，目前 ExactName/Keyword 都按字面包含；如需区分，要按接口变更流程与 C 协商。
4. **人工 UAT 与审阅**：未做；本文件不代替 C/B/D 的审查意见。

## 审查建议

- A-07：重点看“草稿 vs 已保存”的语义、坏设置/写失败的回退文案，以及规则进入 `ClassificationOptions` 后是否仍满足“设置变化不触发整理”。
- A-08：重点看最小窗口与错误页可达性、`Change`/`MovedSummary` 是否只来自真实 `ExecutionResult`、取消/未知写入文案是否诚实。
- A-09：重点看组合根是否只有一处、Native 下 Mock 故障注入是否彻底隐藏、`--real` 不再静默回退、Zones 在 Native 下仍不可用且解释清楚；真实链证据按上表未完成处理。

## 合入与缺口结转（2026-11-17）

- PR #80 以 squash 合入 main：`743d115`；审查意见 WWK-HUB（COMMENTED，824ccfc）结论“代码检查通过”。
- 组长决定：先合入，**A-09 隔离实机的真实整理+恢复链缺口结转至第4阶段 A-11/A-12 之前补齐**；补齐前任何材料不得写“真实 P0 闭环已验收”。
- 结转项：真实 Native 全链证据、物理键盘与 100%/125% DPI 复验、规则“精确名称”语义（需接口变更流程）、人工 UAT。
