# 项目上下文

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22 最新 AI 增补：[ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)。负责人明确要求用户知情同意后允许桌面名称/路径等信息用于模型服务，并同时支持地址、O/A 兼容、模型名称、密钥与按需求智能整理。该增补优先于下文历史 V2.0 的冲突限制；本轮仅修订基线及验收，功能未实现，原阶段执行状态不自动改变。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前执行范围（2026-11-05）：仅task-cards.json中executionScope=development的33项、第1～4阶段；其余18项为deferred、3项为setup，不自动实施。专项测试/打包/验收/交付/AI后续另排，完整产品目标仍保留；功能自检、审查和必要实机关卡不得省略。

SmartDesktop 是四人大学软件工程课程项目，按需求分析→设计→开发→测试推进。
用户担任组长；实际 A/B/C/D 姓名、截止时间、老师评分细则目前未提供，可以稍后补齐。
远端所有者 WWK-HUB。原始需求讨论和协作讨论分别为：

- https://chatgpt.com/share/6aeafd7b-ace0-83ee-af3e-7fea39072135
- https://chatgpt.com/share/6aeafca4-dfc4-83ee-95c0-ad8a60e12e0b

本地最终 V2.0 DOCX 优先于旧会话中的字段和设计建议；代码层补充以 ADR-0001 为准。
目标为桌面图标位置整理，不是磁盘清理工具。Native 和 Zones B1 两种方向，Zones 需 G3 实测后启用。
首版 P0 包含规则/人工分类、布局、预览确认、执行前快照、回读、恢复。P1 是自定义与真实 Zones；P2 为可选 AI。
此前的完整目标要求Issues覆盖可交付可用工具；当前执行范围已收敛到4阶段开发。任务计划把P0+P1、设置/规则/日志、稳定性、候选包、干净环境部署全部纳入必需产品链，基础闭环不是完成线。
所有必需产品任务汇入A-14，REL交付/演示在其后。AI/P2已具体拆卡但保持可选，不加入自主Agent系统操作。
真实调研只有已知的 29 份；71 份模拟只能演示，不是额外真实受访者。

并行准备已提供 Contracts、Mock 和最小编排；各生产模块仍由对应成员开发。
不把“已有 UI 原型图”“CI 通过”“Mock 演示成功”说成真实桌面整理已验收。
成员主要使用 GitHub 网页，辅以本地 AI 编程工具和 Git；操作说明应当能由新手照做。

公共依赖方向：App → Application/Contracts/适配器；Application 和每个适配器仅依赖 Contracts。
Planning 不依赖 Shell，Storage 不依赖 UI，Zones 不调用 Shell 写入。
不在同一个 PR 重写全部模块或擅自替换 .NET/WPF 技术路线。

当前阶段约束：先读 docs/phases/PHASE_04.md 与 phase-plan.json。A 在 phase/04-a 依次接通 A-10～A-12，其他角色审查。不把实机缺口写成已通过，不自动开启暂缓卡。
