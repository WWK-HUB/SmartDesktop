# 分阶段GitHub协作流程

成员与Agent开工先看[各阶段各成员Issue完成安排](phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前采用[阶段执行计划](phases/README.md)，第一阶段只做[12张并行任务](phases/PHASE_01.md)。
ABCD已经分好；账号/姓名记录按实际信息补，不重新分配。GitHub网页管理Issue、PR、Review，本地Git/AI写代码。

## 开工与分支

1. 组长通知开工后，成员更新main，再运行start-phase.ps1（只填Role和Phase）。各自验机，工作区保持干净；脚本自动记录起点。
2. 建好phase/01-a等角色分支后在群里确认。所有本阶段开发成员都已建好分支，组长才开始合并PR。本人多卡按顺序在同一分支完成，交一个阶段PR。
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
git push -u origin phase/01-a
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
