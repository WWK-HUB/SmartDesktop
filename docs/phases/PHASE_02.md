# 第二阶段任务单

成员与Agent开工先看[各阶段各成员Issue完成安排](MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

历史阶段：第2阶段14项已合并，当前请读[第三阶段任务单](PHASE_03.md)。以下保留第2阶段任务与操作说明，不再开工。

当前第二阶段共14张任务：A连续3张，B连续4张，C连续2张，D连续5张。每人在同一角色阶段分支内依次完成，不必等自己的上一张卡单独合并。


| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 3 |
| B | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 4 |
| C | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30) → [C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 |
| D | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) → [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) → [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) → [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) → [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 5 |

## 各自完成什么

- A：A-04人工分类、模板与计划失效的数据流接通 → A-05自定义模板、类别区域与图标锁定界面 → A-06 Native/Zones双模式与纯视觉显隐流程。
- B：B-03单图标执行、回读与串行超时控制 → B-04严格身份匹配的恢复预览与恢复 → B-05批量执行、坐标边界与逐项失败报告 → B-06跨应用会话恢复与身份/环境边界验证。
- C：C-05用户规则与人工覆盖的跨会话语义 → C-06布局差异、移动数量与阻断原因的准确输出。
- D：D-04设置/用户规则/人工覆盖持久化 → D-05本地诊断日志、traceId关联与脱敏轮转 → D-06真实Zones的长期生命周期与环境变化降级 → D-07历史快照的显式删除、保留与磁盘异常处理 → D-08数据版本升级、备份恢复与索引重建。

## 并行边界

跨角色依赖均来自第1阶段且已全部合并。A-06完成UI/编排与已合并D-03视觉能力的衔接，不等同阶段B-03/D-06；C-05独立处理规则数据，不等D-04；B-04用已合并D-02及独立入口验证恢复，不等A的正式页面。完整接线在A-09（第3阶段）与A-11（第4阶段）完成。

目录：A只改App/Application/App.Tests；B只改Shell.Windows和Windows.IntegrationTests/Shell；C只改Planning/Planning.Tests；D只改Storage/Zones/Storage.Tests及Windows.IntegrationTests/Zones。共享fixtures、解决方案/项目文件、依赖锁、CI和脚本只读。每人仅写自己的docs/handoffs/phase-02-角色.md。公共契约如需变更，先在群里说明并由组长决定，不让其他人临时跟进未合并代码。

第1阶段的写路径白名单只在第1阶段校验（`scripts/check-phase.ps1`中`if($Phase -eq 1)`分支），第2阶段不自动拦截越界；上面的角色目录边界仍是硬约束，越界由审查人拦下并记为需要修复的问题。

真实G1/G2/G3仍须在独立测试账号或可回退VM中取证，不能用Mock成功替代真实能力；日常桌面不执行真实移动、删除文件、切换系统设置或重启Explorer。B的G2真实坐标写入/恢复只在已授权独立测试账号/VM按关卡实施；不移动或删除磁盘文件。失败如实记录。

## 开工

计划合并且组长通知开始第2阶段后，各人执行（A换成本人角色）：

```powershell
git switch main
git pull --ff-only origin main
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-phase.ps1 -Role A -Phase 2
```

分支分别是phase/02-a、phase/02-b、phase/02-c、phase/02-d。脚本自动记录基线并生成artifacts/phase-context/phase-02-小写角色-pr.md，成员无需手填SHA。
在群里回复“分支已建好”。组长确认四人均已建好后才开始合并PR；开发中不拉取同阶段其他人未合并实现。未提交修改先保留并协调，不强行切换。

## 提交、审查和下一阶段

完成自己全部阶段任务后跑scripts/verify.ps1，检查diff并更新个人handoff，推送自己的阶段分支，提交一个PR（可提前发Draft）。PR直接复制脚本生成的说明并补写实际结果，保留自动生成的基线行。以下为各角色应关联的Issue，脚本已自动填写：

角色A：

```text
Closes #5
Closes #21
Closes #23
```

角色B：

```text
Closes #8
Closes #9
Closes #27
Closes #29
```

角色C：

```text
Closes #30
Closes #32
```

角色D：

```text
Closes #33
Closes #34
Closes #35
Closes #36
Closes #37
```


C审A、D审B、A审C、B审D。CI通过、问题解决后依次合并四个PR。
组长核对真实证据，并执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 2 -CheckRemote
```

尚未完成时返回WAIT是正确结果。全部审查、合并且最终main CI通过后，组长通过计划PR开启第三阶段并通知成员更新main、重新建分支。只发PR、手工关闭Issue或Mock演示成功均不等于阶段通过。
