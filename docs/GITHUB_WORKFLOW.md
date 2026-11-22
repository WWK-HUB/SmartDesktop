# 分阶段GitHub协作流程

2026-11-22 AI 独立开发规则以 [ADR-0006](decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前采用[阶段执行计划](phases/README.md)，当前第四阶段做[3张任务](phases/PHASE_04.md)。
ABCD已经分好；账号/姓名记录按实际信息补，不重新分配。GitHub网页管理Issue、PR、Review，本地Git/AI写代码。

## 开工与分支

1. 组长通知开工后，成员更新main，再运行start-phase.ps1（只填Role和Phase）。各自验机，工作区保持干净；脚本自动记录起点。
2. 建好phase/02-a等角色分支后在群里确认。所有本阶段开发成员都已建好分支，组长才开始合并PR。本人多卡按顺序在同一分支完成，交一个阶段PR。
3. 不从同阶段他人分支取实现，不为推进自己的第二张卡等待第一张卡单独合并。
4. 同阶段跨角色实现依赖已排除；共享接口仅在指定的A-03阶段由A向后兼容扩展，其他人仍用旧基线API，新接口下一阶段使用。

## 开发与PR

```powershell
git status --short
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
git diff
git add 本角色明确修改的文件或目录
git diff --cached
git commit -m "feat: complete role work for current phase"
git push -u origin phase/02-a
```

替换为自己的角色分支和真实文件。不要直接复制示例目录或提交别人的修改。
GitHub网页创建PR：base为main，head为本人阶段分支；可复制[阶段PR模板](phases/PR_TEMPLATE.md)。
复制脚本生成的artifacts/phase-context/phase-NN-小写角色-pr.md并补写实际结果；任务关联和基线行已自动填写，原样保留，不用手填SHA。阶段未完成可先发Draft。
不要将未通过的真实验证、他人审查或验机写成通过。

## 审查、合并、进入下一阶段

A↔C、B↔D审查。只有单个实施角色的后期阶段按Issue指定审查角色执行，其余角色审查/支持，不提前开发后续卡。
审查最终提交、解决问题、PR CI通过后可依次合并；本阶段其他人仍在自己的冻结基线上独立完成工作。
所有本阶段任务和PR完成、最终main CI通过后，由组长核对证据、运行check-phase并统一开启下一阶段。

单纯改Issue状态不算阶段完成；不允许自己代签审查。当前免费私有仓库无法强制分支保护，由组长按相同规则手工把关。
不得为开启保护自动公开仓库或购买套餐。见[GitHub能力说明](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches)。

## 同步、冲突与维护

跨阶段更新main，再用脚本开新的角色分支，不长期沿用旧阶段分支。
合并冲突先保留修改并协调，在合并验证环节处理；不要reset --hard、clean -fd或force-push覆盖共享历史。
网页改文档也走分支和PR；ZIP不能替代Git协作。网页/Codespaces不能代替Windows实机验证。
独立Bug或文档任务可以用原start-task.ps1；阶段模块开发优先用start-phase.ps1，避免每张卡都等main合并。

task-cards.json保留54项总需求，当前只排33项开发、4个阶段；18项暂缓、3项准备另列。阶段源在phases/phase-plan.json。修改后跑validate-backlog/validate-phase-plan。
sync-backlog默认只预览，加-Apply才修改远端。保留Issue编号、真实评论/进度和已分配账号；普通组员无需GitHub CLI。
AI只在当前Issue和阶段范围工作，不添加无关框架、不上传密钥/私人桌面数据。

## 本轮组长明确委托 Agent 审查（2026-11-10）

组长对第一阶段已有四个PR明确回复「全部交给你审查和修复」。这是本轮显式授权，不是由Agent推断的常规规则变更，也不是成员真人签署。
审查记录在 `docs/reviews/phase-01-20261110.json`，绑定各角色PR、最终head、真实GitHub review ID和评论账号；A/C/D为accepted，B因隔离G1/B-02证据缺失为blocked。

默认check-phase仍按原规则要求他人APPROVED。仅本轮可显式运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 1 -CheckRemote -DelegatedReviewRecord docs/reviews/phase-01-20261110.json
```

脚本会核对远端COMMENTED审查、准确提交与通过结论，不把COMMENT冒充真人APPROVED。旧提交、其他PR/角色/账号/记录不予接受；任何变更请求仍阻断。
此授权不豁免任务完成、共同基线、角色路径、CI或G1/G2/G3。第1阶段B已于2026-11-10在隔离测试账号`SdRecovery`完成G1/B-02实机取证（见PR#61审查记录与`docs/reviews/phase-01-20261110.json`），PR#61已合并、`check-phase.ps1 -Phase 1`返回PASS，currentPhase已推进到2；此授权仍不豁免后续阶段的真实关卡。
后续阶段不继承此例外，也不会自动切换到委托模式。修复后有新head需重新审查并通过PR更新相应证据。

### 第二阶段委托审查

组长于 2026-11-17 授权 Codex 审查、修复及合并第二阶段的四个角色 PR。审查记录绑定当次最终提交和 GitHub 审查编号。A、C 已完成代码审查。B 仍需隔离环境 G2，D 需核对 D-06 复验记录。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 2 -CheckRemote -DelegatedReviewRecord docs/reviews/phase-02-20261117.json
```

默认检查仍使用其他成员的 GitHub 审查。委托记录需要显式传入，阶段开启仍取决于对应 PR 合并、CI 和实机证据。

### 第四阶段委托审查

组长于 2026-11-20 授权 Codex 补记第四阶段的委托审查（原话「你授权我给第4阶段补委托审查记录」）。记录在 `docs/reviews/phase-04-20261120.json`。

第4阶段在 `phases/phase-plan.json` 里只排了 A 角色，B/C/D 全为空数组，所以这份记录只有 A 一条，绑定 PR#84 的 head `62e76acb3d597812dbca86f74f960c7a1b8bfae6` 和该提交上的 COMMENTED 审查。没有给 B/C/D 编造条目——脚本原先把「恰好四条且四个不同角色」写死，这次一并改成按阶段实际排的角色数校验（`authorizationByPhase` 里每阶段声明 `Roles`）。

PR#84 在该记录存在之前就已合并（2026-11-19T14:58:56Z），审查评论是合并后补记的；记录里的 `limitations` 已如实写清，不追认合并前不存在的审查。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 4 -CheckRemote -DelegatedReviewRecord docs/reviews/phase-04-20261120.json
```

PR#85 走的是 `codex/phase04-gate-evidence` 分支，不是角色分支，因此不在角色 PR 门禁范围内，这份记录也不覆盖它。此授权同样不豁免任务完成、CI、共同基线或 G1/G2/G3 实机关卡。

### 单维护者推进模式（2026-11-20）

组长于 2026-11-20 说明其他成员因不可抗力无法继续，由组长全权推进（原话「其他成员因不可抗力因素，无法继续推进项目，接下来由我这个组长全权推进项目，请你修改工作规则，说明原因，并继续推进，我全权交付给你推进」）。规则依据见 `docs/decisions/ADR-0004-single-maintainer-mode.md`，偏差台账见 `docs/deviations/phase-04-maintainer-20261120.json`。

这套机制只做一件事：把「没有他人审查」和「PR 正文故意写 Refs 而不是 Closes」两件事实，从让门禁卡死的 WAIT，改成打印出来给人看的 DEVIATION。它**不**代签审查，不生成 APPROVED，不在 `docs/reviews/` 下造委托记录，也不放宽 PR 已合并、CI 全绿、main 最新提交 CI 成功、Issue 已关闭、共同 Phase-Base、无未解决变更请求这些硬条件。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 4 -CheckRemote -MaintainerModeRecord docs/deviations/phase-04-maintainer-20261120.json
```

台账里每条验收条件必须二选一：能由今天的证据满足的写 `met-by-single-maintainer`，做不到的写 `permanently-unmet` 并保留原话。A-11 #38 的「至少一名真实他人审查」和「四人按共同接口联调」两条属于后者，在人员恢复前不会被改写成通过。成员一旦回来，先复核这些条目并撤回对应偏差（ADR-0004 决定 7）。`-DelegatedReviewRecord` 与 `-MaintainerModeRecord` 互斥。

`scripts/test-maintainer-mode.ps1` 由 `scripts/verify.ps1` 调用，因此这套形状校验属于 CI 基线：授权原话、日期、阶段写错，或台账与阶段任务不配对，都会被拒。
