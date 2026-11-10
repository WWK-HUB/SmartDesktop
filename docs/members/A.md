# A 当前开发任务顺序

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前第2阶段：[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)。组长通知后更新main，用start-phase.ps1 -Role A -Phase 2开`phase/02-a`并回复“分支已建好”；连续完成后交一个PR，使用脚本生成的PR说明。

先读[组长开发流程](../team/LEADER_WORKFLOW.md)、[第二阶段任务单](../phases/PHASE_02.md)、根/模块AGENTS和CONTRACTS。以下只含当前4阶段开发卡，未开启阶段不可提前实施。

| 顺序 / Issue | 阶段 | 审查人角色 |
|---|---|---|
| [A-01 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | 1 | C |
| [A-02 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | 1 | C |
| [A-03 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 1 | B、C、D |
| [A-04 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | 2 | C |
| [A-05 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | 2 | C |
| [A-06 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 2 | C |
| [A-07 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | 3 | C |
| [A-08 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | 3 | C |
| [A-09 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 3 | B、D |
| [A-10 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | 4 | C |
| [A-11 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | 4 | B、D |
| [A-12 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | 4 | B |

同角色本阶段依赖直接在本人分支按顺序完成；跨角色依赖只用此前合并代码。第1阶段A-03已合并，本阶段统一采用新增契约；接口仍按共同变更流程维护。提交前运行`scripts/verify.ps1`，写本角色交接，真实Windows证据与Mock分开。

后续专项测试/交付等已移到[暂缓清单](../tasks/DEFERRED.md)，不属于本轮开发，不自动开工。
