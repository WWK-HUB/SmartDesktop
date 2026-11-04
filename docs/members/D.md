# D 持久化与 Zones

先读 V2.0 第 3/7/8/9/10 章、CONTRACTS、ADR-0001、testing/G1-G3。
JsonStore 和 WindowsZonesOverlay 当前未实现；MockStore 仅在内存保存，MockZones 不创建窗口。

- D-01：实现 JSON 快照 Save/Load、校验/大小/版本限制、临时文件写入/提交、保存后复读；先在隔离临时目录测试。对应 T11/T12/T13。
- D-02：快照历史索引、坏记录状态、索引恢复、模板 Save/List/Load；坏 JSON 不可变成空的可恢复布局。与 B 配合 SnapshotRef 核验。
- D-03：独立 G3 原型。只画不影响输入的分区背景，不接管 Windows 图标；失败隐藏并返回 ZONES_UNAVAILABLE。对应 T14/G3 全部项目。

生产数据路径按 V2.0 为 LocalAppData/SmartDesktop；开发测试必须注入临时根路径，避免污染已有数据。
日志不保存完整敏感路径；历史快照只能由用户显式删除。GUID 文件名，不直接拼用户标题。
Show/Hide 幂等，Dispose 释放自有窗口/事件订阅；不抢焦点，不全局置顶，不重启 Explorer 补救。
G3 失败不拖住 Native 交付；存储是 P0，真实视觉分区是 P1。

模块测试：`dotnet test tests/SmartDesktop.Storage.Tests`；G3 使用 Windows.IntegrationTests 和手动证据。
提交前全仓 verify；不要把内存替身校验当成 fsync、替换原子性或真实输入兼容性证据。
