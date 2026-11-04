# GitHub 网页与 AI 本地开发流程

本项目使用一个私有仓库、main、短期任务分支和 Pull Request。GitHub 网页用于任务、评审、合并；
本地 Git 用于拉代码和提交，dotnet 用于构建。无需 GitHub Desktop。

## 组长首次设置

仓库准备好后，给三位或四位实际参与者按账号邀请。用户名未知时不编造邀请。
在 Settings → Collaborators / Manage access 添加成员，由成员登录各自账号接受。
在 TEAM-01 中填写 A/B/C/D，审查搭档建议 A↔C、B↔D，遇到公共接口则四人共同检查。
把 `docs/team/team.json` 中的 null 换成真实信息后提 PR；不要擅自假定组长就是 A。
成员确定后复制 `.github/CODEOWNERS.example` 为 `CODEOWNERS`，替换全部占位名再启用。

主分支规则目标：PR 合并、至少 1 位他人批准、解决讨论、最新 CI 通过、不允许 force push 和删除 main。
首次 CI 完成后选择 `build-and-mock-tests` 为 required status check。
GitHub 的私有仓库分支保护受账号套餐限制，见[官方说明](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches)。
如果界面或 API 提示不支持：保留仓库私有，由组长手动核对上述条件后合并；不要为启用保护自动公开仓库或升级付费。
这时“手工约定”不能标记成“已由 GitHub 强制保护”。实际结果记录在 PREPARATION_REPORT。

当前清单为54项，覆盖完整产品开发与验收，再到课程交付/演示；原19个Issue保留编号并修订，新增35项。
组长维护任务时先改task-cards.json并运行validate-backlog；scripts/sync-backlog.ps1默认只预览，加-Apply才修改远端。
publish-task-issues.ps1为兼容入口。同步工具依赖已登录GitHub CLI，普通组员无需安装，也无需重复创建任务。

## 每个任务的完整步骤

1. GitHub → Issues → 打开任务，确认范围、验收、依赖。开始时留言认领并设置自己为 assignee。
2. 本地确保没有其他未处理变更，在根目录执行：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-task.ps1 -TaskId A-01
   ```

   脚本会 fetch、切到 main、仅快进更新、创建 `task/a-01`。需要重新做同一任务时用新分支名，
   不要用覆盖已有分支的参数。手工等价步骤：

   ```powershell
   git status --short
   git fetch origin
   git switch main
   git merge --ff-only origin/main
   git switch -c task/a-01
   ```

3. 用对应角色提示词让 AI 读取 AGENTS、Issue、Contracts。先确认改动目录和验证方法再编辑。
4. 开发时频繁运行本模块测试；完成后执行全仓 `scripts/verify.ps1`。
5. 查看差异并明确添加自己的文件，不直接把其他人的文件一起提交：

   ```powershell
   git status --short
   git diff
   git add src/SmartDesktop.App tests/SmartDesktop.App.Tests
   git diff --cached
   git commit -m "feat(A-01): implement scan and preview pages"
   git push -u origin task/a-01
   ```

   示例路径和信息必须按实际任务更换。添加了其他必要文件时逐项列出。不要提交密钥、artifacts、bin、obj。
6. GitHub 网页 → Compare & pull request，base 为 main，compare 为自己的任务分支。
   未完成时用 Draft，完成时填写模板和 `Closes #真实Issue号`，附测试结果及明确的 Mock/实机标识。
7. 请求另一名成员 Review。审查人读 Files changed、验收标准和 CI；有问题 Request changes，确认后 Approve。
8. 由集成负责人检查 CI 和他人批准，Squash and merge，保留 Issue 关联。作者不能冒充审查人批准自己。
9. 合并后回本地切 main 并快进更新；下一个任务从更新后的 main 开分支，不长期沿用旧功能分支。

## 同步与冲突

需要在任务中同步 main 时，先提交自己的有效工作，再：

```powershell
git fetch origin
git merge origin/main
```

按文件阅读冲突，接口冲突先请接口负责人协调，解决后运行 verify、git add 明确文件、git commit，再 push。
不懂冲突时保留分支和现场，不用 `git reset --hard`、`git clean -fd` 或 `git push --force`。
新手优先 merge；如团队另行采用 rebase，必须先讲清共享分支规则。

## 网页操作的边界

网页小幅改文档也要 Create a new branch → Propose changes → PR。
网页上传 ZIP 不能替代 Git 历史；不要把四份工程分别上传后再互相覆盖。
GitHub 网页、浏览器 AI、Codespaces 不提供 Windows Explorer 实机能力；本地编程工具写代码后仍需 Windows 验证。
不要让 AI 通过改测试预期、删负例或放宽 Contracts 来制造绿灯。

## 回退

合并后发现回归，用 GitHub PR 的 Revert 或在新分支 `git revert 合并提交SHA`，重新验证并提 PR。
保留可运行 main 和测试记录；不删除别人分支或重写共享历史来掩盖问题。
