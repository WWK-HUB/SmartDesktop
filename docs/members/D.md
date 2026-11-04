# D 完整开发责任

先读根/模块AGENTS、CONTRACTS、ADR-0001/0002、PLAN和当前Issue。

在Storage/Zones优先完成可靠快照/索引/模板，再完成设置/规则保存、诊断日志、显式历史删除、升级回退与真实视觉层。不能只交最小原型。

日常测试：Storage.Tests；Zones使用Windows集成与G3记录。测试注入临时根目录。另主责自包含包和产物固化，G3失败应隐藏并修复，不把Native中间结果冒充完整双模式。

## 主责任务

| 任务 | 类型 / 阶段 | 协作 | 审查 |
|---|---|---|---|
| [D-01 实现可核验的 JSON 快照存储](https://github.com/WWK-HUB/SmartDesktop/issues/13) | 必需产品 / M1 基础模块开发 | B | B |
| [D-02 实现快照历史、索引与模板接口](https://github.com/WWK-HUB/SmartDesktop/issues/14) | 必需产品 / M1 基础模块开发 | A,B,C | B |
| [D-03 验证 Zones B1 视觉原型与 G3](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 必需产品 / M3 完整功能集成 | A,B | B |
| [D-04 实现设置、用户规则和人工覆盖的持久化](https://github.com/WWK-HUB/SmartDesktop/issues/33) | 必需产品 / M3 完整功能集成 | A,C | B |
| [D-05 实现本地诊断日志、traceId关联与脱敏轮转](https://github.com/WWK-HUB/SmartDesktop/issues/34) | 必需产品 / M3 完整功能集成 | A,B | B |
| [D-06 完成真实 Zones 的长期生命周期和环境变化降级](https://github.com/WWK-HUB/SmartDesktop/issues/35) | 必需产品 / M3 完整功能集成 | A,B | B |
| [D-07 完成历史快照的显式删除、保留与磁盘异常处理](https://github.com/WWK-HUB/SmartDesktop/issues/36) | 必需产品 / M3 完整功能集成 | A,B | B |
| [D-08 完成数据版本升级、备份恢复与索引重建](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 必需产品 / M3 完整功能集成 | B | B |
| [PKG-01 制作 Windows x64 自包含产品候选包](https://github.com/WWK-HUB/SmartDesktop/issues/41) | 必需产品 / M4 候选包与质量验证 | A | B |
| [PKG-03 固化与测试证据一致的最终候选产物](https://github.com/WWK-HUB/SmartDesktop/issues/43) | 必需产品 / M4 候选包与质量验证 | A,B | C |
| [QA-06 完成长时间运行、资源释放和故障恢复验证](https://github.com/WWK-HUB/SmartDesktop/issues/47) | 必需产品 / M4 候选包与质量验证 | A,B | B |

## 协作与交接

协作任务：[TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1)、[TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2)、[TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[INT-01](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[QA-01](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/29)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[INT-02](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[INT-03](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[INT-04](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[PKG-02](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[QA-02](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[QA-03](https://github.com/WWK-HUB/SmartDesktop/issues/44)、[QA-04](https://github.com/WWK-HUB/SmartDesktop/issues/45)、[QA-05](https://github.com/WWK-HUB/SmartDesktop/issues/46)、[QA-07](https://github.com/WWK-HUB/SmartDesktop/issues/48)、[ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)、[REL-01](https://github.com/WWK-HUB/SmartDesktop/issues/19)、[REL-02](https://github.com/WWK-HUB/SmartDesktop/issues/50)、[REL-03](https://github.com/WWK-HUB/SmartDesktop/issues/51)、[AI-01](https://github.com/WWK-HUB/SmartDesktop/issues/52)、[AI-02](https://github.com/WWK-HUB/SmartDesktop/issues/53)。

每张Issue有具体产出/依赖/完成条件。可用Mock先做独立部分，最终关闭时满足真实依赖。
提交前全仓verify，更新handoff，说明是否Mock/实机/候选包证据，不代签真人测试。
接口或其他成员归属目录变动先协作，不绕过CON-01。完整版本必须通过ACC-01后再交付演示。
