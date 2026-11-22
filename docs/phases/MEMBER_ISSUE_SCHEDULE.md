# 各阶段各成员 Issue 完成安排

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22 AI 基线修订：[ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)已明确用户自配 O/A 模型、名称/路径知情授权与按需整理，并同步 A-17/C-11/C-12 需求验收；本轮不修改四阶段派工或自动开启其他暂缓项。以下阶段安排不代表 AI 功能已实现。

**当前开启第四阶段，A 依次完成 A-10～A-12。第三阶段代码已合入；#28 的隔离实机和角色审查仍待补齐。2026-11-20 起成员因不可抗力退出，改为组长单维护者推进（见 ADR-0004），审查条件按已披露偏差登记，不由 Agent 代签。**
本表是任务安排，不是完成记录。完成情况以真实代码、Issue、PR、审查和验证证据为准。ABCD沿用现有分工，组长不默认等于A。

## 一眼查看本人顺序

| 成员 | 第1阶段（已完成） | 第2阶段（已完成） | 第3阶段（已合入） | 第4阶段（当前） |
|---|---|---|---|---|
| A | A-01 → A-02 → A-03 | A-04 → A-05 → A-06 | A-07 → A-08 → A-09 | A-10 → A-11 → A-12 |
| B | B-01 → B-02 | B-03 → B-04 → B-05 → B-06 | B-07 | —（审查/支持） |
| C | C-01 → C-02 → C-03 → C-04 | C-05 → C-06 | —（审查/支持） | —（审查/支持） |
| D | D-01 → D-02 → D-03 | D-04 → D-05 → D-06 → D-07 → D-08 | —（审查/支持） | —（审查/支持） |
| Issue数量 | 12 | 14 | 4 | 3 |

同一格按箭头连续做，一个人一个阶段分支、一个PR；不用等本人上一张Issue单独合并。“—”表示没有新的开发Issue，可按指定分工审查或协助定位问题，不自动认领他人模块或暂缓任务。

## 开工与完成规则（成员和Agent共同遵守）

1. **确定本轮任务**：读取已合并的[phase-plan.json](phase-plan.json)中currentPhase及roles内本人的全部ID。[task-cards.json](../tasks/task-cards.json)定义产出、依赖、reviewers和完成标准，[github-issues.json](../tasks/github-issues.json)映射GitHub数字。本表与[个人说明](../members/README.md)供阅读；只实施executionScope=development且属于当前角色/阶段的卡。
2. **更新并建分支**：组长通知开工后，更新main，再运行start-phase.ps1（只填Role和Phase），在群里回复“分支已建好”。本阶段所有开发成员建好分支前不合并PR。脚本自动记录共同起点，成员不用手填SHA；迟到/重开先联系组长。
3. **连续开发**：同角色本阶段依赖在本人分支按顺序完成；跨角色依赖来自此前已合并基线。不能借用同阶段他人的未合并实现。A-03新API在第2阶段才供其他角色采用。
4. **逐卡核对、合并提交**：每卡满足deliverables和acceptance，运行必要自检及scripts/verify.ps1。阶段交接统一写docs/handoffs/phase-NN-角色.md（NN两位数字、角色大写），按Issue分别列证据、限制和未完成项。复制脚本生成的artifacts/phase-context/phase-NN-小写角色-pr.md，补写真实结果作为PR说明；任务关联和基线行已自动填写。格式见[阶段PR模板](PR_TEMPLATE.md)。
5. **审查后再推进**：下表reviewers是角色，由真实他人审查最终提交；作者修复并复核。组长待本阶段全部PR审查合并、最终main CI通过且真实证据齐全后运行check-phase，再通过计划PR开启下一阶段。无开发卡的成员不交空PR。**成员不可抗力退出后**，组长可改用单维护者模式（`-MaintainerModeRecord`，见ADR-0004）：此时check-phase只输出DEVIATION，不产生审查通过结论；能由当天证据满足的条件记`met-by-single-maintainer`，做不到的（如「真实他人审查」「四人联调」）必须记`permanently-unmet`并保留原话，不能改写为通过。其余关卡一条不放宽。
6. **第4阶段结束**：记录开发基线，当前开发流程到此结束。专项测试、候选包、产品验收与交付另行安排，不能把开发卡完成称为产品可交付。

A-01等是个人实施顺序，#4等是GitHub关联编号，PR使用后者。当前范围包含33项不表示现在就能实施全部33项。
功能自检、联调和G1/G2/G3仍按各卡真实执行。手动关卡未跑应明确未验证，不能凭verify的Skip宣称功能通过实机验收。

## 第1阶段：独立模块与共同契约（12项）

实施分支：`phase/01-a`、`phase/01-b`、`phase/01-c`、`phase/01-d`。

