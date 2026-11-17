# B 当前开发任务顺序

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前第2阶段：[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29)。组长通知后更新main，用start-phase.ps1 -Role B -Phase 2开`phase/02-b`并回复“分支已建好”；连续完成后交一个PR，使用脚本生成的PR说明。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第三阶段任务单](../phases/PHASE_03.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

| 顺序 / Issue | 阶段 | 审查人角色 |
|---|---|---|
| [B-01 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | 1 | D |
| [B-02 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 1 | D |
| [B-03 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | 2 | D |
| [B-04 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | 2 | D |
| [B-05 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | 2 | D |
| [B-06 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 2 | D |
| [B-07 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 3 | D |

同角色本阶段依赖直接在本人分支按顺序完成；跨角色依赖只用此前合并代码。第1阶段A-03已合并，本阶段统一采用新增契约；接口仍按共同变更流程维护。提交前运行`scripts/verify.ps1`，写本角色交接，真实Windows证据与Mock分开。

后续专项测试/交付等已移到[暂缓清单](../tasks/DEFERRED.md)，不属于本轮开发，不自动开工。
