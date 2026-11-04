# D 个人任务顺序

当前第一阶段：[D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)。使用组长统一的main SHA，在phase/01-d内连续完成后交一个PR，无需逐卡等合并。
先读[第一阶段任务单](../phases/PHASE_01.md)、根/模块AGENTS、CONTRACTS和Issue正文；审查搭档为B。A-03公共契约另需B/C/D评审。
以下是全部个人工作顺序，**后续阶段未开启前不提前实施**。编号就是顺序，类别保留原CON/INT/QA/PKG/ACC/REL/AI含义，GitHub#数字不变。

| 顺序 / 任务 | 执行阶段 | 类别 | 审查 |
|---|---|---|---|
| [D-01 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | 1 独立模块与共同契约 | D | B |
| [D-02 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | 1 独立模块与共同契约 | D | B |
| [D-03 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 1 独立模块与共同契约 | D | B |
| [D-04 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | 2 模板、执行恢复与持久化扩展 | D | B |
| [D-05 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | 2 模板、执行恢复与持久化扩展 | D | B |
| [D-06 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | 2 模板、执行恢复与持久化扩展 | D | B |
| [D-07 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | 2 模板、执行恢复与持久化扩展 | D | B |
| [D-08 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 2 模板、执行恢复与持久化扩展 | D | B |
| [D-09 制作 Windows x64 自包含产品候选包](https://github.com/WWK-HUB/SmartDesktop/issues/41) | 6 首个完整候选包 | PKG | B |
| [D-10 完成长时间运行、资源释放和故障恢复验证](https://github.com/WWK-HUB/SmartDesktop/issues/47) | 7 固定候选包的并行质量检查 | QA | B |
| [D-11 固化与测试证据一致的最终候选产物](https://github.com/WWK-HUB/SmartDesktop/issues/43) | 10 固化最终产物 | PKG | C |

目录、依赖、产出和完成标准以每卡正文及phase-plan为准。公共Contracts/Mocks仅A-03由A兼容新增，其他人第一阶段使用旧边界。不得复制DTO或取同阶段他人未合并实现。
提交前运行scripts/verify.ps1，交接只写docs/handoffs/phase-阶段号-本角色.md。区分Mock、模块测试、真实Windows和候选包证据；G1/G2/G3及UAT不代签。
完整产品以A-14验收为准，后续交付/演示及可选AI按阶段安排。
