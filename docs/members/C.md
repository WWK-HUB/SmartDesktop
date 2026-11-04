# C 完整开发责任

先读根/模块AGENTS、CONTRACTS、ADR-0001/0002、PLAN和当前Issue。

在Planning实现通用离线规则与确定性布局，人工优先、固定/未知项占位、矩形区域和锁定冲突均可解释。不能硬编码黄金夹具输出冒充算法。

日常测试：Planning.Tests。另主责完整包的性能、真人UAT与缺陷闭环；AI-02/03为P2可选，真实调用需要已有明确授权。

## 主责任务

| 任务 | 类型 / 阶段 | 协作 | 审查 |
|---|---|---|---|
| [C-01 实现离线规则分类和人工优先级](https://github.com/WWK-HUB/SmartDesktop/issues/10) | 必需产品 / M1 基础模块开发 | A | A |
| [C-02 实现确定性矩形布局与阻断规则](https://github.com/WWK-HUB/SmartDesktop/issues/11) | 必需产品 / M1 基础模块开发 | B | A |
| [C-03 实现自定义区域、类别次序与锁定模板](https://github.com/WWK-HUB/SmartDesktop/issues/12) | 必需产品 / M3 完整功能集成 | A,D | A |
| [C-04 完成用户规则与人工覆盖的跨会话语义](https://github.com/WWK-HUB/SmartDesktop/issues/30) | 必需产品 / M3 完整功能集成 | A,D | A |
| [C-05 完善布局通用性、确定性和极端输入约束](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 必需产品 / M3 完整功能集成 | B | A |
| [C-06 完成布局差异、移动数量和阻断原因的准确输出](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 必需产品 / M3 完整功能集成 | A | A |
| [QA-02 在完整候选包上组织真实 3–5 人可用性走查](https://github.com/WWK-HUB/SmartDesktop/issues/18) | 必需产品 / M4 候选包与质量验证 | A,D | B |
| [QA-04 实测并修复扫描、规划和资源性能问题](https://github.com/WWK-HUB/SmartDesktop/issues/45) | 必需产品 / M4 候选包与质量验证 | A,B,D | B |
| [QA-07 关闭产品阻断缺陷并完成修复回归](https://github.com/WWK-HUB/SmartDesktop/issues/48) | 必需产品 / M4 候选包与质量验证 | A,B,D | A |
| [REL-02 在已验收产品上制作演示与答辩材料](https://github.com/WWK-HUB/SmartDesktop/issues/50) | 产品之后的交付/演示 / M6 交付与演示 | A,B,D | A |
| [AI-02 可选：实现结构化AI分类建议与离线降级](https://github.com/WWK-HUB/SmartDesktop/issues/53) | P2可选扩展 / M7 AI可选扩展 | A,D | B |
| [AI-03 可选：自然语言转布局参数并进入普通预览确认链](https://github.com/WWK-HUB/SmartDesktop/issues/54) | P2可选扩展 / M7 AI可选扩展 | A | B |

## 协作与交接

协作任务：[TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1)、[TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2)、[TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3)、[A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[CON-01](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[INT-01](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[QA-01](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)、[INT-02](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[QA-03](https://github.com/WWK-HUB/SmartDesktop/issues/44)、[ACC-01](https://github.com/WWK-HUB/SmartDesktop/issues/49)、[REL-01](https://github.com/WWK-HUB/SmartDesktop/issues/19)、[REL-03](https://github.com/WWK-HUB/SmartDesktop/issues/51)、[AI-01](https://github.com/WWK-HUB/SmartDesktop/issues/52)。

每张Issue有具体产出/依赖/完成条件。可用Mock先做独立部分，最终关闭时满足真实依赖。
提交前全仓verify，更新handoff，说明是否Mock/实机/候选包证据，不代签真人测试。
接口或其他成员归属目录变动先协作，不绕过CON-01。完整版本必须通过ACC-01后再交付演示。
