# 公共契约 2.0-predev.1

需求来源：V2.0 第 3/8 章。编译定义唯一来源：`src/SmartDesktop.Contracts`。
本文件帮助成员找到定义，不授权模块自己重新定义相似类型。

## 调用边界

| 接口 | 实现负责人 | 起始替身 | 生产入口 |
|---|---|---|---|
| IShellAdapter | B | MockShellAdapter | WindowsShellAdapter |
| IPlanner | C | MockPlanner | RuleBasedPlanner |
| ISnapshotStore / ITemplateStore | D | MockStore | JsonStore |
| IZonesOverlay | D | MockZones | WindowsZonesOverlay |
| AppCoordinator / UI | A | 已提供最小编排 | 由 A 完善正式页面与组合根 |

全部异步接口返回 `Task<Result<T>>`，尾参为可选 CancellationToken。
`Result.Ok` 是调用层成功；`LayoutPlan.Status`、`ExecutionResult.Status`、`VisualState` 需分别判断。
例如 Result 成功携带 `partial` 或 `unknown` 时不能显示“全部成功”。

## 类型细节

- `Models.cs`：Cell、Point、ItemMeta、DisplayInfo、DesktopItem、DesktopGrid、DesktopSnapshot、CategoryAssignment、ClassificationOptions、ClassificationRule、Region、LayoutTemplate、TargetCell、Zone、LayoutPlan、Approval、SnapshotRef、SnapshotRecord、SnapshotSummary、RestoreMatch、RestorePreview、ExecutionResult、VerifiedActualState、Unit。
- `Interfaces.cs`：全部接口、完整参数与返回类型。设计稿中的 Assignment[] 统一落为 CategoryAssignment[]。
- `ErrorCodes.cs`：V2.0 错误码，加脚手架需要的 NOT_IMPLEMENTED/BUSY/CANCELLED。
- `ContractJson.cs`：camelCase 字段、固定枚举拼写、规范 JSON、SHA-256、快照指纹和克隆。
- `PlanGuard.cs`：共同约束校验，不能代替 C 的算法、B 的实际环境重核验或 D 的磁盘校验。

枚举：mode 用 Native/Zones，visual 用 N/P/Z/F；其他用 camelCase，例如 preArrange、userRule、partial。
时间用 UTC DateTimeOffset；Shell Point 是像素，Cell 是零基格点，WPF DIP 不得直接混用。

## 稳定快照与确认

snapshotId 表示同一 Shell 会话中的当前状态版本，不是每一次 Scan 调用的流水号。
状态未改变时，B 应复用当前 snapshotId 和同一套 itemId；状态/身份/显示环境发生改变则生成新版本。
这是让“预览→确认后重扫→最新快照→再次校验”能够关联的明确约定，详见 ADR-0001。
跨会话不能依赖 itemId，必须使用唯一验证的 persistentKey；任意不明确映射均阻断。

Approval 仅由真实确认事件产生，绑定 action/planId/sourceSnapshotId/digest，一次使用。
SnapshotRef 必须能重新读取并验证对应内容；B 不能只看到一个非空 recordId 就假定保存成功。
取消令牌只能证明写入前的取消。写调用已发出后超时/抛异常，默认结果未知，不能允许并发新写入。

## 摘要与夹具

计划摘要覆盖 sourceSnapshotId、sourceFingerprint、mode、targetCells、zones、lockedPersistentKeys。
对象键 ordinal 排序，targetCells 按 itemId，zones 按 zoneId，锁定键排序；UTF-8 紧凑 JSON，经 SHA-256 得小写十六进制。
planId 和确认时间不入摘要；不得用 GetHashCode 代替。
快照 fingerprint 覆盖版本、网格/显示/Shell 环境、全部 item 内容和 canWrite，不覆盖观察时间和 snapshotId。
SnapshotRecord checksum 覆盖整个记录但 checksum 字段置为空串，避免递归。

`fixtures/` 是共享合成数据。桌面 12×8，8 个图标，myweb 锁在 (10,5)。
Native 计划摘要为 `75bb4bad7ee7fd066ad25df22660847dab71102697891e75bdf42aa890ddb8a3`。
变更规范需同步更新黄金文件和测试，并说明兼容性；不要每次运行随意重生成基准。

## 修改公共接口的流程

先开接口变更 Issue，列出理由、受影响成员、迁移、测试和文档版本。
在一个 PR 同步 Contracts/Mock/夹具/受影响模块，先过 CI 再由相关成员审查。
初始代码契约已可编译，不代表四名成员已经签署；首次集体确认记在 TEAM-01。
