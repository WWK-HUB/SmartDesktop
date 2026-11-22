# AI Agent 开发入口

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22 用户自配模型增补以 [ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)为准：授权后允许桌面名称/路径外发、O/A 双协议均必需、模型理解需求后走本地预览确认链。本轮仅基线修订，勿凭旧的绝对外发禁令否定已决定需求，也勿宣称功能已实现。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前执行范围（2026-11-05）：仅task-cards.json中executionScope=development的33项、第1～4阶段；其余18项为deferred、3项为setup，不自动实施。专项测试/打包/验收/交付/AI后续另排，完整产品目标仍保留；功能自检、审查和必要实机关卡不得省略。

适用于 Codex、Claude Code、Cursor、Copilot 及其他能访问本地仓库的工具。
有些工具自动读 AGENTS.md，有些不会；成员应明确让工具读取，不要求安装某个品牌或插件。

阅读顺序：

1. 根目录 AGENTS.md。
2. 本文件、PROJECT_CONTEXT、STATE。
3. 对应模块的局部 AGENTS、docs/members/角色.md、当前 Issue。
4. CONTRACTS、ADR-0001、docs/design/V2.0-extracted.md 中相关 V2.0 章节及图示。
5. 最近的 docs/handoffs 记录，再检查当前 Git 状态与源码，不把旧记录当当前事实。

使用 PROMPTS 中的角色提示词启动；工作结束按 HANDOFF_TEMPLATE 写交接。
当前开发任务见docs/tasks/README.md，完整需求覆盖见[需求覆盖表](../tasks/COVERAGE.md)。只认领指定任务，不把A-09或单模块成功当最终产品完成；交付演示须等待A-14。
AGENTS 是工作约定，不能覆盖用户已经明确授权的任务或要求凭空增加审批环节。
通常可自主做本任务范围的代码编辑和 Mock 验证；真实桌面试验依照已有授权、测试环境和 G1/G2/G3 条件办理。
没有收到实际仓库推送/创建 PR 的授权时先完成本地可审查结果；用户已授权则不要反复询问同一步骤。

不需要同时开启多个 agent。需要多 agent 时由成员明确安排文件归属，避免共享目录互相覆盖。

当前阶段约束：先读 docs/phases/PHASE_04.md 与 phase-plan.json。A 在 phase/04-a 依次接通 A-10～A-12，其他角色审查。不把实机缺口写成已通过，不自动开启暂缓卡。
