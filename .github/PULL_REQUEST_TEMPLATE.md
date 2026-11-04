## 问题与结果

关联任务：Closes #（填写 Issue 编号）
模块：A / B / C / D / 集成
阶段：
阶段开发请使用start-phase.ps1生成的PR说明（artifacts/phase-context/phase-NN-小写角色-pr.md）；其中基线与Issue关联已自动填写，原样保留，无需手填。
阶段开发对照docs/phases/MEMBER_ISSUE_SCHEDULE.md，每卡各写一行Closes #GitHub数字；使用docs/phases/PR_TEMPLATE.md，交接写docs/handoffs/phase-NN-角色.md。独立Bug/文档PR注明其范围，不冒充角色阶段PR。
说明具体触发场景、修改后行为与未完成事项。

## 验证

- [ ] 已运行 `scripts/verify.ps1`，附命令与结果
- [ ] 如涉及 UI，附 Mock/实机标识明确的截图或操作记录
- [ ] 如涉及 G1/G2/G3，附测试环境与脱敏证据；未验证项已明确写出
- [ ] 未把 Mock、占位测试或 API 文档当作实机验收

## 接口与范围

- [ ] 未改变 Contracts，或已更新 ADR、样例、测试并列出受影响成员
- [ ] 没有提交密钥、个人桌面信息、bin/obj 或 artifacts
- [ ] 已更新任务交接记录，说明下一步和阻塞项
- [ ] 已请另一位成员审查；作者不代替审查人填写审查结论

接口变动：无 / 说明
风险与回退方式：说明
