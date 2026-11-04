# 工作清单维护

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
