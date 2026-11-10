# 开发入口

成员与Agent开工先看[各阶段各成员Issue完成安排](phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

组长向全组发布任务时使用[开发流程表](team/LEADER_WORKFLOW.md)：逐阶段列出ABCD的Issue、审查人和进入下一阶段的条件，当前只安排第1～4阶段33张开发卡；后续测试与交付暂缓。

当前第二阶段。ABCD已经分好，个人任务按实施顺序连续编号，先读[第二阶段任务单](phases/PHASE_02.md)。

| 角色 | 按顺序完成 | 数量 |
|---|---|---|
| A | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 3 |
| B | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 4 |
| C | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30) → [C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 |
| D | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) → [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) → [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) → [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) → [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 5 |

1. 接受仓库邀请，按ENVIRONMENT安装Git和指定.NET SDK并clone。
2. 读根/模块AGENTS、CONTRACTS、自己的docs/members说明与对应Issue；运行doctor -Member 本角色 -Verify并记录真实结果。
3. 组长通知开工后，更新main，用start-phase.ps1（只填角色/阶段）开本人阶段分支并回复“分支已建好”；全员建好前不合并PR。
4. 在该分支连续完成本阶段所有卡，跑verify，写个人handoff，提交一个阶段PR。
5. A↔C、B↔D审查，公共契约另需B/C/D确认。全部审查合并、main CI成功后才统一进入下一阶段。

同一人下一张卡不用等上一张先合并。只做当前第2阶段；采用已合并A-03公共契约，不复制DTO。姓名/账号表暂空不影响既有角色分工，真人验机仍须本人完成。
完整顺序见[阶段清单](phases/README.md)，Git操作见[简明协作说明](GITHUB_WORKFLOW.md)。代码仍是Mock起始基线，完整产品要通过A-14后再交付演示。
