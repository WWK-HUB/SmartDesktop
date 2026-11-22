# 当前开发任务（33项）

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

成员与Agent开工先看[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

[GitHub当前开发清单](https://github.com/WWK-HUB/SmartDesktop/issues?q=is%3Aissue%20is%3Aopen%20label%3Ascope%3Adevelopment) · [组长流程](../team/LEADER_WORKFLOW.md) · [暂缓任务](DEFERRED.md)

当前只安排第1～4阶段，scope:development共33项；stage:current仅表示已开启的第2阶段14项。每阶段全体审查合并且main CI通过后再进入下一阶段。同角色同阶段连续做，无需逐卡等合并。
task-cards.json保留54项完整需求来源：33项当前开发、18项暂缓、3项TEAM准备。当前开发筛选不包含后两类，保留原Issue编号、链接与真实进度，不假装完成。

| Issue | 阶段 | 主责 |
|---|---|---|
| [A-01 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | 1 | A |
| [A-02 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | 1 | A |
| [A-03 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 1 | A |
| [B-01 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | 1 | B |
| [B-02 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 1 | B |
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | 1 | C |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | 1 | C |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | 1 | C |
| [C-04 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 1 | C |
| [D-01 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | 1 | D |
| [D-02 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | 1 | D |
| [D-03 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 1 | D |
| [A-04 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | 2 | A |
| [A-05 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | 2 | A |
| [A-06 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 2 | A |
| [B-03 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | 2 | B |
| [B-04 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | 2 | B |
| [B-05 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | 2 | B |
| [B-06 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 2 | B |
| [C-05 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | 2 | C |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 2 | C |
| [D-04 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | 2 | D |
| [D-05 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | 2 | D |
| [D-06 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | 2 | D |
| [D-07 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | 2 | D |
| [D-08 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 2 | D |
| [A-07 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | 3 | A |
| [A-08 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | 3 | A |
| [A-09 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 3 | A |
| [B-07 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 3 | B |
| [A-10 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | 4 | A |
| [A-11 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | 4 | A |
| [A-12 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | 4 | A |
