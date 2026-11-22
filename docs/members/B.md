# B 当前开发任务顺序

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

第四阶段无新增开发卡，按阶段任务单审查与协作。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第四阶段任务单](../phases/PHASE_04.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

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
