# A 完整开发责任

先读根/模块AGENTS、CONTRACTS、ADR-0001/0002、PLAN和当前Issue。

在App/Application完成七页面、规则/模板/设置编辑、视觉模式语义与生命周期。跨模块联调由A协调，B/C/D提供真实适配器并共同验证。现有WPF只是脚手架。

本模块日常测试：`dotnet test tests/SmartDesktop.App.Tests`；启动开发演示：`scripts/start-demo.ps1`。当前默认Mock是事实，交付构建默认真实模式由INT-03实现，不提前假装已经接入。

## 主责任务

| 任务 | 类型 / 阶段 | 协作 | 审查 |
|---|---|---|---|
| [A-01 实现扫描与预览的正式 WPF 页面](https://github.com/WWK-HUB/SmartDesktop/issues/4) | 必需产品 / M1 基础模块开发 | B,C | C |
| [A-02 接通人工分类、模板与计划失效的数据流](https://github.com/WWK-HUB/SmartDesktop/issues/5) | 必需产品 / M1 基础模块开发 | C,D | C |
| [CON-01 补齐设置、规则、诊断与视觉状态的共同契约](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 必需产品 / M1 基础模块开发 | B,C,D | B,C,D |
| [A-03 完善结果、历史恢复与异常七状态](https://github.com/WWK-HUB/SmartDesktop/issues/6) | 必需产品 / M2 原生整理闭环 | B,D | C |
| [INT-01 集成真实 Native 整理闭环（中间检查点）](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 必需产品 / M2 原生整理闭环 | B,C,D | B,D |
| [A-04 完成自定义模板、类别区域与图标锁定界面](https://github.com/WWK-HUB/SmartDesktop/issues/21) | 必需产品 / M3 完整功能集成 | C,D | C |
| [A-05 完成设置与用户规则编辑、保存和重启恢复界面](https://github.com/WWK-HUB/SmartDesktop/issues/22) | 必需产品 / M3 完整功能集成 | C,D | C |
| [A-06 完成 Native/Zones 双模式和纯视觉显隐流程](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 必需产品 / M3 完整功能集成 | B,D | C |
| [A-07 完善七页面可用性、键盘操作和所有错误提示](https://github.com/WWK-HUB/SmartDesktop/issues/24) | 必需产品 / M3 完整功能集成 | B,C,D | C |
| [A-08 完成单实例、退出释放和写入中的应用生命周期](https://github.com/WWK-HUB/SmartDesktop/issues/25) | 必需产品 / M3 完整功能集成 | B,D | C |
| [INT-02 集成全部产品功能：规则/模板/锁定/设置/Zones](https://github.com/WWK-HUB/SmartDesktop/issues/38) | 必需产品 / M3 完整功能集成 | B,C,D | B,D |
| [INT-03 完成生产启动配置并分离开发 Mock 模式](https://github.com/WWK-HUB/SmartDesktop/issues/39) | 必需产品 / M3 完整功能集成 | B,D | B |
| [QA-03 执行完整功能与键盘/DPI交互验收](https://github.com/WWK-HUB/SmartDesktop/issues/44) | 必需产品 / M4 候选包与质量验证 | B,C,D | C |
| [ACC-01 验收完整可用桌面整理产品后才允许课程交付](https://github.com/WWK-HUB/SmartDesktop/issues/49) | 必需产品 / M5 完整产品验收 | B,C,D | B,C,D |
| [REL-01 产品验收后整理课程报告与用户交付文档](https://github.com/WWK-HUB/SmartDesktop/issues/19) | 产品之后的交付/演示 / M6 交付与演示 | C,D | B |
| [REL-03 完成源码、产物、文档与证据的最终移交](https://github.com/WWK-HUB/SmartDesktop/issues/51) | 产品之后的交付/演示 / M6 交付与演示 | B,C,D | D |
| [AI-01 可选：设计并实现AI授权、配置和提供方适配边界](https://github.com/WWK-HUB/SmartDesktop/issues/52) | P2可选扩展 / M7 AI可选扩展 | C,D | B |

## 协作与交接

协作任务：[TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1)、[TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2)、[TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3)、[B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)、[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[QA-01](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/29)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)、[INT-04](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[PKG-01](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[PKG-02](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[PKG-03](https://github.com/WWK-HUB/SmartDesktop/issues/43)、[QA-02](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[QA-04](https://github.com/WWK-HUB/SmartDesktop/issues/45)、[QA-05](https://github.com/WWK-HUB/SmartDesktop/issues/46)、[QA-06](https://github.com/WWK-HUB/SmartDesktop/issues/47)、[QA-07](https://github.com/WWK-HUB/SmartDesktop/issues/48)、[REL-02](https://github.com/WWK-HUB/SmartDesktop/issues/50)、[AI-02](https://github.com/WWK-HUB/SmartDesktop/issues/53)、[AI-03](https://github.com/WWK-HUB/SmartDesktop/issues/54)。

每张Issue有具体产出/依赖/完成条件。可用Mock先做独立部分，最终关闭时满足真实依赖。
提交前全仓verify，更新handoff，说明是否Mock/实机/候选包证据，不代签真人测试。
接口或其他成员归属目录变动先协作，不绕过CON-01。完整版本必须通过ACC-01后再交付演示。
