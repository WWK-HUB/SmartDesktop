# 暂缓任务（不属于当前开发流程）

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22：A-17/C-11/C-12 的新需求与验收已按 [ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)修订，O/A 双协议与授权后的名称/路径发送均进入 AI 扩展基线。本轮为基线修订，不将上述卡标为已实现，也不自动开启本表其他任务；机器计划中的 deferred 状态保留。

原第4阶段B-08为专项回归测试，与原第5阶段以后任务一并暂缓，共18项。这里只保存需求，不规定开工阶段；不自动在第4阶段后启动。后续由组长按实际开发结果重新安排测试、缺陷修复、打包、验收及交付，不沿用旧阶段号。

[GitHub暂缓筛选](https://github.com/WWK-HUB/SmartDesktop/issues?q=is%3Aissue%20label%3Ascope%3Adeferred)。Issue编号/URL、验收标准和真实状态保留，标签为scope:deferred、stage:deferred，无phase标签。既有任务未实施不应假关为已完成。
完整产品仍须经过原有质量/产物工作和A-14验收才可进入交付；本次只是收敛当前执行范围，未降低最终需求。

| 原任务 | 主责 | 保留原因 |
|---|---|---|
| [B-08 完成原生闭环 T01–T16/G1/G2 回归（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/17) | B | 专项验证、打包或验收，后续再排 |
| [B-09 验证安装后重启与多会话连续使用的完整闭环](https://github.com/WWK-HUB/SmartDesktop/issues/40) | B | 专项验证、打包或验收，后续再排 |
| [D-09 制作 Windows x64 自包含产品候选包](https://github.com/WWK-HUB/SmartDesktop/issues/41) | D | 专项验证、打包或验收，后续再排 |
| [A-13 执行完整功能与键盘/DPI交互验收](https://github.com/WWK-HUB/SmartDesktop/issues/44) | A | 专项验证、打包或验收，后续再排 |
| [B-10 完成无开发环境的部署、卸载和更新回退验证](https://github.com/WWK-HUB/SmartDesktop/issues/42) | B | 专项验证、打包或验收，后续再排 |
| [B-11 审计离线、隐私、文件边界与零写入阻断](https://github.com/WWK-HUB/SmartDesktop/issues/46) | B | 专项验证、打包或验收，后续再排 |
| [C-07 实测扫描、规划和资源性能并登记缺陷](https://github.com/WWK-HUB/SmartDesktop/issues/45) | C | 专项验证、打包或验收，后续再排 |
| [D-10 完成长时间运行、资源释放和故障恢复验证](https://github.com/WWK-HUB/SmartDesktop/issues/47) | D | 专项验证、打包或验收，后续再排 |
| [C-08 在完整候选包上组织真实 3–5 人可用性走查](https://github.com/WWK-HUB/SmartDesktop/issues/18) | C | 专项验证、打包或验收，后续再排 |
| [C-09 关闭产品阻断缺陷并完成修复回归](https://github.com/WWK-HUB/SmartDesktop/issues/48) | C | 专项验证、打包或验收，后续再排 |
| [D-11 固化与测试证据一致的最终候选产物](https://github.com/WWK-HUB/SmartDesktop/issues/43) | D | 专项验证、打包或验收，后续再排 |
| [A-14 验收完整可用桌面整理产品后才允许课程交付](https://github.com/WWK-HUB/SmartDesktop/issues/49) | A | 专项验证、打包或验收，后续再排 |
| [A-15 产品验收后整理课程报告与用户交付文档](https://github.com/WWK-HUB/SmartDesktop/issues/19) | A | 展示/文档/交付，后续再排 |
| [C-10 在已验收产品上制作演示与答辩材料](https://github.com/WWK-HUB/SmartDesktop/issues/50) | C | 展示/文档/交付，后续再排 |
| [A-16 完成源码、产物、文档与证据的最终移交](https://github.com/WWK-HUB/SmartDesktop/issues/51) | A | 展示/文档/交付，后续再排 |
| [A-17 可选：实现用户自配O/A模型、桌面元数据知情授权与连接适配](https://github.com/WWK-HUB/SmartDesktop/issues/52) | 组长 | ADR-0005已修订基线，运行时待实现 |
| [C-11 可选：实现按用户需求的全桌面AI分类、差异采纳与离线降级](https://github.com/WWK-HUB/SmartDesktop/issues/53) | 组长 | ADR-0005已修订基线，运行时待实现 |
| [C-12 可选：实现自然语言按需布局及智能整理预览执行恢复闭环](https://github.com/WWK-HUB/SmartDesktop/issues/54) | 组长 | ADR-0005已修订基线，运行时待实现 |


TEAM-01～03是独立准备事项，不计入33项开发流程；真实访问权限、成员环境仍须本人落实，未知姓名/日期继续待填。当前每项功能自检、审查及必要G1/G2/G3不属于这里暂缓的专项测试。
