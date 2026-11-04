# 项目上下文

SmartDesktop 是四人大学软件工程课程项目，按需求分析→设计→开发→测试推进。
用户担任组长；实际 A/B/C/D 姓名、截止时间、老师评分细则目前未提供，可以稍后补齐。
远端所有者 WWK-HUB。原始需求讨论和协作讨论分别为：

- https://chatgpt.com/share/6aeafd7b-ace0-83ee-af3e-7fea39072135
- https://chatgpt.com/share/6aeafca4-dfc4-83ee-95c0-ad8a60e12e0b

本地最终 V2.0 DOCX 优先于旧会话中的字段和设计建议；代码层补充以 ADR-0001 为准。
目标为桌面图标位置整理，不是磁盘清理工具。Native 和 Zones B1 两种方向，Zones 需 G3 实测后启用。
首版 P0 包含规则/人工分类、布局、预览确认、执行前快照、回读、恢复。P1 是自定义与真实 Zones；P2 为可选 AI。
真实调研只有已知的 29 份；71 份模拟只能演示，不是额外真实受访者。

并行准备已提供 Contracts、Mock 和最小编排；各生产模块仍由对应成员开发。
不把“已有 UI 原型图”“CI 通过”“Mock 演示成功”说成真实桌面整理已验收。
成员主要使用 GitHub 网页，辅以本地 AI 编程工具和 Git；操作说明应当能由新手照做。

公共依赖方向：App → Application/Contracts/适配器；Application 和每个适配器仅依赖 Contracts。
Planning 不依赖 Shell，Storage 不依赖 UI，Zones 不调用 Shell 写入。
不在同一个 PR 重写全部模块或擅自替换 .NET/WPF 技术路线。
