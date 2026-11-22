# 工作清单维护

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

普通组员在GitHub认领和完成自己的Issue；任务结构由组长或集成负责人协调维护。
所有新缺陷仍要建Bug并指定归属，54卡覆盖的是当前已知完整范围，不是保证以后无新问题。

## 修改流程

1. 在任务分支修改task-cards.json和phases/phase-plan.json；个人编号按实施顺序连续，GitHub#数字和URL必须保留。本轮统一改号对照见renumbering.json；之后避免重复改号。写清主责、协作、审查、依赖、产出和DoD。
2. 对照backlog-meta.json和COVERAGE.md检查原V2.0需求及完整产品补充方面，不把P1悄悄删掉。
3. 运行离线校验：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/validate-backlog.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-backlog-validation.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/validate-phase-plan.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-phase-plan.ps1
   ```

4. 如需同步GitHub，由已授权且已登录GitHub CLI的负责人先预览，再执行：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/sync-backlog.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/sync-backlog.ps1 -Apply
   ```

   默认只预览；-Apply明确创建/更新Issue与里程碑。旧publish-task-issues.ps1仅作兼容入口，也默认预览。
   同步不自动关闭任务、不代填assignee/日期/通过记录，超时先回读再重试，避免重复建卡。
   按github-issues.json里的稳定数字找到原Issue，不能凭可能复用的旧标题认卡。管理区块外人工补充保留；已关闭/已过阶段的正文保留，只更新分类标签。当前卡有已勾选进度且管理正文变更时停止，先手工保留真实信息。

5. 同步后更新README/GITHUB_ISSUES/COVERAGE及相关成员/Agent文档，提交PR并请真实他人审查。
   运行validate-backlog -RequirePublished及scripts/verify.ps1，CI检查任务图和完整发布映射。

## 完成线

task-cards.json为任务源，github-issues.json为ID到远端Issue的映射。
必需产品卡必须可沿依赖到达A-14，课程REL卡必须在其后，可选AI不能成为强制产品前置。
勾完或关闭卡之前核验真实DoD；CI绿灯、Mock成功、编写任务清单都不代表实际产品验收。
APP默认Mock的当前事实与A-12/PKG将实现的交付默认真实模式须分清，不在文档里提前宣布已上线。

脚本含中文时使用UTF-8 BOM，以兼容Windows PowerShell 5.1；不要把内容误存为系统ANSI编码。


## 当前开发范围维护

`executionScope`区分development（阶段1～4共33项）、deferred（phase=-1，18项）和setup（phase=0，3项）。`track`/requiredForProduct保留最终产品归属，不能据此自动开工。deferredIssueIds须与暂缓卡完全一致；开发卡不能依赖暂缓卡。
阶段校验还计算每卡最早阶段：同角色依赖可同阶段顺序完成，跨角色依赖至少隔一个阶段。能提前的卡不应人为推后；新增约束要明确写入任务依赖和完成边界。
后续由组长明确开启暂缓工作时，按当时基线重新排期，并更新验证规则/入口/标签；不可直接把phase=-1当作已完成前置，也不可恢复旧阶段号自动开工。
同步脚本保留Issue编号、进度和状态，scope:development为当前开发筛选，暂缓卡没有phase标签。默认所有Issues包含历史/暂缓清单，这是保留需求，不表示可以实施。


## 安排文档同步清单

同一计划PR同步`docs/phases/MEMBER_ISSUE_SCHEDULE.md`（总表、逐卡标题/#数字/审查人、当前阶段）、LEADER_WORKFLOW、PHASE_01、START_HERE、README、AGENTS、members与agent文档。不得仅改currentPhase或GitHub标签。
按JSON核对安排表中33个开发ID各归属正确阶段/角色，GitHub数字来自github-issues.json，reviewers来自task-cards.json；姓名/日期/完成状态不能由表自动生成。后续变更重新核对数量、顺序、链接和审查人。
PLAN/COVERAGE/ADR保留最终目标并明确暂缓范围，PREPARATION_REPORT保留历史证据。发现冲突先核对已合并计划并修订，Agent不得自行扩大范围。


成员无需填写SHA。start-phase.ps1默认使用origin/main，自动生成包含Phase-Base与Closes行的PR说明；check-phase仍核对共同基线。组长须等本阶段全体开发成员建好分支后才合并PR；重开/迟到由负责人核对原基线，必要时由Agent使用BaseCommit兼容参数，不让成员自行猜版本。
