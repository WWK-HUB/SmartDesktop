# 第三阶段任务单

成员与Agent开工先看[各阶段各成员Issue完成安排](MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

历史阶段，代码已经合入，当前请读[第四阶段任务单](PHASE_04.md)。第三阶段原安排共4张任务：A连续3张，B连续1张，C/D本阶段没有新增开发卡，按指定角色审查。每人在同一角色阶段分支内依次完成，不必等自己的上一张卡单独合并。


| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22) → [A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24) → [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 3 |
| B | [B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 1 |
| C | 无新增开发卡（审查 A-07、A-08） | 0 |
| D | 无新增开发卡（审查 A-09、B-07） | 0 |

## 各自完成什么

- A：A-07设置与用户规则编辑、保存和重启恢复界面 → A-08七页面可用性、键盘操作与全部错误提示 → A-09集成真实 Native 整理闭环（中间检查点）。
- B：B-07串行 STA、超时诊断及未知写入的解锁条件。
- C：审查 A-07/A-08，继续负责规则与布局语义；本阶段不改代码目录。
- D：审查 A-09/B-07，继续负责持久化与视觉边界；本阶段不改代码目录。

## 并行边界

跨角色依赖均来自已合并的前两阶段。A 用已合并的 C-05/C-06/D-04/D-05 完成设置与七页面，A-09 用已合并 B-03/B-04 与 D-02/D-06 接出真实 Native 闭环，不使用 B-07 未合并代码；B-07 独立完成 Shell 串行与解锁，不改 Application，不等第4阶段 A-10 单实例。A-09 只是中间检查点，完整接线与生产入口在第4阶段 A-10～A-12。

验收口径补充（2026-11-17 合入时）：A-09 以 Mock 链、界面自检与全仓验证合入；隔离实机的真实整理+恢复链未执行，缺口结转至第4阶段 A-11/A-12 之前补齐，补齐前不得据此宣称真实 P0 闭环已验收。

目录：A只改App/Application/App.Tests；B只改Shell.Windows和Windows.IntegrationTests/Shell；C只改Planning/Planning.Tests；D只改Storage/Zones/Storage.Tests及Windows.IntegrationTests/Zones。共享fixtures、解决方案/项目文件、依赖锁、CI和脚本只读。每人仅写自己的docs/handoffs/phase-03-角色.md。公共契约如需变更，先在群里说明并由组长决定，不让其他人临时跟进未合并代码。

真实 G1/G2/G3 仍须在独立测试账号或可回退VM中取证，不能用 Mock 成功替代真实能力；日常桌面不执行真实移动、删除文件、切换系统设置或重启 Explorer。真实写入与视觉只在已授权独立环境按关卡实施，失败如实记录。第2阶段遗留的 G2-04 阻塞/超时、重启恢复、多显示器与 100% DPI 复验、D-06 满盘/断电项仍未完成，不得写成已通过。

## 开工

计划合并且组长通知开始第3阶段后，各人执行（A/B换成本人角色）：

```powershell
git switch main
git pull --ff-only origin main
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-phase.ps1 -Role A -Phase 3
```

分支分别是 phase/03-a、phase/03-b。脚本自动记录基线并生成 artifacts/phase-context/phase-03-小写角色-pr.md，成员无需手填 SHA。
在群里回复“分支已建好”。组长确认本阶段开发成员均已建好后才开始合并 PR；开发中不拉取同阶段其他人未合并实现。未提交修改先保留并协调，不强行切换。

## 提交、审查和下一阶段

完成自己全部阶段任务后跑 scripts/verify.ps1，检查 diff 并更新个人 handoff，推送自己的阶段分支，提交一个 PR（可提前发 Draft）。PR 直接复制脚本生成的说明并补写实际结果，保留自动生成的基线行。以下为各角色应关联的 Issue，脚本已自动填写：

角色A：

```text
Closes #22
Closes #24
Closes #16
```

角色B：

```text
Closes #28
```

C审A-07/A-08，B、D审A-09，D审B-07。CI 通过、问题解决后依次合并阶段 PR。
组长核对真实证据，并执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 3 -CheckRemote
```

尚未完成时返回 WAIT 是正确结果。全部审查、合并且最终 main CI 通过后，组长通过计划 PR 开启第四阶段并通知成员更新 main、重新建分支。只发 PR、手工关闭 Issue 或 Mock 演示成功均不等于阶段通过。