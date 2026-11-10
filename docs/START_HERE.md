# 开发入口

成员与Agent开工先看[各阶段各成员Issue完成安排](phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

组长向全组发布任务时使用[开发流程表](team/LEADER_WORKFLOW.md)：逐阶段列出ABCD的Issue、审查人和进入下一阶段的条件，当前只安排第1～4阶段33张开发卡；后续测试与交付暂缓。

当前第二阶段。ABCD已经分好，个人任务按实施顺序连续编号，先读[第二阶段任务单](phases/PHASE_02.md)。

| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 3 |
| B | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 2 |
| C | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 4 |
| D | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 3 |

1. 接受仓库邀请，按ENVIRONMENT安装Git和指定.NET SDK并clone。
2. 读根/模块AGENTS、CONTRACTS、自己的docs/members说明与对应Issue；运行doctor -Member 本角色 -Verify并记录真实结果。
3. 组长通知开工后，更新main，用start-phase.ps1（只填角色/阶段）开本人阶段分支并回复“分支已建好”；全员建好前不合并PR。
4. 在该分支连续完成本阶段所有卡，跑verify，写个人handoff，提交一个阶段PR。
5. A↔C、B↔D审查，公共契约另需B/C/D确认。全部审查合并、main CI成功后才统一进入下一阶段。

同一人下一张卡不用等上一张先合并。只做当前阶段；A-03兼容新增公共API，其他人本阶段用旧API。姓名/账号表暂空不影响既有角色分工，真人验机仍须本人完成。
完整顺序见[阶段清单](phases/README.md)，Git操作见[简明协作说明](GITHUB_WORKFLOW.md)。代码仍是Mock起始基线，完整产品要通过A-14后再交付演示。