| 成员 | 按表中顺序完成的Issue | 审查角色 |
|---|---|---|
| A | [A-01 · #4 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | C |
| A | [A-02 · #6 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | C |
| A | [A-03 · #20 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | B、C、D |
| B | [B-01 · #7 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | D |
| B | [B-02 · #26 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | D |
| C | [C-01 · #10 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | A |
| C | [C-02 · #11 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | A |
| C | [C-03 · #12 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | A |
| C | [C-04 · #31 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | A |
| D | [D-01 · #13 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | B |
| D | [D-02 · #14 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | B |
| D | [D-03 · #15 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | B |

独立开发边界：A-03仅兼容新增Contracts/Mock；B/C/D本阶段用旧API。A用现有Mock，B只读扫描，C纯计算，D以合成快照驱动Zones原型。写入目录按phase1WritePaths，共享工程/fixtures只读。

完成后按统一规则审查、修复、全部合并并检查main CI；通过后组长开启下一阶段。

## 第2阶段：模板、执行恢复与持久化扩展（14项）

实施分支：`phase/02-a`、`phase/02-b`、`phase/02-c`、`phase/02-d`。

| 成员 | 按表中顺序完成的Issue | 审查角色 |
|---|---|---|
| A | [A-04 · #5 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | C |
| A | [A-05 · #21 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | C |
| A | [A-06 · #23 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | C |
| B | [B-03 · #8 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | D |
| B | [B-04 · #9 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | D |
| B | [B-05 · #27 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | D |
| B | [B-06 · #29 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | D |
| C | [C-05 · #30 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | A |
| C | [C-06 · #32 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | A |
| D | [D-04 · #33 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | B |
| D | [D-05 · #34 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | B |
| D | [D-06 · #35 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | B |
| D | [D-07 · #36 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | B |
| D | [D-08 · #37 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | B |

独立开发边界：跨角色依赖均来自第1阶段。A-06完成UI/编排和已合并D-03视觉能力的衔接，不等同阶段B-03/D-06；C-05独立处理规则数据，不等D-04；B-04用已合并D-02及独立入口验证恢复，不等A正式页面。

完成后按统一规则审查、修复、全部合并并检查main CI；通过后组长开启下一阶段。

## 第3阶段：应用完善与Native闭环（4项）

实施分支：`phase/03-a`、`phase/03-b`。

| 成员 | 按表中顺序完成的Issue | 审查角色 |
|---|---|---|
| A | [A-07 · #22 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | C |
| A | [A-08 · #24 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | C |
| A | [A-09 · #16 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | B、D |
| B | [B-07 · #28 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | D |
| C | 无新增开发Issue，审查/支持 | — |
| D | 无新增开发Issue，审查/支持 | — |

独立开发边界：A完成设置、七页面和Native基础闭环，不使用B-07未合并代码。B-07完成Shell串行/超时/解锁，不改Application，不等第4阶段A-10。C/D按指定角色审查。

完成后按统一规则审查、修复、全部合并并检查main CI；通过后组长开启下一阶段。

## 第4阶段：完整应用集成与生产入口（3项）

实施分支：`phase/04-a`。

| 成员 | 按表中顺序完成的Issue | 审查角色 |
|---|---|---|
| A | [A-10 · #25 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | C |
| A | [A-11 · #38 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | B、D |
| A | [A-12 · #39 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | B |
| B | 无新增开发Issue，审查/支持 | — |
| C | 无新增开发Issue，审查/支持 | — |
| D | 无新增开发Issue，审查/支持 | — |

独立开发边界：A使用已合并B-07/D-06完成A-10，再连续完成A-11全功能接线与A-12生产入口。B/C/D参与审查，不额外开启测试卡。

完成后照常审查、修复、全部合并并检查main CI，结束本轮开发；不自动启动后续工作。

## 暂缓与资料冲突

- 当前开发编号止于A-12、B-07、C-06、D-08。B-08专项回归及后续任务见[暂缓清单](../tasks/DEFERRED.md)，无开工阶段。TEAM-01～03为独立准备事项，真实权限/环境仍须本人落实。
- [完整产品计划](../PLAN.md)、需求覆盖和历史准备报告保留最终目标，不能据此开启暂缓卡。GitHub默认全部Issues包含暂缓项；工作时用[当前开发筛选](https://github.com/WWK-HUB/SmartDesktop/issues?q=is%3Aissue%20is%3Aopen%20label%3Ascope%3Adevelopment)，再按当前阶段/本人角色定位。
- 计划JSON、本文、成员说明、Issue或组长通知不一致时，指出具体冲突，由组长核对最新已合并基线并同步。Agent不自行改阶段、扩大范围或依据旧聊天继续实施。
- 每卡已排在现有依赖下最早能独立完成的阶段；后两阶段较少源于模块接入的先后关系。技术问题/环境缺失仍须如实处理，排期不保证绝无阻塞。

## 维护依据

本表对应计划版本`2026-11-05-development-only.1`，由phase-plan.json、task-cards.json、github-issues.json核对而来，不是第二套任务源。
变更任务或currentPhase时，同一计划PR同步本文、组长流程、START_HERE、成员说明、Agent状态/提示词与GitHub标签；见[维护说明](../tasks/MAINTENANCE.md)。
