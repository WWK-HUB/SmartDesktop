# 开发入口

2026-11-22 AI 独立开发规则以 [ADR-0006](decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22 AI 需求修订先读 [ADR-0005](decisions/ADR-0005-ai-model-consent-and-organizing.md)：新增用户知情同意，允许授权后的桌面名称/路径等元数据用于用户自配模型，O/A 双协议均须支持。此轮仅完成基线与任务验收修订；原四阶段和其他暂缓任务不自动改变，不能把需求批准当作功能实现。

成员与Agent开工先看[各阶段各成员Issue完成安排](phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

组长向全组发布任务时使用[开发流程表](team/LEADER_WORKFLOW.md)：逐阶段列出ABCD的Issue、审查人和进入下一阶段的条件，当前只安排第1～4阶段33张开发卡；后续测试与交付暂缓。

当前开启第四阶段，A 依次完成 A-10～A-12。第三阶段代码已合入；#28 的隔离实机和角色审查仍待补齐。请读[第四阶段任务单](phases/PHASE_04.md)。

| 角色 | 本阶段任务 |
|---|---|
| A | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) |
| B、C、D | 审查与协作 |

1. 接受仓库邀请，按ENVIRONMENT安装Git和指定.NET SDK并clone。
2. 读根/模块AGENTS、CONTRACTS、自己的docs/members说明与对应Issue；运行doctor -Member 本角色 -Verify并记录真实结果。
3. 组长通知开工后，更新main，用start-phase.ps1（只填角色/阶段）开本人阶段分支并回复“分支已建好”；全员建好前不合并PR。
4. 在该分支连续完成本阶段所有卡，跑verify，写个人handoff，提交一个阶段PR。
5. A↔C、B↔D审查，公共契约另需B/C/D确认。全部审查合并、main CI成功后才统一进入下一阶段。成员因不可抗力退出后按[单维护者推进模式](GITHUB_WORKFLOW.md)（ADR-0004）处理：审查条件改记为已披露偏差，不代签。

同一人下一张卡不用等上一张先合并。只做当前第4阶段；采用已合并A-03公共契约，不复制DTO。姓名/账号表暂空不影响既有角色分工，真人验机仍须本人完成。
完整顺序见[阶段清单](phases/README.md)，Git操作见[简明协作说明](GITHUB_WORKFLOW.md)。正常启动使用 Native，开发演示显式使用 Mock。完整产品要通过 A-14 后再交付演示。
