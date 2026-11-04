# 并行开发入口

先确认自己的 A/B/C/D 角色。姓名尚未提供不妨碍准备任务，但不能由 AI 代替成员确认职责和验机。

## 所有人第一次加入

1. 接受组长发出的私有仓库邀请，在 GitHub 网页能看到仓库和 Issues。
2. 读 README、根目录 AGENTS、自己的 `docs/members/角色.md`、CONTRACTS 和 ADR-0001。
3. 按 ENVIRONMENT 安装 Git 和指定 SDK。GitHub 网页用于任务、PR、Review；Windows 工程在本地编译。
4. 本地打开 PowerShell，在准备存放项目的父目录运行：

   ```powershell
   git clone https://github.com/WWK-HUB/SmartDesktop.git
   cd SmartDesktop
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\doctor.ps1 -Member A -Verify
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-demo.ps1
   ```

5. 把角色换成自己。手动走一次扫描→预览→确认→读取历史→恢复预览→再次确认；确认显示“模拟”。
6. 在 TEAM-03 Issue 留下验机结果、Commit、SDK、是否成功启动与未解决错误。报告在 `artifacts/onboarding/`，先脱敏再粘贴，目录本身不提交。
7. 在 TEAM-01 确认角色、GitHub 用户名、审查搭档，组长再设置 assignee 和 CODEOWNERS。

## 开始第一张任务

1. GitHub 网页打开自己的任务卡，写明认领与预计完成日期；有权限时设置 assignee。
2. 按 GITHUB_WORKFLOW 建任务分支，不从 ZIP 展开目录直接开始长期开发。
3. 给 AI 发送 `docs/agent/PROMPTS.md` 对应角色的提示词，附 Issue 正文。
4. 每个成员先在自己的模块实现，用 Mocks 代替尚未完成的其他模块。
5. 完成后运行 verify；提交前读 diff，选择明确文件，推送自己的任务分支，在网页创建 Draft PR 或 PR。
6. 请另一位成员审查。CI 绿灯且审查问题解决后，由集成负责人合并。

## 第一轮工作边界

- A：完善真实的七状态 UI 与编排，用 MockShell 独立开发。
- B：在独立测试环境先完成 G1，只读成功后再做 G2 单图标移动/恢复。
- C：实现纯计算分类和布局，使用固定 JSON 夹具和自己的负例测试。
- D：优先 JSON Store 与历史，再完成设置/日志/数据可靠性和真实 Zones；G3失败必须安全隐藏并修复，不能把Native中间成果称为完整双模式。

Contracts 的变动先开接口变更 Issue，不在各自目录复制另一个 DesktopItem。
跨模块接入只改 App 的组合根 `DemoSession.cs` 或后续经评审的替代组合根，保留默认 Mock 模式。

## 完成判定

工程已在准备机器和远端 CI 验证，不等于四名成员电脑都已经验证。
TEAM-03 四人真实记录齐全才可把“全员环境就绪”改为完成。
第一轮之后继续本角色全部任务和跨模块集成，不停在四个模块雏形。
完整路径：INT-01 → INT-02/03/04 → 候选包及QA回归/UAT → PKG-03 → ACC-01。
只有ACC-01真实验收通过后，才能以完成品进入REL-01/02/03交付和演示；AI/P2另列可选任务。
