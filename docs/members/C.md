# C 个人任务顺序

当前第一阶段：[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31)。使用组长统一的main SHA，在phase/01-c内连续完成后交一个PR，无需逐卡等合并。
先读[第一阶段任务单](../phases/PHASE_01.md)、根/模块AGENTS、CONTRACTS和Issue正文；审查搭档为A。A-03公共契约另需B/C/D评审。
以下是全部个人工作顺序，**后续阶段未开启前不提前实施**。编号就是顺序，类别保留原CON/INT/QA/PKG/ACC/REL/AI含义，GitHub#数字不变。

| 顺序 / 任务 | 执行阶段 | 类别 | 审查 |
|---|---|---|---|
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | 1 独立模块与共同契约 | C | A |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | 1 独立模块与共同契约 | C | A |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | 1 独立模块与共同契约 | C | A |
| [C-04 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 1 独立模块与共同契约 | C | A |
| [C-05 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | 2 模板、执行恢复与持久化扩展 | C | A |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 模板、执行恢复与持久化扩展 | C | A |
| [C-07 实测扫描、规划和资源性能并登记缺陷](https://github.com/WWK-HUB/SmartDesktop/issues/45) | 7 固定候选包的并行质量检查 | QA | B |
| [C-08 在完整候选包上组织真实 3–5 人可用性走查](https://github.com/WWK-HUB/SmartDesktop/issues/18) | 8 真人可用性走查 | QA | B |
| [C-09 关闭产品阻断缺陷并完成修复回归](https://github.com/WWK-HUB/SmartDesktop/issues/48) | 9 缺陷闭环与统一复测 | QA | A |
| [C-10 在已验收产品上制作演示与答辩材料](https://github.com/WWK-HUB/SmartDesktop/issues/50) | 13 演示答辩 | REL | A |
| [C-11 可选：实现结构化AI分类建议与离线降级](https://github.com/WWK-HUB/SmartDesktop/issues/53) | 16 可选AI分类与自然语言 | AI | B |
| [C-12 可选：自然语言转布局参数并进入普通预览确认链](https://github.com/WWK-HUB/SmartDesktop/issues/54) | 16 可选AI分类与自然语言 | AI | B |

目录、依赖、产出和完成标准以每卡正文及phase-plan为准。公共Contracts/Mocks仅A-03由A兼容新增，其他人第一阶段使用旧边界。不得复制DTO或取同阶段他人未合并实现。
提交前运行scripts/verify.ps1，交接只写docs/handoffs/phase-阶段号-本角色.md。区分Mock、模块测试、真实Windows和候选包证据；G1/G2/G3及UAT不代签。
完整产品以A-14验收为准，后续交付/演示及可选AI按阶段安排。
