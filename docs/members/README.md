# ABCD个人任务

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

AI 独立扩展的新基线见 [ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)（2026-11-22），关联 A-17/C-11/C-12。此轮仅修订需求和验收；原角色/阶段表保留，后续实现同时覆盖 O/A 配置、桌面名称/路径知情授权、全桌面按需建议及普通执行恢复链，不用其他成员退出推定真人审查通过。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

当前开启第四阶段，A 依次完成 A-10～A-12。第三阶段代码已合入；#28 的隔离实机和角色审查仍待补齐。

| 角色 | 本阶段任务 |
|---|---|
| A | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) |
| B、C、D | 审查与协作 |

每人只需读自己的[A](A.md) / [B](B.md) / [C](C.md) / [D](D.md)说明，按当前阶段顺序做。个人编号在当前开发阶段连续递增；Issue的GitHub#数字不变。
先看[第四阶段任务单](../phases/PHASE_04.md)；当前4个开发阶段见[阶段清单](../phases/README.md)。一人一个阶段分支和PR，全部审查合并、main CI通过后才进入下一阶段。
