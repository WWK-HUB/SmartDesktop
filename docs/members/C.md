# C 当前开发任务顺序

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前第1阶段：[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31)。组长通知后更新main，用start-phase.ps1 -Role C -Phase 1开`phase/01-c`并回复“分支已建好”；连续完成后交一个PR，使用脚本生成的PR说明。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第一阶段任务单](../phases/PHASE_01.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

| 顺序 / Issue | 阶段 | 审查人角色 |
|---|---|---|
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | 1 | A |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | 1 | A |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | 1 | A |
| [C-04 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 1 | A |
| [C-05 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | 2 | A |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 | A |

同角色本阶段依赖直接在本人分支按顺序完成；跨角色依赖只用此前合并代码。第一阶段A-03由A兼容新增接口，B/C/D仍用旧接口。提交前运行`scripts/verify.ps1`，写本角色交接，真实Windows证据与Mock分开。

后续专项测试/交付等已移到[暂缓清单](../tasks/DEFERRED.md)，不属于本轮开发，不自动开工。
