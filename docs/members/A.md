# A 个人任务顺序

当前第一阶段：[A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)。使用组长统一的main SHA，在phase/01-a内连续完成后交一个PR，无需逐卡等合并。
先读[第一阶段任务单](../phases/PHASE_01.md)、根/模块AGENTS、CONTRACTS和Issue正文；审查搭档为C。A-03公共契约另需B/C/D评审。
以下是全部个人工作顺序，**后续阶段未开启前不提前实施**。编号就是顺序，类别保留原CON/INT/QA/PKG/ACC/REL/AI含义，GitHub#数字不变。

| 顺序 / 任务 | 执行阶段 | 类别 | 审查 |
|---|---|---|---|
| [A-01 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | 1 独立模块与共同契约 | A | C |
| [A-02 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | 1 独立模块与共同契约 | A | C |
| [A-03 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 1 独立模块与共同契约 | CON | B,C,D |
| [A-04 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | 2 模板、执行恢复与持久化扩展 | A | C |
| [A-05 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | 2 模板、执行恢复与持久化扩展 | A | C |
| [A-06 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 2 模板、执行恢复与持久化扩展 | A | C |
| [A-07 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | 3 应用完善与Native闭环 | A | C |
| [A-08 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | 3 应用完善与Native闭环 | A | C |
| [A-09 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 3 应用完善与Native闭环 | INT | B,D |
| [A-10 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | 4 完整应用集成与核心回归 | A | C |
| [A-11 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | 4 完整应用集成与核心回归 | INT | B,D |
| [A-12 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | 4 完整应用集成与核心回归 | INT | B |
| [A-13 执行完整功能与键盘/DPI交互验收](https://github.com/WWK-HUB/SmartDesktop/issues/44) | 7 固定候选包的并行质量检查 | QA | C |
| [A-14 验收完整可用桌面整理产品后才允许课程交付](https://github.com/WWK-HUB/SmartDesktop/issues/49) | 11 完整产品验收 | ACC | B,C,D |
| [A-15 产品验收后整理课程报告与用户交付文档](https://github.com/WWK-HUB/SmartDesktop/issues/19) | 12 交付与课程文档 | REL | B |
| [A-16 完成源码、产物、文档与证据的最终移交](https://github.com/WWK-HUB/SmartDesktop/issues/51) | 14 最终移交 | REL | D |
| [A-17 可选：设计并实现AI授权、配置和提供方适配边界](https://github.com/WWK-HUB/SmartDesktop/issues/52) | 15 可选AI基础 | AI | B |

目录、依赖、产出和完成标准以每卡正文及phase-plan为准。公共Contracts/Mocks仅A-03由A兼容新增，其他人第一阶段使用旧边界。不得复制DTO或取同阶段他人未合并实现。
提交前运行scripts/verify.ps1，交接只写docs/handoffs/phase-阶段号-本角色.md。区分Mock、模块测试、真实Windows和候选包证据；G1/G2/G3及UAT不代签。
完整产品以A-14验收为准，后续交付/演示及可选AI按阶段安排。
