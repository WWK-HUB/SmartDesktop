# B Windows Shell 与恢复

先读 V2.0 第 3/5/8/9/10 章、CONTRACTS、ADR-0001、testing/G1-G3。
生产入口 WindowsShellAdapter 当前返回 NOT_IMPLEMENTED；无任何真实 COM 调用。

- B-01：在独立 Windows 11 x64 测试账号或 VM 验证桌面获取链、全量枚举、身份、像素位置、间距与网格校准。仅只读，完成 G1-01/G1-02。
- B-02：G1 通过后验证一个测试图标的移动→回读→恢复，再处理过期、自动排列、Explorer 变化、串行 STA、超时/结果未知。对应 G2-01–G2-04/T15。
- B-03：实现严格持久身份匹配的恢复预览与受控恢复，对应 G2-05/G2-06/T16。恢复前保存当前布局，不按显示名猜测。

主线为官方 IFolderView/IFolderView2 和 SelectAndPositionItems；不改成鼠标模拟、注册表写入、窗口注入或文件移动。
同一状态重扫复用当前 snapshotId/itemId，状态变化换新版本；跨会话唯一匹配 persistentKey。
像素不是 WPF DIP；batch 不等于事务；HRESULT 成功不等于逐项成功。
写入前重新核对 Approval、digest、SnapshotRef、全量占位和环境，写入后逐项回读。
COM 调用超时不能假定取消，必须维持串行直到能确认状态。

测试入口：`dotnet test tests/SmartDesktop.Windows.IntegrationTests`，当前 Skip 的 G1/G2 不代表通过。
开始真实测试前填写环境记录；保存脱敏日志/截图/录制及恢复结果，PR 标明未覆盖的情形。
其余成员先用 Mock，不需要等你完成全部 Shell 能力。
