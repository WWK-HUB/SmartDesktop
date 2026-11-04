# ADR 0001 设计到代码的细节补齐

状态：开发准备基线已编码并验证，待四成员在 TEAM-01 确认。日期：2026-11-04。
保留原始 V2.0 DOCX，不冒充已完成独立设计评审。本 ADR 补充其未写全的代码细节。

1. 文档逻辑签名的 Assignment[] 使用 DTO 表中的 CategoryAssignment[]。为未展开的 SnapshotRef、RestorePreview、ItemExecutionResult、DisplayInfo、Region 等补齐编译定义。
2. 所有接口方法添加 Async 后缀与 CancellationToken，存储 List/Load 的返回类型明确。代码命名采用 C# PascalCase，JSON 保留 camelCase。
3. LayoutPlan 增加原文 digest 规范已经引用的 lockedPersistentKeys 显式字段；锁定信息不可仅藏在模板中。
4. snapshotId 定义为当前会话内状态版本 GUID。状态内容完全一致的重扫复用当前 GUID 和 itemId，capturedAt 可刷新；任何集合/身份/坐标/环境改变换新 GUID。曾经改变后再恢复为旧坐标仍是新版本。这样最新快照、计划和 Approval 可严格绑定同一 sourceSnapshotId，不用在用户确认后偷偷重写摘要。
5. B 的 fingerprint 使用 ContractJson.ComputeFingerprint。ItemId 只在同一状态版本内稳定，跨会话仍按 persistentKey 唯一核验；如果重扫无法证明相同则宁可 PLAN_STALE。
6. JSON 中 Native/Zones 与 N/P/Z/F 保持大小写，其他枚举 camelCase。规范 JSON 用 System.Text.Json 默认字符串转义、UTF-8，无 BOM、无缩进、键 ordinal 排序。限制整数字段，禁止浮点坐标。锁定键排序后入 digest。
7. checksum 计算 SnapshotRecord 的规范 JSON，checksum 自身置为空串；保留 recordId、kind、savedAtUtc、schemaVersion 和 snapshot。生产存储还须核验文件、索引、上限和版本，不因内存替身成功而视为已落盘。
8. Result 成功可携带执行 partial/failed/unknown，表示获得了明确的执行报告。调用本身失败时不携带成功对象。视觉失败独立返回，不改写已发生的图标操作结果。
9. 新增 NOT_IMPLEMENTED、BUSY、CANCELLED 作为脚手架错误码；保留全部 V2.0 错误码。
10. 增加 Application 与 Mocks 项目，将无 UI 的编排和合成适配器与 Windows/WPF 分离。只有 App 组合根选择实现；生产适配器当前返回未实现，禁止静默回退成 Mock 成功。
11. 预览变动、扫描、取消或失败重新预览均废弃旧确认；下发执行后异常/未知即锁住当前编排会话。纯隐藏视觉层仍可进行。真实 COM 是否结束必须由 B 明确，不能由重启应用简单推断。
12. App、Shell.Windows、Zones、Windows.IntegrationTests 使用 net10.0-windows；App/Zones 预先启用 WPF。Contracts、Application、Mocks、Planning、Storage 和纯逻辑测试保持 net10.0，避免无关模块绑死平台窗口类型。

本 ADR 未决定实际组员姓名、课程日期或开源许可，未增加真实文件操作、AI 调用、多显示器承诺。
