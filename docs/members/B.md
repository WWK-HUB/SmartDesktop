# B 个人任务顺序

当前第一阶段：[B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26)。使用组长统一的main SHA，在phase/01-b内连续完成后交一个PR，无需逐卡等合并。
先读[第一阶段任务单](../phases/PHASE_01.md)、根/模块AGENTS、CONTRACTS和Issue正文；审查搭档为D。A-03公共契约另需B/C/D评审。
以下是全部个人工作顺序，**后续阶段未开启前不提前实施**。编号就是顺序，类别保留原CON/INT/QA/PKG/ACC/REL/AI含义，GitHub#数字不变。

| 顺序 / 任务 | 执行阶段 | 类别 | 审查 |
|---|---|---|---|
| [B-01 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | 1 独立模块与共同契约 | B | D |
| [B-02 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 1 独立模块与共同契约 | B | D |
| [B-03 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | 2 模板、执行恢复与持久化扩展 | B | D |
| [B-04 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | 2 模板、执行恢复与持久化扩展 | B | D |
| [B-05 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | 2 模板、执行恢复与持久化扩展 | B | D |
| [B-06 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 2 模板、执行恢复与持久化扩展 | B | D |
| [B-07 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 3 应用完善与Native闭环 | B | D |
| [B-08 完成原生闭环 T01–T16/G1/G2 回归（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/17) | 4 完整应用集成与核心回归 | QA | D |
| [B-09 验证安装后重启与多会话连续使用的完整闭环](https://github.com/WWK-HUB/SmartDesktop/issues/40) | 5 重启和多会话闭环 | INT | D |
| [B-10 完成无开发环境的部署、卸载和更新回退验证](https://github.com/WWK-HUB/SmartDesktop/issues/42) | 7 固定候选包的并行质量检查 | PKG | C |
| [B-11 审计离线、隐私、文件边界与零写入阻断](https://github.com/WWK-HUB/SmartDesktop/issues/46) | 7 固定候选包的并行质量检查 | QA | C |

目录、依赖、产出和完成标准以每卡正文及phase-plan为准。公共Contracts/Mocks仅A-03由A兼容新增，其他人第一阶段使用旧边界。不得复制DTO或取同阶段他人未合并实现。
提交前运行scripts/verify.ps1，交接只写docs/handoffs/phase-阶段号-本角色.md。区分Mock、模块测试、真实Windows和候选包证据；G1/G2/G3及UAT不代签。
完整产品以A-14验收为准，后续交付/演示及可选AI按阶段安排。
