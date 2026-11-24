# 公共契约 2.0-predev.1

2026-11-22 AI 独立开发规则以 [ADR-0006](decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

需求来源：V2.0 第 3/8 章。编译定义唯一来源：`src/SmartDesktop.Contracts`。
本文件帮助成员找到定义，不授权模块自己重新定义相似类型。

2026-11-22 AI 增补见 [ADR-0005](decisions/ADR-0005-ai-model-consent-and-organizing.md)。`AiOrganizingContracts.cs` 定义模型协议、授权、白名单请求及建议；`IAiDesktopMetadata` 以当前快照及选中的图标 ID 查询只读路径，`IAiOrganizer` 只接收白名单输入。响应按临时编号覆盖全部本批图标，分类、理由和模型自评由本地验证。应用把采纳的分组转换为桌面分区预览，确认后更新分区并执行所选收纳。旧快照结构、摘要算法和恢复身份不变，旧 AiEnabled 不生成联网授权或执行 Approval。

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

## A-03：供下一阶段采用的兼容扩展

扩展标识 `2.0-predev.1+preferences.1`，定义在 `PreferenceContracts.cs`、`PreferenceGuard.cs`、`EffectiveZonesGuard.cs`。
旧 `ContractVersion.Baseline=2.0-predev.1`、`Schema=2`、全部旧DTO/接口/枚举/JSON摘要和黄金fixtures保持不变。
新增设置/规则/覆盖等文档用独立 `ExtensionVersion.Schema=1`；不是把旧快照降为版本1。
第一阶段B/C/D继续使用冻结旧API，阶段末请B/C/D对本扩展审查；尚无真人签署结论。
理由、迁移与责任见 [ADR-0003](decisions/ADR-0003-additive-preferences-and-visual-state.md)。

| 新边界 | 负责人 / 下一阶段消费者 | 必须满足的语义 |
|---|---|---|
| `ISettingsStore` / `AppSettings` | D实现；A读取/编辑 | 仅保存偏好；缺文件返回`UsedDefaults=true`；损坏、未知版本和I/O失败返回失败，不以默认值伪装加载成功 |
| `IUserRuleStore` / `UserRuleSet` / `ManualOverrideSet` | D存储；C解释；A编辑 | 规则/覆盖独立版本读写；保存成功表示生产实现已提交并复读；失败保留上次有效数据 |
| `PreferenceGuard.Resolve` / `OverrideResolution` | A/C/D共同身份准入；C做完整分类 | 以唯一persistentKey+ItemKind复核并映射当前itemId；缺失、重复或类型改变列入Rejected，不按名称猜测 |
| `ISnapshotHistoryMaintenance` | D实现；A-11接线 | 只删除明确确认且校验和仍匹配的指定应用快照；一次RequestId，不触及桌面文件或其他快照 |
| `IDiagnosticLog` / `DiagnosticEvent` | D实现；各模块调用 | 仅UTC、traceId、级别、白名单操作/错误码和数量；不提供自由文本、路径或异常正文槽位 |
| `IDataMaintenance` | D实现；A展示真实结果 | 先检查版本；迁移/索引重建需明确确认；未知版本保留原始数据，失败不得把坏记录改成可恢复 |
| `IZonesStateProvider` / `EffectiveZonesState` | D实现；A-06消费 | 只报告视觉缓存；复用前与新扫描复核；失效清除旧布局，不调用Shell写入 |

### 设置、规则与人工覆盖

`AppSettings.Default()`为Native、无默认模板、AI关闭、不自动显示Zones。`PreferredMode`、`PreferredTemplateId`、
`ShowZonesWhenValid`及`AiEnabled`都只是用户偏好，不是Approval、AI隐私授权、自动整理开关或Shell写入许可。
加载/切换模式不能绕过“有效预览→真实确认→重扫→备份复读→执行”。偏好变化使受影响预览失效，由下一阶段A接线。

新增JSON仍使用 `ContractJson.Options`（camelCase、拒绝未知字段与数字枚举）。设置/规则/覆盖字段必须齐全；
缺文档才可使用安全默认值，存在但缺字段的文档报损坏。新增合同的版本不支持时返回 `UNSUPPORTED_DATA_VERSION`。
生产D还需限制文件大小、临时文件提交、读写并发和磁盘异常，本阶段Mock不证明这些能力。

规则的`MatchKind`为`exactName`/`keyword`/`extension`，使用`OrdinalIgnoreCase`的字面精确匹配/包含/扩展名匹配，
不解释正则、通配符、路径或系统命令；扩展名形如`.txt`。`Priority`越小越先，同优先级以RuleId的N格式按ordinal排序；
禁用规则不参与。完整分类优先级仍为manual > userRule > builtinRule > ai > unclassified；C-05实现匹配和解释。
共同准入限制为最多1000条规则、10000条覆盖；类别/模板ID是1～80位字母数字与`._-`标识。
规则文本非空、无控制字符、最长128；持久键为opaque字符串，最长4096，不送日志或网络。

人工覆盖记录不保存临时itemId或用displayName作为身份：

```json
{
  "schemaVersion": 1,
  "overrides": [{
    "overrideId": "11111111-1111-4111-8111-111111111111",
    "persistentKey": "synthetic:item:1",
    "kind": "shortcut",
    "categoryId": "dev",
    "enabled": true
  }]
}
```

`Resolve`返回该次快照的ID/指纹、已复核的manual assignments与拒绝原因。调用者不得丢弃Rejected、忽略快照版本，
或把解析成功当作执行许可。即使同名，不同持久键也不应用覆盖；重复键不能按“第一个”选择。

设置示例（只存偏好，不产生写入）：

```json
{
  "schemaVersion": 1,
  "preferredMode": "Native",
  "preferredTemplateId": null,
  "aiEnabled": false,
  "showZonesWhenValid": false
}
```

### 删除、诊断、迁移与视觉失效

删除请求绑定`RequestId/RecordId/ExpectedChecksum/ExplicitlyConfirmed`。调用者只能从真实用户确认构造请求。
未确认返回`APPROVAL_INVALID`，记录不存在/损坏/改变返回`STORAGE_CORRUPT`；本协议不授予删除未知坏记录的权限。
取消在删除前生效；开始提交后生产D必须说明记录文件和索引实际状态，不能凭仅删了其中一项返回成功。
成功返回后旧SnapshotRef必须不可加载；日志轮转不调用此接口。它与图标操作的Approval相互独立。

诊断traceId为32位小写GUID十六进制，与业务调用共用，不能用文件名充当traceId。
操作白名单：`scan/classify/plan/backup/execute/restore/zones/settings/rules/history/migration/lifecycle`；
code为旧ErrorCodes或新增ExtensionErrors。生产日志须限大小/轮转且不触及快照；导出仍需显式用户操作与脱敏，
本阶段只提供内存Write/ReadTrace，不声称已完成生产日志、导出或轮转。

快照/模板保持schema2；新增设置/规则/覆盖/索引/诊断元数据预留schema1。
不定义虚构旧版本迁移。`InspectVersionAsync`用于报告实际探测版本、可读性与已定义迁移需求；
未知/未来版本只读拒绝且不覆盖。实际迁移须先留可核验备份，失败保留原数据并可回退；
索引重建只能纳入逐条核验过的记录，坏记录ID单列。当前Mock只支持当前版本无修改检查和内存记录重新枚举，
不生成假备份、不证明生产迁移或磁盘修复，D-08负责真实实现和证据。

`EffectiveZonesState`含实际N/P/Z/F、已确认计划及实际快照ID/指纹。它是视觉状态缓存，不能替代新扫描或用户确认。
`EffectiveZonesGuard`核对计划摘要、执行PlanId/ok、逐项回读、实际指纹、网格和分区约束。
同一已确认布局纯隐藏可暂留缓存，再显示前仍需核对当前快照；改布局、部分/未知执行、恢复、Explorer/DPI/会话变化
调用`InvalidateAsync`隐藏并清空缓存，不能为了显示分区重新移动图标。F不覆盖已经发生的坐标执行结果。
生产D需监测真实环境并完成G3；Mock状态Z不是兼容性证据。

### 合同测试与兼容性证据

- `PreferenceStoreContractTests`为基于接口的可复用合同用例；当前由`MockPreferences`运行。D实现后应以独立临时根目录运行同套用例，再补磁盘故障/重启测试。
- `PreferenceContractTests`覆盖严格JSON、版本、故障保留、身份复核、确认删除、诊断白名单和未知迁移拒绝。
- `EffectiveZonesContractTests`覆盖纯视觉显隐、旧状态失效、部分执行/坏摘要/错误回读/分区冲突拒绝，以及失败/Dispose清空。
- 原`ContractTests`与共享黄金fixtures原样保留；新样例只在本文及A的私有合同测试内，不重生成fixtures。
- 这些是自动化与Mock证据。真实D存储/Zones实现和A/B/C/D真人契约确认尚待各自完成。
