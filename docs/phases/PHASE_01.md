# 第一阶段任务单

成员与Agent开工先看[各阶段各成员Issue完成安排](MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

历史阶段：第1阶段12项已合并，当前请读[第三阶段任务单](PHASE_03.md)。以下保留第1阶段任务与操作说明，不再开工。

原第一阶段共12张任务：A连续3张，B连续2张，C连续4张，D连续3张。每人在同一角色阶段分支内依次完成，不必等自己的上一张卡单独合并。


| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 3 |
| B | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 2 |
| C | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 4 |
| D | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 3 |

## 各自完成什么

- A：A-01扫描/预览页面 → A-02结果/历史/恢复页面（以上均用现有固定Mock）→ A-03向后兼容补充公共契约和Mock。
- B：B-01真实Shell只读扫描/标定/G1 → B-02环境与图标变化的状态版本失效机制；本阶段不写图标位置。
- C：C-01规则分类 → C-02确定性矩形布局 → C-03自定义区域/次序/锁定 → C-04通用性与极端输入约束实现；全部纯计算，并附相应自检。
- D：D-01JSON快照保存/复读 → D-02历史/索引/模板 → D-03独立Zones原型/G3；存储测试只写临时目录。

## 并行边界

A-03由A独占Contracts、Mocks、Contracts.Tests、docs/CONTRACTS.md、docs/decisions。只新增兼容接口/DTO/Mock，附样例与测试；不改旧签名、枚举、摘要、schema和黄金行为。B/C/D本阶段仍用冻结的旧API，新增API下一阶段才采用。B/C/D在阶段末审查新增契约，审查不阻挡他们开发自己的任务。

其余目录：A只改App/Application/App.Tests；B只改Shell.Windows和Windows.IntegrationTests/Shell；C只改Planning/Planning.Tests；D只改Storage/Zones/Storage.Tests及Windows.IntegrationTests/Zones。原WindowsGateTests.cs仅B维护，D新建Zones子目录测试。
共享fixtures、解决方案/项目文件、依赖锁、CI和脚本只读。每人仅写自己的docs/handoffs/phase-01-角色.md；精确允许路径见phase-plan.json。

A的UI不接尚未合并的真实适配器；B在Shell内部以已有快照版本验证失效；C自建私有测试输入；D使用既有DTO和合成快照驱动Zones，无需B扫描。真实G1/G3仍须在独立测试账号/VM完成证据；失败如实记录，不能用Mock代替。
若发现必须破坏旧接口或改公共工程才能实施，先记录并由组长处理，不要求其他人临时跟进未合并代码。

## 开工

计划合并且组长通知开始第1阶段后，各人执行（A换成本人角色）：

```powershell
git switch main
git pull --ff-only origin main
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-phase.ps1 -Role A -Phase 1
```

分支分别是phase/01-a、phase/01-b、phase/01-c、phase/01-d。脚本自动记录基线并生成artifacts/phase-context/phase-01-小写角色-pr.md，成员无需手填SHA。
在群里回复“分支已建好”。组长确认四人均已建好后才开始合并PR；开发中不拉取同阶段其他人未合并实现。未提交修改先保留并协调，不强行切换。

## 提交、审查和下一阶段

完成自己全部阶段任务后跑scripts/verify.ps1，检查diff并更新个人handoff，推送自己的阶段分支，提交一个PR（可提前发Draft）。PR直接复制脚本生成的说明并补写实际结果，保留自动生成的基线行。以下为各角色应关联的Issue，脚本已自动填写：

角色A：

```text
Closes #4
Closes #6
Closes #20
```

角色B：

```text
Closes #7
Closes #26
```

角色C：

```text
Closes #10
Closes #11
Closes #12
Closes #31
```

角色D：

```text
Closes #13
Closes #14
Closes #15
```


A↔C、B↔D审查；A-03公共边界还需B/C/D对最终提交确认。CI通过、问题解决后依次合并四个PR。
组长核对真实证据，并执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 1 -CheckRemote
```

尚未完成时返回WAIT是正确结果。全部审查、合并且最终main CI通过后，组长通过计划PR开启第二阶段并通知成员更新main、重新建分支。只发PR、手工关闭Issue或Mock演示成功均不等于阶段通过。
