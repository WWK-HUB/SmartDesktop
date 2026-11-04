<!-- smartdesktop-managed:start id:{{id}} -->
## 目标与责任

**{{title}}**

## 执行阶段

{{phaseRule}}

安排：**{{phaseTitle}}**。只有scope:development属于当前4阶段开发流程，暂缓卡没有开工阶段；优先级/里程碑不表示现在可开始。

| 项目 | 约定 |
|---|---|
| 主责 | {{owner}} |
| 工作类别 | {{workType}}（个人编号表示实施顺序，类别不决定开工顺序） |
| 协作 | {{collaborators}} |
| 审查 | {{reviewers}}（实际映射后须由作者之外的人审查） |
| 类型 / 优先级 | {{track}} / {{priority}} |
| 里程碑 | {{milestone}} |
| 修改范围 | {{paths}} |

实际姓名、GitHub assignee 和日期待 TEAM-01/02 补充；这不表示无人负责，主责角色如上。
共同契约为 Contracts 2.0-predev.1，改接口必须按 A-03/ADR 迁移，不各自复制 DTO。

## 依赖与起步

{{dependencies}}

{{startNote}}

## 具体开发产出

{{deliverables}}

## 完成与验收条件

{{acceptance}}

{{releaseCriteria}}

{{integrationAcceptance}}

## 需求与产品完成关系

需求追溯：{{requirements}}

{{completionNote}}

## 提交证据

- [ ] 任务分支和 PR，附实际修改、验证命令和结果；代码提交前运行 `scripts/verify.ps1`。
- [ ] 区分 Mock、生产模块测试、真实 Windows、候选包与 UAT；未跑项明确标未跑。
- [ ] 更新 `docs/handoffs/`，记录 commit、包版本/哈希（涉及产物时）、缺陷和下一步。
- [ ] 至少一名真实他人审查；不由 AI 代签真人验机、G1/G2/G3、UAT 或验收。

先读根/模块 AGENTS、`docs/PLAN.md`、`docs/tasks/COVERAGE.md` 和本角色说明。
本卡关闭只表示本任务完成；完整产品以 A-14 为准。更新本卡时保留真实进度，手工补充放在管理区块外。
<!-- smartdesktop-managed:end -->
