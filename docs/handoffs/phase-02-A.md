# 第2阶段角色A交接：A-04 / A-05 / A-06

日期：2026-11-11。状态：实现与本机自动化自检完成，待C审查；不是阶段合并或产品验收结论。全部桌面数据与分区视觉均为合成Mock，未读写真实桌面。

- 角色/分支：A / `phase/02-a`。
- 阶段共同起点：`e3cbc84d282080968a7cb7c94c2ffa3bd2d5fe7f`（`scripts/start-phase.ps1 -Role A -Phase 2 -Offline` 记录于本机`artifacts/phase-context/phase-02-a.json`）。
- 本轮实现提交：`5c848bb`（`feat(app): complete phase-2 A-04/A-05/A-06 data flow and UI`）。
- Issue：[A-04 #5](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[A-05 #21](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-06 #23](https://github.com/WWK-HUB/SmartDesktop/issues/23)；审查人C。
- 只修改`src/SmartDesktop.App/`、`src/SmartDesktop.Application/`、`tests/SmartDesktop.App.Tests/`与本文档；未改共享Contracts DTO/接口、Mocks夹具、sln/CI/scripts或其他成员目录。
- 合同保持`2.0-predev.1`/schema2与新增`2.0-predev.1+preferences.1`/schema1不变；未新增或修改公共合同。

## A-04：人工分类、模板与计划失效数据流

`DesktopWorkspace`新增分类编辑行：选中图标行→选类别→“应用人工分类”。覆盖经`WorkspacePreferences`（`IUserRuleStore`，内存Mock）保存为`ManualCategoryOverride`，再用`PreferenceGuard.Resolve`按持久身份解析为`CategoryAssignment`（`Source=Manual`，理由“经唯一持久身份与类型复核的人工覆盖。”），最后作为overrides传给`IPlanner.ClassifyAsync`/`CreatePlanAsync`。

- `AppCoordinator`新增`ClassifyAsync(overrides, options)`与`PreviewAsync(template, overrides, options)`重载；无参旧路径行为不变。
- 人工分类、模板切换、区域/类别顺序/锁定、模式切换都调用`InvalidateInputsAsync(ZoneInvalidationReason)`：清空`Plan`/`LastAttemptedPlan`/恢复预览，隐藏并作废旧分区，必须重新生成预览再确认。
- 手工编辑写0次Shell调用；被拒绝的覆盖（身份不唯一/类型不符）在界面“人工分类复核”处逐条显示`RESTORE_IDENTITY_MISMATCH`。
- 未知项（`Unclassified`）由C的规划器保持原位，不在界面上被强行归类。

## A-05：模板、类别区域与图标锁定界面

`TemplateDraft`（Application）承载可编辑模板：名称、模式、类别顺序、每类别一个矩形、锁定持久键。`DesktopWorkspace`提供：

- 模板下拉（预设Native/Zones与已保存模板合并）、“新建模板草稿”“保存模板”“重新读取模板”；保存走`ITemplateStore`，不手改JSON。
- 区域编辑：类别 + 列/行/宽/高输入，“保存区域”“移除区域”；区域表显示矩形`(列, 行) 宽×高`、格数与冲突；越界/重叠/每类多区域等错误即时列出。
- 类别顺序上移/下移；锁定列表（名称、持久标识、锁定状态、可移动性）+“锁定/解锁所选图标”。
- 容量行按类别比较“需N格/区域M格”，不足时明确标红文字`容量不足：类别 X 需 N 格，区域 M 格`；规划器仍会二次校验并阻断。
- 锁定项不移动；锁定项不在自身类别区域时规划器阻断（`PlanBlocked`，含“区域外”说明），界面可读、可纠正。
- 预览前先本地校验草稿（`ExtensionErrors.INVALID_DATA`），错误时留在模板页；通过后调用C的真实`RuleBasedPlanner`生成方案。
- 演示组合根改用C已合并的`RuleBasedPlanner`（App自己的组合，不改Mocks）。

## A-06：Native/Zones 双模式与纯视觉显隐

`AppCoordinator`注入可选`IZonesStateProvider`（演示用D合并的`MockTrackedZones`，同时实现`IZonesOverlay`），并区分两条路径：

- 新布局的Zones重排：仍需预览→确认→真实坐标写入；仅在执行`Ok`且回读坐标完全一致后才显示分区并缓存`(plan, execution)`。
- 纯视觉显隐：`ShowZonesAsync`先重扫当前桌面，用`EffectiveZonesGuard.Validate`复核缓存方案与执行结果；不一致则`VisualState=F`并隐藏，绝不重画旧分区。成功/失败/隐藏全过程0次Shell写入。
- 扫描（环境变化）、分类/模板/锁定/模式编辑、恢复预览都会作废旧分区；执行非`Ok`时按`ExecutionIncomplete`作废。分区视觉失败只改`VisualState=F`，不覆盖已完成的逐项执行报告。
- N/P/Z/F在页脚与结果页显示；`Z`文案明确“Mock 模拟，非真实能力”。
- 模式切换：Zones不可用时（`ZonesAvailability.RealUnavailable`）入口禁用并给出“待G3”说明；可用时保存`PreferredMode`、作废旧预览，提示“必须重新生成预览并逐次确认”。
- 真实视觉能力仍只由D-03 + 独立G3证据判定；本阶段Mock Z不作为兼容性证据。

## 验证命令与证据

环境：Windows本机，.NET SDK `10.0.301`，Release构建，全部为合成Mock数据。

| 检查 | 实际结果 | 本机证据（artifacts忽略，不提交个人机器TRX或截图） |
|---|---|---|
| `scripts/verify.ps1 -WpfSmoke` | 构建0警告/0错误；261项中253通过、8项真实Windows关卡明确Skip；9个DevHarness场景通过；WPF smoke与`git diff --check`通过 | `artifacts/TestResults/20261111-043818-387/` |
| 各测试程序集 | Contracts 38、Planning 30、Storage 46、Windows 77(+8 Skip)、App 62，全通过 | 同上 |
| `dotnet run --project src/SmartDesktop.App -c Release --no-build -- --ui-self-test` | 112条WPF控件/流程断言通过，binding error为0 | `artifacts/phase-01-a-ui/report.json`（沿用该目录） |
| 新增A-04/05/06界面断言 | 人工分类保持Manual来源且0写入、编辑即作废预览、自定义模板保存/重载/出预览、切模式需新预览、Zones成功显示、纯视觉隐藏与重显0写入 | 同上report.json的checks |
| 真实Windows关卡 | G1/G2/G3与B02环境关卡在本机明确Skip，未伪造 | TRX中的Skip记录 |

`tests/SmartDesktop.App.Tests/PhaseTwoWorkspaceTests.cs`新增17项：人工分类Manual流、编辑后确认被拒且0写入、模板切换作废、未知项原位、自定义模板建/存/读/用、重叠阻断、越界可读、锁定不动、锁定区外阻断、容量不足、Zones不可用禁用切换、切模式需新预览、显隐0写入与重显、环境变化拒绝旧分区、视觉失败保留执行结果、Native→Zones→Native、恢复预览作废分区。

## 未完成与限制

- 真实Shell写入、真实Zones覆盖层、G1/G2/G3、真实JSON落盘/迁移、物理键盘、多DPI与人工UAT均未验证；A-06只完成UI/编排与D已合并视觉能力的衔接。
- 演示仍只有8个合成图标；未知项路径仅由测试内手工快照覆盖，未扩展共享Mocks夹具。
- 分区视觉在演示中由`MockTrackedZones`承担，因此Z状态不代表真实兼容性；真实入口在Zones不可用时禁用。
- 已推送`phase/02-a`并创建[阶段PR #71](https://github.com/WWK-HUB/SmartDesktop/pull/71)（base `main`，含三条`Closes`）；CI结果以该PR最终提交的Checks为准，本机结果不代填为远端通过。
- 下一步：C审查A-04/05/06；B/D无需为本阶段改动；A-07及之后不在本轮范围。
2026-11-17 委托审查修复。切换或重载模板立即作废预览与分区，模板选择遵守 Zones 可用性。重显复核快照版本与执行报告，遇到重扫失败或适配器失效时隐藏并清除旧状态。矩形边界使用长整型，锁定异常提示省略持久键。新增纯视觉切换回归。

应用测试继续使用既有项目引用与 IPlanner 测试替身，WPF 自检通过已合并的真实规划器覆盖入口。
