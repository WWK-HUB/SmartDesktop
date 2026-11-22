# C 当前开发任务顺序

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

第四阶段无新增开发卡，按阶段任务单审查与协作。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第四阶段任务单](../phases/PHASE_04.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

| 顺序 / Issue | 阶段 | 审查人角色 |
|---|---|---|
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | 1 | A |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | 1 | A |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | 1 | A |
| [C-04 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 1 | A |
| [C-05 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | 2 | A |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 | A |

同角色本阶段依赖直接在本人分支按顺序完成；跨角色依赖只用此前合并代码。第1阶段A-03已合并，本阶段统一采用新增契约；接口仍按共同变更流程维护。提交前运行`scripts/verify.ps1`，写本角色交接，真实Windows证据与Mock分开。

后续专项测试/交付等已移到[暂缓清单](../tasks/DEFERRED.md)，不属于本轮开发，不自动开工。
