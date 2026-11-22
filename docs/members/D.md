# D 当前开发任务顺序

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

第四阶段无新增开发卡，按阶段任务单审查与协作。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第四阶段任务单](../phases/PHASE_04.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

| 顺序 / Issue | 阶段 | 审查人角色 |
|---|---|---|
| [D-01 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | 1 | B |
| [D-02 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | 1 | B |
| [D-03 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 1 | B |
| [D-04 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | 2 | B |
| [D-05 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | 2 | B |
| [D-06 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | 2 | B |
| [D-07 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | 2 | B |
| [D-08 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 2 | B |

同角色本阶段依赖直接在本人分支按顺序完成；跨角色依赖只用此前合并代码。第1阶段A-03已合并，本阶段统一采用新增契约；接口仍按共同变更流程维护。提交前运行`scripts/verify.ps1`，写本角色交接，真实Windows证据与Mock分开。

后续专项测试/交付等已移到[暂缓清单](../tasks/DEFERRED.md)，不属于本轮开发，不自动开工。
