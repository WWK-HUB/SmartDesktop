# 完整产品需求与任务覆盖

2026-11-22 AI 独立开发规则以 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

2026-11-22 AI 增补见 [ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)：A-17/#52 覆盖 O/A 地址/模型/密钥配置、用户同意和路径元数据；C-11/#53 覆盖全桌面按需求分类与差异采纳；C-12/#54 覆盖自然语言布局及普通预览确认链。对应 FR-02/05/09/12 与 NFR-01/03，需求已决定，运行时与真实服务验收待实现后核验。

本页为完整需求追溯，不是当前派工表。当前只执行[成员阶段安排](../phases/MEMBER_ISSUE_SCHEDULE.md)中的33项，其余任务按[暂缓清单](DEFERRED.md)后续再排。

本表对照[原始V2.0文本](../design/V2.0-extracted.md)，只表达已分配责任，不表示功能已实现。
45项必需产品任务全部可沿依赖到达[A-14](https://github.com/WWK-HUB/SmartDesktop/issues/49)；课程REL任务均在其后；AI/P2独立。
未给原设计另造一套FR/T/G编号，下面“补充方面”是完整交付的工作项名称。

## 原设计需求

| 需求 | 实现/责任任务 | 集成/检查任务 |
|---|---|---|
| FR-01 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-02 | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10)、[A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-03 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-04 | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-05 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-06 | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-07 | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-08 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-09 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-10 | [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) | [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-11 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) | [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) |
| FR-12 | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) | [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16)、[A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)、[A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44)、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46) |
| NFR-01 | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46) |
| NFR-02 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)、[A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17) |
| NFR-03 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) | [B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46) |
| NFR-04 | [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26)、[D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)、[D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) | [D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47) |
| NFR-05 | [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20)、[D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13)、[D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14)、[B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29)、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)、[D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)、[D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46)、[D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47) |
| NFR-06 | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4)、[A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6)、[B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)、[A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22)、[A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)、[A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24)、[A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25)、[B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27)、[B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28)、[C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32)、[D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17)、[A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)、[B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)、[D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47) |

## 完整交付补充方面

| 方面 | 主责任务（含必要联调/检查） |
|---|---|
| 真实全量扫描 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)（B） |
| 像素/格点校准 | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7)（B） |
| 离线规则分类 | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10)（C） |
| 人工修正 | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5)（A）、[C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30)（C） |
| 确定性布局 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)（C） |
| 固定/未知项占位 | [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11)（C） |
| 受控真实执行 | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)（B） |
| 逐项回读 | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8)（B） |
| 落盘快照与复读 | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13)（D） |
| 严格身份恢复 | [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9)（B） |
| 自定义模板/区域/次序 | [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)（C） |
| 模板编辑入口 | [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)（A） |
| 图标锁定 | [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21)（A）、[C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12)（C） |
| 模式切换与纯视觉显隐 | [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23)（A） |
| 真实Zones/G3 | [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15)（D） |
| Zones环境降级/释放 | [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35)（D） |
| 设置保存与启动加载 | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)（D） |
| 规则/人工覆盖跨会话 | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30)（C）、[D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33)（D） |
| 诊断/脱敏日志 | [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)（D） |
| Explorer/显示变化失效 | [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26)（B） |
| 未知写入/STA诊断 | [B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28)（B） |
| 历史跨应用会话恢复 | [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29)（B） |
| 快照保留/显式删除 | [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36)（D） |
| 数据升级/索引恢复 | [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37)（D） |
| 多实例和退出控制 | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25)（A） |
| 完整页面与键盘/DPI | [A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24)（A） |
| 全部真实模块接入 | [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38)（A） |
| 生产模式启动 | [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)（A） |
| 重启连续使用 | [B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40)（B） |
| 完整功能候选包验收 | [A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44)（A） |
| 扫描/规划/资源性能 | [C-07](https://github.com/WWK-HUB/SmartDesktop/issues/45)（C） |
| 隐私/最小数据 | [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34)（D）、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46)（B） |
| 离线使用 | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10)（C）、[A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39)（A）、[B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46)（B） |
| 持续运行稳定性 | [D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47)（D） |
| 真实3–5人UAT | [C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18)（C） |
| 缺陷修复闭环 | [C-09](https://github.com/WWK-HUB/SmartDesktop/issues/48)（C） |
| 无需SDK的自包含包 | [D-09](https://github.com/WWK-HUB/SmartDesktop/issues/41)（D） |
| 干净Windows部署 | [B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)（B） |
| 卸载与用户数据边界 | [B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)（B） |
| 版本/数据回退 | [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37)（D）、[B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)（B） |
| 最终包哈希/版本/源码对应 | [D-11](https://github.com/WWK-HUB/SmartDesktop/issues/43)（D） |

## 测试与产品门槛

- T01～T06：C-01、C-02、C-03、C-04、C-05与B-08、A-13，覆盖真实规则、布局、优先级和占位，不只测夹具。
- T07～T10：A-01、A-02、A-04、A-06、A-08与B-08、A-13、B-11，零写入阻断与结果真实性。
- T11～T13：D-01、D-02、D-04、D-07、D-08与B-08、B-11、D-10，真实磁盘坏数据/路径/复读/升级故障。
- T14：A-06、D-03、D-06与A-13、D-10，纯视觉操作零位置写入和真实窗口资源释放。
- T15/T16、G1/G2：B-01～07与B-08、A-13、B-11、B-09，伪审批/身份/超时/实际回读恢复。
- G3：D-03、D-06、A-06、A-13、D-10，所有原生输入、快捷键和环境变化均有实机记录。
- UAT-01：[C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18)，针对完整候选包的真人走查，发现问题进入[C-09](https://github.com/WWK-HUB/SmartDesktop/issues/48)。
- 产物与部署：[D-09](https://github.com/WWK-HUB/SmartDesktop/issues/41)、[B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42)、[D-11](https://github.com/WWK-HUB/SmartDesktop/issues/43)，不靠开发机dotnet run证明可部署。
- 完整产品：[A-14](https://github.com/WWK-HUB/SmartDesktop/issues/49)，全部P0+P1、质量与最终包证据真实通过后，才能进行[A-15](https://github.com/WWK-HUB/SmartDesktop/issues/19)、[C-10](https://github.com/WWK-HUB/SmartDesktop/issues/50)、[A-16](https://github.com/WWK-HUB/SmartDesktop/issues/51)。

验证命令：`powershell -NoProfile -ExecutionPolicy Bypass -File scripts/validate-backlog.ps1 -RequirePublished`。
此命令只检查任务图、分工覆盖与发布映射，不代替真实产品测试。新缺陷/变更继续增补Issue并更新映射。
