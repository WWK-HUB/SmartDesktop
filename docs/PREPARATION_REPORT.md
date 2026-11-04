# 并行开发准备报告

当前派工见[成员阶段安排](phases/MEMBER_ISSUE_SCHEDULE.md)。以下为2026-11-04准备证据快照，历史测试/CI不代表成员任务已完成或最新版本已验证；54项总需求中当前33项开发、18项暂缓、3项准备。

日期：2026-11-04。基线：2.0-predev.1。此报告记录开发准备，不等于产品交付验收。

## 本地已验证

- 原始 V2.0 DOCX 保留未编辑；SHA-256：`23784957edf7ca1099ba701b40ed8e3b64c7a4c5b6579f027818ad2e56c38e0e`。
- Windows x64、.NET SDK 10.0.301；14 项目 Release 构建成功，0 警告、0 错误。
- `scripts/verify.ps1 -WpfSmoke` 成功；35 项自动化检查通过，3 项真实 Windows 关卡明确 Skip。
- 九个 Mock 场景全部通过，包括零写入阻断、partial/unknown 和恢复前再次保存。
- WPF 以离屏方式启动、加载数据并渲染，检查图像可见8行夹具与目标格点。这不是人类交互/实机桌面验收。
- 共同夹具 JSON、黄金摘要、包锁、GitHub CI 和脚本均已准备。
- Windows 适配器/集成测试已使用 Windows 目标，Zones 预设 WPF；共同逻辑与规划/存储继续保持平台无关。
- 已补齐根/局部 AGENTS、项目背景、角色提示词、上下文恢复、任务交接及工作准则。
- V2.0 已另导出为 Agent 可读 Markdown，保留全部 997 段落和 11 幅图示，未修改原 DOCX。
- 全新克隆目录再次验证成功：锁定依赖还原、构建/测试、Mock 场景、WPF 离屏渲染和 start-task 建分支流程均可运行。这仍不是另一位成员电脑的记录。

## 远端与协作

已创建并推送 [WWK-HUB/SmartDesktop](https://github.com/WWK-HUB/SmartDesktop)，可见性 PRIVATE，默认 main。
第一次 [GitHub Windows CI](https://github.com/WWK-HUB/SmartDesktop/actions/runs/41814228994) 已成功，包含相同的构建、自动化检查和九个 Mock 场景。
初始创建19张Issue和5个里程碑。按完整工具目标现修订为[54张任务Issue](https://github.com/WWK-HUB/SmartDesktop/issues)、8个无虚构截止日的里程碑，保留旧编号并新增35项；映射见tasks/github-issues.json。
已回读验证只允许 Squash merge，关闭 merge commit/rebase merge，合并后自动删除任务分支。

账号为 GitHub Free。保护规则 API 实际返回 HTTP 403：私有仓库需升级 Pro 或改为公开才可启用该能力。
本次保持私有且未购买套餐，所以 main 没有平台强制分支保护，不把手工约定说成已强制执行。
按 GITHUB_WORKFLOW 由组长手工核对他人 Review、CI、解决讨论与禁止强推。
CODEOWNERS 仅提供 example，因为四人的实际账号未知，不能冒充已配置。

初始化提交为 `f6c50c92863c68a7df306aa605150cc90f33207a`；之后补充的文档与任务映射仍属于本次开工基线初始化。
日常开发必须改用任务分支和 PR。任务发布脚本采用回读和一对一映射校验，网络超时后不盲目重复创建。

## 必须由成员/组长补充

- TEAM-01：真实成员与角色、邀请接受、集成负责人、Contracts/ADR 共同确认。
- TEAM-02：课程截止日期、教师必交要求、评分依据与实际排期。
- TEAM-03：四台电脑各自的构建、Mock UI 及分支/PR 流程记录。

这些事项按用户要求推后，工程和任务无需因此等待重复搭建；尚不能称“全员已验机”。
G1/G2/G3、生产模块开发、UAT 和最终课程验收均属于后续正式任务，当前没有伪造通过。
此次只补齐完整工作分解、分工和交付依赖，未实现产品功能，也没有将新任务标成完成。完整产品以A-14为门槛，课程交付/演示置于其后。

## 资料来源

最终 V2.0 DOCX、两段用户提供的共享讨论、当前源码和实际命令输出。
SDK 版本选择规则核对[微软文档](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)，
CI 配置核对 [setup-dotnet](https://github.com/actions/setup-dotnet)、[checkout](https://github.com/actions/checkout)、[upload-artifact](https://github.com/actions/upload-artifact)，
分支保护能力核对[GitHub 官方说明](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches)。
