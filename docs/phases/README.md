# 分阶段执行计划

组长可直接发送[完整通知流程表](../team/LEADER_WORKFLOW.md)，其中按每一阶段列出ABCD任务、审查步骤和最终展示/交付。本文保留完整排期及可选AI扩展索引。

当前第一阶段共12张任务：A连续3张，B连续2张，C连续4张，D连续3张。每人在同一角色阶段分支内依次完成，不必等自己的上一张卡单独合并。

ABCD沿用组长现有分工。个人编号就是实际执行顺序；GitHub的#数字和URL保持不变。旧号只供[迁移对照](../tasks/renumbering.json)，开发以新号为准。
阶段是开工顺序；P0/P1和M0～M7是产品分类。当前只做第一阶段。

| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 3 |
| B | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 2 |
| C | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 4 |
| D | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 3 |

操作见[第一阶段任务单](PHASE_01.md)。GitHub筛选`stage:current`或`phase:01`。

## 每阶段流程

1. 组长公布一个已合并main的40位SHA，所有人从同一SHA建立`phase/阶段号-角色`分支。
2. 按本阶段个人顺序连续完成多卡，只用此前合并边界和本角色代码，不依赖同阶段别人的未合并实现。
3. 每人交一个阶段PR，每个Issue写一行`Closes #数字`。A↔C、B↔D审查最终提交；公共契约另需B/C/D评审。
4. 全部任务真实完成、PR审查合并、最终main CI通过后，组长核对证据并运行`check-phase.ps1 -Phase 阶段 -CheckRemote`。
5. 在计划PR中修改currentPhase及START_HERE/成员说明的当前阶段提示，同步标签；计划合并后公布下一阶段新SHA。上一阶段没过，不提前开发下一阶段。

早完成的人可审查、补测试和交接。后期有真实先后关系，未安排实施的角色负责审查/支持。

## 全部阶段

| 阶段 | A | B | C | D |
|---|---|---|---|---|
| 1 独立模块与共同契约 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) |
| 2 模板、执行恢复与持久化扩展 | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30) → [C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) → [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) → [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) → [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) → [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) |
| 3 应用完善与Native闭环 | [A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22) → [A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24) → [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16) | [B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 审查/支持 | 审查/支持 |
| 4 完整应用集成与核心回归 | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17) | 审查/支持 | 审查/支持 |
| 5 重启和多会话闭环 | 审查/支持 | [B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40) | 审查/支持 | 审查/支持 |
| 6 首个完整候选包 | 审查/支持 | 审查/支持 | 审查/支持 | [D-09](https://github.com/WWK-HUB/SmartDesktop/issues/41) |
| 7 固定候选包的并行质量检查 | [A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) | [B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42) → [B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46) | [C-07](https://github.com/WWK-HUB/SmartDesktop/issues/45) | [D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47) |
| 8 真人可用性走查 | 审查/支持 | 审查/支持 | [C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18) | 审查/支持 |
| 9 缺陷闭环与统一复测 | 审查/支持 | 审查/支持 | [C-09](https://github.com/WWK-HUB/SmartDesktop/issues/48) | 审查/支持 |
| 10 固化最终产物 | 审查/支持 | 审查/支持 | 审查/支持 | [D-11](https://github.com/WWK-HUB/SmartDesktop/issues/43) |
| 11 完整产品验收 | [A-14](https://github.com/WWK-HUB/SmartDesktop/issues/49) | 审查/支持 | 审查/支持 | 审查/支持 |
| 12 交付与课程文档 | [A-15](https://github.com/WWK-HUB/SmartDesktop/issues/19) | 审查/支持 | 审查/支持 | 审查/支持 |
| 13 演示答辩 | 审查/支持 | 审查/支持 | [C-10](https://github.com/WWK-HUB/SmartDesktop/issues/50) | 审查/支持 |
| 14 最终移交 | [A-16](https://github.com/WWK-HUB/SmartDesktop/issues/51) | 审查/支持 | 审查/支持 | 审查/支持 |
| 15（可选） 可选AI基础 | [A-17](https://github.com/WWK-HUB/SmartDesktop/issues/52) | 审查/支持 | 审查/支持 | 审查/支持 |
| 16（可选） 可选AI分类与自然语言 | 审查/支持 | 审查/支持 | [C-11](https://github.com/WWK-HUB/SmartDesktop/issues/53) → [C-12](https://github.com/WWK-HUB/SmartDesktop/issues/54) | 审查/支持 |

前4阶段完成主要开发与集成。第7阶段使用第6阶段同一个候选包，各自提交真实测试报告，失败登记到C-09；关闭测试执行卡不代表产品合格。
第9阶段由C协调按缺陷归属开修复批次，各人可独立修复的Bug先并行，全部审查合并再统一复测；发现新前置先拆批次，不把等待隐藏在卡内。
第11阶段A-14才是完整P0+P1产品验收；第12～14阶段交付/演示；第15～16阶段P2可选。

## 检查能力

validate-phase-plan检查51项执行任务完整安排、个人连续编号、依赖阶段与同角色顺序、第一阶段目录不重叠。
check-phase默认预览；-CheckRemote核对同一基线、任务关闭、角色PR合并、最终提交的真人Approve与main CI。它不修改状态，也不能代替真实G1/G2/G3、UAT、合同兼容性或人工审查。
该计划消除对他人未合并实现的等待；技术问题、环境验证失败和缺陷仍须真实解决，不能假报通过。
