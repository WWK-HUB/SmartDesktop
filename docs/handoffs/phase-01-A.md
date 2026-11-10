# 第1阶段角色A交接：A-01 / A-02 / A-03

日期：2026-11-05。状态：实现与本机自动化自检完成，待真实他人审查；不是阶段合并或产品验收结论。

远端状态更新：用户在GitHub网页从main建立`phase/01-a`后，普通快进推送成功，
已创建[阶段PR #58](https://github.com/WWK-HUB/SmartDesktop/pull/58)。创建时的head为`118c4c1`；
后续提交仅更新本交接的恢复记录。CI结果以PR最终提交的Checks为准，不把本机结果代填为远端通过。

- 角色/分支：A / `phase/01-a`。
- 阶段共同起点：`ba09c4c40f32a7958d8ff43850232e52012c2f92`（当时最新origin/main，脚本记录于本机`artifacts/phase-context/phase-01-a.json`）。
- 实现/验证提交：`78f8e0f4e951ff9ba1fb54bfba8325b61983a968`；此后的提交仅补充交接中的远端阻塞记录。
- 提交前检查全部差异，仅包含A的允许路径；最终工作树干净。
- Issue：[A-01 #4](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-02 #6](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[A-03 #20](https://github.com/WWK-HUB/SmartDesktop/issues/20)。
- 旧合同：`2.0-predev.1` / schema2保持不变；新增可选合同：`2.0-predev.1+preferences.1` / 独立schema1。
- 未使用B/C/D本阶段未合并实现；未修改共享fixtures、工程/锁文件、CI、脚本或其他成员目录。

## A-01：扫描、分类展示、模式与预览

`MainWindow.xaml`将起始表格脚手架完善为扫描、分类、模板、预览、结果、历史、异常七页面。
`DesktopWorkspace`在Application中提供可单测的展示状态，WPF只负责绑定、真实确认对话框、导航焦点与图示。
`DemoSession`仍只组合当前已合并的MockShellAdapter/MockPlanner/MockStore/MockZones。

- 扫描显示8个合成项目、当前格点与只读范围；分类来源、理由与myweb锁定可见。
- 模板仅为现有演示模板的Native/Zones两种模式；人工编辑、自定义模板、设置与真实适配器未提前实现。
- 预览提供逻辑格点示意、逐项源/目标位置、拟移动数量（原始夹具为7项）、警告与阻断原因。
- 确认/取消位于固定操作区，1040×760最小窗口下不需滚动找到确认；长表格可滚动。
- 有加载提示、重复操作禁用、禁用原因、访问键与可见焦点；离开预览、取消预览或拒绝确认都使旧计划失效。
- 计划阻断与取消均零位置写入。图示坐标不发送给Shell；Mock标识始终可见。

## A-02：结果、历史、恢复与安全编排

显示aggregate与逐项`ok/partial/failed/blocked/unknown`、目标/实际格点、错误码、traceId及独立N/P/Z/F视觉状态。
历史列出保存时间、类型、可用性/原因与记录ID；必须先选择可用记录、预览身份匹配，再明确确认恢复。

- 保留写前重扫、计划摘要、一次确认、先备份后写入、恢复前另存preRestore、未知结果会话阻断。
- 补充备份RecordId、SavedAtUtc、schema、kind与重算checksum核验，引用非空不能冒充有效备份。
- 扫描失败清除旧Source/分类；失败新预览不保留旧可执行计划。
- 写调用已下发后抛异常（含取消异常）按结果未知处理；不给重试或会话解锁入口。
- 视觉验证/显示抛错仍保留已完成的坐标报告并请求隐藏。视觉失败不显示成图标失败或回滚成功。
- 未知状态仍可查看历史与隐藏模拟视觉层，但不可扫描/新预览/确认恢复；隐藏不解锁写入。

## A-03：可选合同扩展

定义与说明见`docs/CONTRACTS.md`新增章节及`docs/decisions/ADR-0003-additive-preferences-and-visual-state.md`。

- 新增设置、规则、人工覆盖、显式删除、诊断、版本维护、有效分区状态的DTO与独立接口。
- 共享验证明确坏数据/未知版本失败、持久身份唯一匹配、删除确认与checksum、诊断白名单、视觉状态复核。
- MockPreferences/MockDiagnosticLog/MockTrackedZones/MockDataMaintenance均仅内存；MockStore增加可选删除接口，旧方法不变。
- 合同测试包含接口工厂可替换的PreferenceStoreContractTests。当前只运行Mock；D需用自己的生产实现和独立临时根目录运行，并补磁盘/重启/故障证据。
- 当前页面不消费新增API。B/C/D第1阶段仍使用冻结旧边界，下一阶段再采用。
- 没有实际旧版本迁移表，Mock拒绝非平凡迁移；不能把内存重新枚举称为磁盘修复。

## 验证命令与证据

环境：Windows本机，.NET SDK `10.0.301`，Release构建，所有桌面操作均为合成Mock。

| 检查 | 实际结果 | 本机证据（artifacts忽略，不提交个人机器TRX或截图） |
|---|---|---|
| `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1 -WpfSmoke` | 构建0警告/0错误；84测试通过，3个真实Windows关卡明确Skip；9个DevHarness场景通过；WPF smoke与diff检查通过 | `artifacts/phase-01-a-verify.log`及日志中对应`artifacts/TestResults/`目录 |
| `dotnet run --project src/SmartDesktop.App -c Release --no-build --no-restore -- --ui-self-test` | 84条WPF控件/流程断言通过，binding error为0 | `artifacts/phase-01-a-ui/report.json` |
| WPF七页面与窗口尺寸检查 | 1220×900、1040×760离屏渲染；固定确认区可见；合成焦点遍历到下一主操作 | `artifacts/phase-01-a-ui/01-home.png`～`09-unknown.png`，另有`04-preview-minimum.png` |
| 原合同兼容检查 | 旧Models/Interfaces/ContractJson/ErrorCodes/PlanGuard、黄金fixtures未修改；原黄金摘要测试通过 | Git差异与Contracts.Tests |
| Impeccable静态检查 | 对两份XAML输出`[]`；此工具不替代WPF或可访问性验收 | 本机工具输出 |

App.Tests的44项覆盖T07～T10、单次确认、并发、取消、保存/复读失败、过期、恢复、历史损坏、五种执行状态、未知异常与视觉/历史读取异常。
Contracts.Tests的35项覆盖旧黄金合同及新增合同正负例；其余5项为原Planning/Storage/Windows seam测试。
WPF自检调用实际绑定及路由按钮事件，确认在专用Mock自检模式中注入；并未自动点击用户确认或操作真实桌面。
使用正常启动时，确认对话框默认选择取消，必须由真实用户确认。

## 审查、限制与下一步

- A-01/A-02请C审查最终提交；A-03请B/C/D审查接口、样例与ADR。真实审查人账号/意见尚未提供，不代填。
- A/B/C/D真人契约确认、各自验机尚待本人记录；本机WPF自检不能替代TEAM-01/03。
- G1/G2/G3、真实Shell/Zones、真实JSON落盘/日志/迁移、物理键盘及不同系统DPI、人工UAT未验证。
- 没有构建候选包、安装/发布、改系统设置、重启Explorer或移动/删除真实桌面文件。
- 历史故障（现已恢复推送）：`git push -u origin phase/01-a`两次曾被GitHub服务端以`fatal error in commit_refs`拒绝；
  GitHub连接器从实现SHA或main创建同名分支也均返回HTTP422 `Reference update failed`。
  当时只读核对：远端仅main，账号有push/admin权限，未发现同名分支；未修改仓库设置、权限、分支规则或改用不符合阶段约定的分支名。
- 本次用户网页建分支后，Git快进更新`ba09c4c..118c4c1`已成功；PR #58已建立。尚未证明此前所有API创建路径恢复，也未确认GitHub内部根因。
- 远端CI由推送/PR触发，等待最终提交的实际结果；本机verify/WPF结果如上。不得将本机通过冒充PR CI或他人审查。
- 本机保留`artifacts/phase-context/phase-01-a-pr.md`完整PR说明，另生成`artifacts/phase-01-a.bundle`与`artifacts/phase-01-a-patches/`源码补丁供复核。
- PR #58已保留生成说明中的Phase-Base与三条Closes。下一步由C审查A-01/A-02、B/C/D审查A-03及成员本人确认契约。
  本轮没有其他成员建分支证据或真实审查；不合并、不手动关闭Issue、不推进第2阶段。
- 组长在四角色PR审查合并且最终main CI通过、实际证据齐全后，才按既有流程推进。

复现页面：运行`scripts/start-demo.ps1`。先扫描→查看分类→模式与模板→预览→取消/确认→历史→选择记录→预览恢复→确认。
左下角开发场景可选保存失败、预览后桌面变化、部分成功、未知、视觉失败、计划阻断、执行失败/阻断；未知后本会话保持锁定。
后续Agent先查看本PR最终代码与审查意见；不要以本记录自动开启A-04或更改其他角色模块。

## 2026-11-10 授权 Agent 审查与修复

组长在本次会话明确授权Codex审查和修复全部PR。本节不是C/B/D成员本人签署。

- A-02修复异步HideZones完成后、实际Shell写入派发前未再次检查取消的窗口；取消在此处到达时返回CANCELLED、写入0、旧预览废弃，未冒充写后取消。
- A-03有效视觉状态新增检查网格origin、正间距和正行列；没有修改旧DTO/接口/枚举/schema/黄金摘要，也未接入B/C/D实现。
- 回归：App.Tests 45通过；Contracts.Tests 38通过；均为合成数据，0失败/跳过。
- 最终scripts/verify.ps1 -WpfSmoke及WPF控件/流程自检结果见PR审查记录与本机artifacts。真人键盘、多DPI与G1/G2/G3仍不由本轮自动检查证明。
