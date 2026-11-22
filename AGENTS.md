# SmartDesktop 开发约定

**AI 智能整理独立开发例外（2026-11-22）：按 [ADR-0006](docs/decisions/ADR-0006-ai-single-owner-workflow.md)，A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，不分配 A/B/C/D 实施、协作或审查。相关 Agent 可跨模块连续完成本扩展，不受下文旧角色目录/阶段等待限制，无需再次确认分工；接口兼容、测试、真实授权与实机关卡继续保留，自审不冒充独立审查。**

成员与Agent开工先看[各阶段各成员Issue完成安排](docs/phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前执行范围（2026-11-05）：仅task-cards.json中executionScope=development的33项、第1～4阶段；其余18项为deferred、3项为setup，不自动实施。专项测试/打包/验收/交付/AI后续另排，完整产品目标仍保留；功能自检、审查和必要实机关卡不得省略。

先读 README.md、docs/START_HERE.md、docs/CONTRACTS.md 和你的 docs/members/ 任务说明。
需求基线是根目录的 V2.0 DOCX及已明确决定的增补；可直接读取 docs/design/V2.0-extracted.md 与其图示。2026-11-22 AI 增补以 [ADR-0005](docs/decisions/ADR-0005-ai-model-consent-and-organizing.md) 为准，冲突处由该增补覆盖；本轮仅修订基线和任务验收，不把功能记为已实现。
docs/decisions/ADR-0001-contract-details.md 补齐代码层细节。

- 当前按docs/phases/phase-plan.json分阶段开发；个人编号即执行顺序。第四阶段A-10～12（第三阶段代码已合入，未验项见 #28）；同角色多卡同分支连续做，全体审查合并且main CI通过后开启下一阶段。
- 首次建库允许写入已验证的初始化基线。此后按 Issue 在任务分支工作，不直接修改 main；禁止自动提交或推送未检查的其他成员变更。
- Contracts 是公共边界。修改 DTO、枚举、摘要、接口时更新 ADR、样例、测试，并请受影响成员评审。
- App/Application 属于 A；Shell.Windows 属于 B；Planning 属于 C；Storage/Zones 属于 D。
- Mocks、fixtures、CI、公共脚本由集成负责人协调，避免成员各复制一套 DTO。
- 开发验证显式运行 Mock（`scripts/start-demo.ps1` 或 `--mock`）；它不会读写真实桌面，也不持久化个人文件。生产入口默认 Native。
- 真实 Shell/Zones 按支持条件运行，条件不满足或证据未取得时如实记录，不允许用 Mock 成功冒充真实能力。
- 本任务基线不执行真实桌面移动、删除/移动文件、切换系统设置、重启 Explorer。
- B 的真实写入和 D 的真实 Zones 验证先在独立测试账号/VM 按 G1/G2/G3 记录证据。
- 首版规则离线可用，AI 默认关闭；明确告知并取得针对当前模型服务的用户同意后，可发送桌面图标显示名称、完整路径、快捷方式目标路径等白名单元数据及整理需求（见 ADR-0005）。未授权/已撤回时零模型请求，授权不等于桌面写入许可；禁止发送文件正文、截图、启动参数和内部持久身份。
- AI 扩展首版同时支持用户配置地址、O（OpenAI）/A（Anthropic）兼容协议、模型名称和密钥；有效授权内正常使用，不逐次重复确认。模型按用户需求生成分类与布局建议，本地校验预览并按既有确认/备份/执行/恢复链落地。
- 工作清单以完整 P0+P1 工具为目标，按 docs/PLAN.md 与 task-cards.json 执行。A-09 仅为中间闭环；完成全功能、质量和候选包并通过 A-14 后，再做 REL 交付/演示。P2 AI 有独立任务，不阻塞必需产品。
- 提交前执行 scripts/verify.ps1；只有需要手动 Windows 环境的关卡可以明确 Skip，不能写空测试冒充通过。
- 不伪造问卷、实机验收、成员签到、审查意见或课程要求。姓名/日期未知时保留待填写。
- 单维护者推进模式（2026-11-20 起，见 ADR-0004 与 docs/GITHUB_WORKFLOW.md）：成员因不可抗力退出后，组长可显式传入 `-MaintainerModeRecord docs/deviations/phase-NN-maintainer-<日期>.json` 推进门禁。该模式**只**把「谁审查」与「谁写 Closes 行」改记为已披露偏差，`check-phase` 打印 `DEVIATION:` 而不是通过审查；不得生成任何 APPROVED、委托审查记录或真人签名。其余关卡（PR 已合并、CI 全绿、main 最新提交 CI 成功、Issue 已关闭、共同 Phase-Base、无未解决变更请求、G1/G2/G3 与 A-14 验收）一条都不放宽。
- 不在仓库保存令牌、真实桌面数据、个人截图；记录放 artifacts/，提交前脱敏。
- 需要依赖或接口改变时先解释原因；不添加本任务以外的框架或产品功能。
