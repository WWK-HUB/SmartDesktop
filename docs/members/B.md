# B 完整开发责任

先读根/模块AGENTS、CONTRACTS、ADR-0001/0002、PLAN和当前Issue。

在Shell.Windows完成只读探针→单图标→混合批量→严格历史恢复→环境变化→串行STA/超时诊断。真实写入先用已授权隔离环境，不改成员日常桌面。

测试入口：Windows.IntegrationTests和G1/G2手动记录。生产入口目前未实现。持久身份、像素/DIP、写前快照、写后逐项回读和未知结果不能放宽。

## 主责任务

| 任务 | 类型 / 阶段 | 协作 | 审查 |
|---|---|---|---|
| [B-01 实现只读 Shell probe 与 G1 扫描校准](https://github.com/WWK-HUB/SmartDesktop/issues/7) | 必需产品 / M1 基础模块开发 | A | D |
| [B-02 验证单图标执行、回读和串行超时控制](https://github.com/WWK-HUB/SmartDesktop/issues/8) | 必需产品 / M2 原生整理闭环 | D,A | D |
| [B-03 实现严格身份匹配的恢复预览与恢复](https://github.com/WWK-HUB/SmartDesktop/issues/9) | 必需产品 / M2 原生整理闭环 | D,A | D |
| [QA-01 完成原生闭环 T01–T16/G1/G2 回归（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/17) | 必需产品 / M2 原生整理闭环 | A,C,D | D |
| [B-04 完成 Explorer、显示环境和图标变化的状态失效机制](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 必需产品 / M3 完整功能集成 | A,D | D |
| [B-05 完善批量执行、坐标边界和逐项失败报告](https://github.com/WWK-HUB/SmartDesktop/issues/27) | 必需产品 / M3 完整功能集成 | A,C | D |
| [B-06 完成串行 STA、超时诊断及未知写入的解锁条件](https://github.com/WWK-HUB/SmartDesktop/issues/28) | 必需产品 / M3 完整功能集成 | A,D | D |
| [B-07 完成跨应用会话恢复与身份/环境边界验证](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 必需产品 / M3 完整功能集成 | D,A | D |
| [INT-04 验证安装后重启与多会话连续使用的完整闭环](https://github.com/WWK-HUB/SmartDesktop/issues/40) | 必需产品 / M3 完整功能集成 | A,D | D |
| [PKG-02 完成无开发环境的部署、卸载和更新回退验证](https://github.com/WWK-HUB/SmartDesktop/issues/42) | 必需产品 / M4 候选包与质量验证 | A,D | C |
| [QA-05 审计离线、隐私、文件边界与零写入阻断](https://github.com/WWK-HUB/SmartDesktop/issues/46) | 必需产品 / M4 候选包与质量验证 | A,D | C |

## 协作与交接

协作任务：[TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1)、[TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2)、[TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3)、[A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[A-03](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[INT-01](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/31)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37)、[INT-02](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[INT-03](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[PKG-03](https://github.com/WWK-HUB/SmartDesktop/issues/43)、[QA-03](https://github.com/WWK-HUB/SmartDesktop/issues/44)、[QA-04](https://github.com/WWK-HUB/SmartDesktop/issues/45)、[QA-06](https://github.com/WWK-HUB/SmartDesktop/issues/47)、[QA-07](https://github.com/WWK-HUB/SmartDesktop/issues/48)、[ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)、[REL-02](https://github.com/WWK-HUB/SmartDesktop/issues/50)、[REL-03](https://github.com/WWK-HUB/SmartDesktop/issues/51)。

每张Issue有具体产出/依赖/完成条件。可用Mock先做独立部分，最终关闭时满足真实依赖。
提交前全仓verify，更新handoff，说明是否Mock/实机/候选包证据，不代签真人测试。
接口或其他成员归属目录变动先协作，不绕过CON-01。完整版本必须通过ACC-01后再交付演示。
