# ADR-0004：成员不可抗力退出后的单维护者推进模式

日期：2026-11-20。关联：第4阶段 A-10～A-12 / GitHub #25、#38、#39；流程见 docs/GITHUB_WORKFLOW.md。
状态：已生效（组长授权）。不是成员真人审查，也未代签任何验机、G1/G2/G3 或验收结论。

## 问题与范围

原流程假设 B/C/D 三名成员在场：`docs/GITHUB_WORKFLOW.md` 要求 A↔C、B↔D 审查，`AGENTS.md` 禁止代签，
`scripts/check-phase.ps1` 默认要求「作者之外的他人 APPROVED」。

2026-11-20 组长说明其他成员因不可抗力无法继续，由组长全权推进，并要求修改工作规则、说明原因、继续推进。
原话：「其他成员因不可抗力因素，无法继续推进项目，接下来由我这个组长全权推进项目，请你修改工作规则，说明原因，并继续推进，我全权交付给你推进」。

这使两类条件在物理上永久不可达：A-11 #38 的「四人按共同接口联调，有端到端证据」与「至少一名真实他人审查」。
既不能靠等，也不能靠写一条假审查糊过去——后者才是规则真正禁止的事。因此需要一种把「不可达」如实登记、
而不是把「不可达」改写成「已通过」的推进方式。

本 ADR 只规定流程与门禁如何表达这种状态。它不改动任何产品需求、契约、测试、实机关卡或验收标准。

## 决定

1. **默认模式不变。** `scripts/check-phase.ps1` 在未显式传入 `-MaintainerModeRecord` 时，仍要求作者之外的
   他人 APPROVED 或既有委托审查记录。单维护者模式必须显式开启，不继承、不默认、不因阶段推进自动生效。
2. **审查不得代签。** 单维护者模式下，`check-phase` 输出 `DEVIATION:`，明确写「无他人审查，原因是审查角色不可用，
   已登记为披露的偏差，未签为同伴审查」。仓库内不存在任何把单维护者自审写成 APPROVED 的记录，
   也不生成 `docs/reviews/` 下的委托审查文件来冒充他人结论。
3. **偏差必须逐条落地。** 授权文件 `docs/deviations/phase-NN-maintainer-<日期>.json`（`schemaVersion` 1、
   `mode` = `single-maintainer`）由 `scripts/maintainer-mode.ps1` 校验，强制包含：
   `authorization.unavailableReviewRoles`（哪些审查角色不可用）、`taskClosures`（按 `recorded-deviation` 依据
   关联的任务/Issue/PR）、`deviations`（每条含 `criterion`/`reason`/`evidence`，`status` 只能是
   `met-by-single-maintainer` 或 `permanently-unmet`）、`limitations`。缺任一项或任务集合与阶段不符即拒绝。
4. **只放宽「谁审查」和「谁写 Closes 行」，其余一律不放宽。** PR 必须已合并、CI 全绿、main 最新提交有成功的
   Baseline CI、Issue 已关闭、共同 `Phase-Base` 一致、无未解决变更请求。真实 Windows 关卡（G1/G2/G3）、
   125% DPI、真实 Explorer 重启等仍按原样记录为未验证。
5. **不可达条件保留原状。** 单维护者只能用 `permanently-unmet` 登记，不能改成 `met`。任何标为
   `met-by-single-maintainer` 的条件必须写明由谁、用什么证据在今天满足；无法给出的就必须写 `permanently-unmet`。
6. **不改变产品可交付性。** 本模式只解决「谁签这一阶段的开发门禁」。`MEMBER_ISSUE_SCHEDULE.md` 规则 6 与
   `docs/tasks/DEFERRED.md` 的结论继续有效：第4阶段结束只是记录开发基线，专项测试、候选包、A-14 验收与交付
   另行安排，不能把开发卡完成称为产品可交付。
7. **成员恢复后可复核。** 一旦 B/C/D 或任何真实他人回来，应先复核本模式登记的偏差：能补的补真实审查与联调证据，
   `permanently-unmet` 若因人员恢复而变得可达，应重开对应条目并撤回该条偏差。偏差记录不因时间推移变成通过。

## 迁移与兼容

无数据结构、契约或代码迁移。既有 `docs/reviews/phase-01/02/04-*.json` 委托审查记录与其白名单不变，
`-DelegatedReviewRecord` 与 `-MaintainerModeRecord` 互斥（同时传入直接报错）。
`scripts/test-maintainer-mode.ps1` 覆盖形状负例，并已由 `scripts/verify.ps1` 调用，因此本模式进入 CI 基线。

## 验证与待办

- `scripts/test-maintainer-mode.ps1`：授权原话/日期不符、审查角色缺失或重复、`taskClosures` 与 `deviations`
  不配对、`status` 越界、空 `limitations`、跨阶段任务、`humanSignoff` 为真等负例全部被拒。
- 第4阶段用 `check-phase.ps1 -Phase 4 -CheckRemote -MaintainerModeRecord docs/deviations/phase-04-maintainer-20261120.json` 复核。
- 待办：成员恢复后按决定 7 复核偏差；A-14 与真实 G1/G2/G3 仍须由真实他人签核，本 ADR 不提供任何替代。
