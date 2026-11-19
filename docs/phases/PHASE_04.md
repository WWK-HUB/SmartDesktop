# 第四阶段任务单

当前开启第四阶段，A 依次完成 A-10～A-12。第三阶段代码已合入；#28 的隔离实机和角色审查仍待补齐。

本阶段由 A 实现，B、C、D 按卡审查与协作。

| 角色 | 本阶段任务 |
|---|---|
| A | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) |
| B、C、D | 审查与协作 |

A-10 处理单实例、关闭与资源释放，A-11 接通真实适配器、偏好、模板、历史和视觉，A-12 分离生产启动与开发 Mock。使用已合入的 B-07 与 D-06；公共契约、共享夹具和依赖按原规则管理。

更新 main 后运行 `scripts/start-phase.ps1 -Role A -Phase 4`。在 `phase/04-a` 连续完成三项，运行 `scripts/verify.ps1` 并提交一个功能 PR。A-10 由 C 审，A-11 由 B/D 审，A-12 由 B 审。交接记录每项实际验证。

本阶段按负责人指令开启。第三阶段的 #80/#82 代码已合入，原审查与基线记录差异照实保留。#28 继续跟踪 B-07 的实机与角色审查；A-09 的隔离实机链在 A-11 联调中补证。真实桌面写入和 G3 只在明确授权的独立测试账号或 VM 执行。日常桌面上不移动图标、不改系统设置、不重启 Explorer。

开发代码合入且 main CI 通过后记录开发基线。实机验收、专项回归、候选包、A-14 与交付依计划另行安排。
