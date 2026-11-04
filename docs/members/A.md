# A 界面与编排

先读 V2.0 第 3/4/8/10 章、CONTRACTS、ADR-0001 与对应 AGENTS。
当前已有最小可运行 WPF 脚手架和无 UI 的 AppCoordinator，默认使用 MockShell/MockPlanner/MockStore/MockZones。
这是并行起点，尚不是正式七页面和全部可用性交互。

- A-01：完成 S01–S04 页面、加载/禁用原因、分类显示、布局目标预览与键盘导航。先使用固定夹具，不等待 B。
- A-02：完善分类人工修改、锁定与模板选择，输入变化废弃旧计划；和 C 协商 overrides 传递，不复制 DTO。
- A-03：完成结果、历史与恢复页、七状态、错误提示和未知结果阻断，保留逐项结果和纯视觉隐藏入口。

验证：T07/T08/T09/T10/T14 的 Mock 编排；取消、保存失败、过期必须 0 次调用 Shell 写入；
部分成功不能提示全部成功，Zones 失败不能覆盖已有图标操作结果。
最低可访问性：Tab 可达、可见焦点、禁用原因、失败不只靠颜色。

独立运行：`dotnet run --project src/SmartDesktop.App`。
模块测试：`dotnet test tests/SmartDesktop.App.Tests`；提交前全仓 verify。
正式接入先在 INT-01 评审组合根，默认 Mock 保留，真实写入仅接入通过 G1/G2 的测试环境。
交接记录写 docs/handoffs，真实 UI 截图先脱敏。
