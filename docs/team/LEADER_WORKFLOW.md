# 组长开发流程：第1～4阶段

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前只安排4个阶段、33张功能开发/集成Issue；当前开启第4阶段。专项测试、打包、验收、展示交付和可选AI暂缓，详见[暂缓清单](../tasks/DEFERRED.md)。每项开发的必要自检、PR审查和G1/G2/G3仍须真实完成，不能用Mock成功替代真实能力。

ABCD沿用现有分工，组长不默认等于A。箭头表示本人依次完成；一个人同阶段一个分支、一个PR，不逐卡等合并。“—”表示没有新增开发卡，可审查/支持。本表是计划，不表示功能已完成。

| 成员 | 第1阶段 | 第2阶段 | 第3阶段 | 第4阶段 |
|---|---|---|---|---|
| A | A-01～03 | A-04～06 | A-07～09 | A-10～12 |
| B | B-01 → B-02 | B-03～06 | B-07 | — |
| C | C-01～04 | C-05 → C-06 | — | — |
| D | D-01～03 | D-04～08 | — | — |
| Issue数量 | 12 | 14 | 4 | 3 |

## 每阶段统一操作（四步）

1. **组长通知开工**：更新本阶段安排，通知大家开始第几阶段、各自做哪些Issue。
2. **成员更新并建分支**：按下方命令更新main、创建本阶段角色分支，在群里回复“分支已建好”。组长确认本阶段所有开发成员都已建好分支后，才开始合并PR。
3. **开发并交一个PR**：在本人分支按顺序完成全部任务，自检并写交接；使用脚本生成的PR说明，补上实际修改和验证结果后提交。不用逐卡等合并。
4. **审查、合并、下一阶段**：指定成员审查，作者修复；组长在全部任务审查合并且main CI通过后核对阶段结果，再通知下一阶段。第4阶段完成后，本轮开发结束。

成员每阶段只需执行一次（将A和2换成本人角色及当前阶段）：

```powershell
git switch main
git pull --ff-only origin main
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-phase.ps1 -Role A -Phase 2
```

脚本自动记录代码起点，并生成`artifacts/phase-context/phase-02-a-pr.md`。提交PR时复制文件内容，补写结果即可，生成的基线行原样保留；不用查找或手填SHA。
工作区有未提交修改或分支已存在时，先保留原工作并让Agent/组长协助，不强行覆盖。迟到或重新开工时，先联系组长确认共同起点。
每阶段开始后不要从别人的本阶段分支取代码。先做完的人可以提交PR并接受审查；未确认全员建好分支前暂不合并。
组长仍可用`check-phase.ps1 -Phase 阶段号 -CheckRemote`核对合并/审查/CI；技术版本信息由脚本和Agent处理，不要求组员背诵Git术语。

## 第1阶段：独立模块与共同契约

| 成员 | 按顺序完成的Issue |
|---|---|
| A | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) |
| B | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) |
| C | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) |
| D | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) |

**独立开发边界：**A-03仅向后兼容新增公共API；B/C/D本阶段仍使用冻结旧接口，新API下阶段采用。A用既有Mock独立完成界面；B只读扫描/G1、D的Zones原型/G3分别在独立测试环境留证。

**审查：**C审A-01/A-02；B/C/D审A-03；D审B-01～02；A审C-01～04；B审D-01～03。

**完成后：**按上述四步完成审查、修复、合并和阶段核对，统一开启下一阶段。

## 第2阶段：模板、执行恢复与持久化扩展

| 成员 | 按顺序完成的Issue |
|---|---|
| A | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) |
| B | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) |
| C | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30) → [C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) |
| D | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) → [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) → [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) → [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) → [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) |

**独立开发边界：**全部跨角色依赖来自第1阶段。A-06完成UI/编排并区分Mock与已合并D-03真实视觉能力；C-05独立处理规则数据，不等待D-04。B-04用已合并D-02和独立入口验证恢复，不等A的正式界面。完整接线在A-09/A-11完成。

**审查：**按各Issue的reviewers审查，常规为C审A、D审B、A审C、B审D；接口受影响成员共同确认。

**完成后：**按上述四步完成审查、修复、合并和阶段核对，统一开启下一阶段。

## 第3阶段：应用完善与Native闭环

| 成员 | 按顺序完成的Issue |
|---|---|
| A | [A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22) → [A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24) → [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16) |
| B | [B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28) |
| C | —（审查/支持） |
| D | —（审查/支持） |

**独立开发边界：**A使用第2阶段已合并模块完成设置、页面与Native基础闭环；B-07独立完成Shell串行执行/超时解锁，不改Application，也不等下一阶段A-10单实例。

**审查：**C审A-07/A-08；B、D审A-09；D审B-07。

**完成后：**按上述四步完成审查、修复、合并和阶段核对，统一开启下一阶段。

## 第4阶段：完整应用集成与生产入口

| 成员 | 按顺序完成的Issue |
|---|---|
| A | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) |
| B | —（审查/支持） |
| C | —（审查/支持） |
| D | —（审查/支持） |

**独立开发边界：**A先消费已合并B-07/D-06完成A-10，再连续完成A-11与A-12。真实适配器明确接入，Mock仅作为显式开发模式；功能未实现不能用不可用返回当作支持环境的验收通过。

**审查：**C审A-10；B、D审A-11；B审A-12。

**完成后：**完成同样的审查与合并核对，保留本阶段交接记录。本轮33张开发卡结束；这不等于完整产品已通过测试、验收或可以交付。

## 为什么后两阶段任务变少

采用“本人依赖可在同阶段顺序完成，跨成员依赖必须在前阶段合并”的规则，将每张卡放到最早可独立实施的阶段。第1阶段已放12张，第2阶段放14张；A-07须等C-05/D-04，A-09须等B-03/B-04，B-07须等D-05，因此进入第3阶段；A-10须等B-07，因此A-10～12进入第4阶段。其余成员的当前开发卡已做完，不用额外测试卡填充。

校验脚本检查全部33卡的依赖、顺序和最早可执行阶段，防止可前移任务被无故留到后面。这是按现有任务粒度和已固定接口的排期，不承诺各人耗时相同，也不能消除环境/实现问题。

## 可直接发群的通知

> 当前开始第4阶段。A 更新 main 后运行 start-phase.ps1 -Role A -Phase 4，按 A-10 → A-11 → A-12 顺序提交一个 PR。B、C、D 按任务表审查。
