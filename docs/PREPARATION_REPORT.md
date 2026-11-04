# 并行开发准备报告

日期：2026-11-04。基线：2.0-predev.1。此报告记录开发准备，不等于产品交付验收。

## 本地已验证

- 原始 V2.0 DOCX 保留未编辑；SHA-256：`23784957edf7ca1099ba701b40ed8e3b64c7a4c5b6579f027818ad2e56c38e0e`。
- Windows x64、.NET SDK 10.0.301；14 项目 Release 构建成功，0 警告、0 错误。
- `scripts/verify.ps1 -WpfSmoke` 成功；35 项自动化检查通过，3 项真实 Windows 关卡明确 Skip。
- 九个 Mock 场景全部通过，包括零写入阻断、partial/unknown 和恢复前再次保存。
- WPF 以离屏方式启动、加载数据并渲染，检查图像可见8行夹具与目标格点。这不是人类交互/实机桌面验收。
- 共同夹具 JSON、黄金摘要、包锁、GitHub CI 和脚本均已准备。
- 已补齐根/局部 AGENTS、项目背景、角色提示词、上下文恢复、任务交接及工作准则。

## 远端与协作

仓库所有者已确认 WWK-HUB，采用私有仓库。首次推送、CI、Issue 和规则配置的实际结果将在执行后补充。
账号当前为 GitHub Free；私有仓库保护规则可能受套餐限制。保持私有，不自动改成公开或购买套餐。
如不能启用强制保护，按 GITHUB_WORKFLOW 由组长手工核对他人 Review、CI、解决讨论与禁止强推。
CODEOWNERS 仅提供 example，因为四人的实际账号未知，不能冒充已配置。

## 必须由成员/组长补充

- TEAM-01：真实成员与角色、邀请接受、集成负责人、Contracts/ADR 共同确认。
- TEAM-02：课程截止日期、教师必交要求、评分依据与实际排期。
- TEAM-03：四台电脑各自的构建、Mock UI 及分支/PR 流程记录。

这些事项按用户要求推后，工程和任务无需因此等待重复搭建；尚不能称“全员已验机”。
G1/G2/G3、生产模块开发、UAT 和最终课程验收均属于后续正式任务，当前没有伪造通过。

## 资料来源

最终 V2.0 DOCX、两段用户提供的共享讨论、当前源码和实际命令输出。
SDK 版本选择规则核对[微软文档](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)，
CI 配置核对 [setup-dotnet](https://github.com/actions/setup-dotnet)、[checkout](https://github.com/actions/checkout)、[upload-artifact](https://github.com/actions/upload-artifact)，
分支保护能力核对[GitHub 官方说明](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches)。
