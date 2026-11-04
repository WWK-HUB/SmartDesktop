# 完整产品工作分解

本清单共54项：3项开工准备、45项必需产品开发/验收、3项交付演示、3项可选AI。
原19个Issue保留编号并细化，新增35项。任务源为task-cards.json，版本见backlog-meta.json。

**目标是Windows 11 x64单显示器上的完整P0+P1工具，不停在第一版或Mock演示。**
全部必需产品任务最终汇入[ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)；REL交付演示只能在它通过后进行。
AI/P2有具体任务但不阻塞必需产品。实际姓名、assignee、日期仍待TEAM-01/02补充。

读[完整计划](../PLAN.md)、[需求覆盖表](COVERAGE.md)、[维护方式](MAINTENANCE.md)。
依赖是最终完成前置，允许使用Mock先写独立部分；关闭卡仍须真实实现/证据。

## M0 开工与环境

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [TEAM-01 确认角色、邀请成员并共同确认契约](https://github.com/WWK-HUB/SmartDesktop/issues/1) | 组长 | A,B,C,D / A,B,C,D | P0 | 无 |
| [TEAM-02 补充课程要求并确定里程碑日期](https://github.com/WWK-HUB/SmartDesktop/issues/2) | 组长 | A,B,C,D / A,B,C,D | P0 | 无 |
| [TEAM-03 四人各自验机并练习分支与 PR](https://github.com/WWK-HUB/SmartDesktop/issues/3) | 组长 | A,B,C,D / A,B,C,D | P0 | [TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1) |

## M1 基础模块开发

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [A-01 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | A | B,C / C | P0 | 无 |
| [A-02 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | A | C,D / C | P0 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) |
| [B-01 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | B | A / D | P0 | 无 |
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | C | A / A | P0 | 无 |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | C | B / A | P0 | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) |
| [CON-01 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | A | B,C,D / B,C,D | P0 | [TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1) |
| [D-01 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | D | B / B | P0 | 无 |
| [D-02 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | D | A,B,C / B | P0 | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) |

## M2 原生整理闭环

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [A-03 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | A | B,D / C | P0 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/5) |
| [B-02 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | B | D,A / D | P0 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)、[D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) |
| [B-03 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | B | D,A / D | P0 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) |
| [INT-01 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | A | B,C,D / B,D | P0 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) |
| [QA-01 完成原生闭环 T01–T16/G1/G2 回归（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/17) | B | A,C,D / D | P0 | [INT-01](https://github.com/WWK-HUB/SmartDesktop/issues/16) |

## M3 完整功能集成

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [A-04 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | A | C,D / C | P1 | [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) |
| [A-05 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | A | C,D / C | P0 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) |
| [A-06 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | A | B,D / C | P1 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20) |
| [A-07 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | A | B,C,D / C | P0 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) |
| [A-08 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | A | B,D / C | P0 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/28) |
| [B-04 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | B | A,D / D | P0 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) |
| [B-05 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | B | A,C / D | P0 | [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26) |
| [B-06 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | B | A,D / D | P0 | [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) |
| [B-07 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | B | D,A / D | P0 | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | C | A,D / A | P1 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) |
| [C-04 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | C | A,D / A | P0 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) |
| [C-05 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | C | B / A | P0 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | C | A / A | P0 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20) |
| [D-03 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | D | A,B / B | P1 | 无 |
| [D-04 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | D | A,C / B | P0 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) |
| [D-05 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | D | A,B / B | P0 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20) |
| [D-06 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | D | A,B / B | P1 | [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26) |
| [D-07 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | D | A,B / B | P0 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) |
| [D-08 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | D | B / B | P0 | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) |
| [INT-02 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | A | B,C,D / B,D | P0 | [INT-01](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/29)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/31)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) |
| [INT-03 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | A | B,D / B | P0 | [INT-02](https://github.com/WWK-HUB/SmartDesktop/issues/38) |
| [INT-04 验证安装后重启与多会话连续使用的完整闭环](https://github.com/WWK-HUB/SmartDesktop/issues/40) | B | A,D / D | P0 | [INT-03](https://github.com/WWK-HUB/SmartDesktop/issues/39) |

## M4 候选包与质量验证

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [PKG-01 制作 Windows x64 自包含产品候选包](https://github.com/WWK-HUB/SmartDesktop/issues/41) | D | A / B | P0 | [INT-04](https://github.com/WWK-HUB/SmartDesktop/issues/40) |
| [PKG-02 完成无开发环境的部署、卸载和更新回退验证](https://github.com/WWK-HUB/SmartDesktop/issues/42) | B | A,D / C | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) |
| [PKG-03 固化与测试证据一致的最终候选产物](https://github.com/WWK-HUB/SmartDesktop/issues/43) | D | A,B / C | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[PKG-02](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[QA-07](https://github.com/WWK-HUB/SmartDesktop/issues/48) |
| [QA-02 在完整候选包上组织真实 3–5 人可用性走查](https://github.com/WWK-HUB/SmartDesktop/issues/18) | C | A,D / B | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[QA-03](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| [QA-03 执行完整功能与键盘/DPI交互验收](https://github.com/WWK-HUB/SmartDesktop/issues/44) | A | B,C,D / C | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/24) |
| [QA-04 实测并修复扫描、规划和资源性能问题](https://github.com/WWK-HUB/SmartDesktop/issues/45) | C | A,B,D / B | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/31)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26) |
| [QA-05 审计离线、隐私、文件边界与零写入阻断](https://github.com/WWK-HUB/SmartDesktop/issues/46) | B | A,D / C | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) |
| [QA-06 完成长时间运行、资源释放和故障恢复验证](https://github.com/WWK-HUB/SmartDesktop/issues/47) | D | A,B / B | P0 | [PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) |
| [QA-07 关闭产品阻断缺陷并完成修复回归](https://github.com/WWK-HUB/SmartDesktop/issues/48) | C | A,B,D / A | P0 | [QA-01](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[QA-02](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[QA-03](https://github.com/WWK-HUB/SmartDesktop/issues/44)、[QA-04](https://github.com/WWK-HUB/SmartDesktop/issues/45)、[QA-05](https://github.com/WWK-HUB/SmartDesktop/issues/46)、[QA-06](https://github.com/WWK-HUB/SmartDesktop/issues/47)、[PKG-02](https://github.com/WWK-HUB/SmartDesktop/issues/42) |

## M5 完整产品验收

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [ACC-01 验收完整可用桌面整理产品后才允许课程交付](https://github.com/WWK-HUB/SmartDesktop/issues/49) | A | B,C,D / B,C,D | P0 | [TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1)、[TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3)、[INT-04](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[PKG-03](https://github.com/WWK-HUB/SmartDesktop/issues/43) |

## M6 交付与演示

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [REL-01 产品验收后整理课程报告与用户交付文档](https://github.com/WWK-HUB/SmartDesktop/issues/19) | A | C,D / B | P0 | [TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2)、[ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49) |
| [REL-02 在已验收产品上制作演示与答辩材料](https://github.com/WWK-HUB/SmartDesktop/issues/50) | C | A,B,D / A | P0 | [ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)、[REL-01](https://github.com/WWK-HUB/SmartDesktop/issues/19) |
| [REL-03 完成源码、产物、文档与证据的最终移交](https://github.com/WWK-HUB/SmartDesktop/issues/51) | A | B,C,D / D | P0 | [ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)、[REL-01](https://github.com/WWK-HUB/SmartDesktop/issues/19)、[REL-02](https://github.com/WWK-HUB/SmartDesktop/issues/50) |

## M7 AI可选扩展

| 任务 | 主责 | 协作 / 审查 | 优先级 | 验收依赖 |
|---|---|---|---|---|
| [AI-01 可选：设计并实现AI授权、配置和提供方适配边界](https://github.com/WWK-HUB/SmartDesktop/issues/52) | A | C,D / B | P2 | [CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) |
| [AI-02 可选：实现结构化AI分类建议与离线降级](https://github.com/WWK-HUB/SmartDesktop/issues/53) | C | A,D / B | P2 | [AI-01](https://github.com/WWK-HUB/SmartDesktop/issues/52)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/30) |
| [AI-03 可选：自然语言转布局参数并进入普通预览确认链](https://github.com/WWK-HUB/SmartDesktop/issues/54) | C | A / B | P2 | [AI-01](https://github.com/WWK-HUB/SmartDesktop/issues/52)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/21) |

每卡具体产出和完成标准见Issue或task-cards.json。不得把发布任务、CI绿灯、Mock成功当成产品已完成。
