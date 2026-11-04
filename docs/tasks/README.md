# 首批任务卡

本清单既是本地任务源，也是远端 Issues 的初始化内容。所有实际 assignee/截止日期暂空。
[已发布任务链接](GITHUB_ISSUES.md)与 github-issues.json 一一对应；不要把发布完成当作开发完成。
角色不等于已确认的人名；依赖表示最终验收前置，不妨碍使用 Mock 先写独立部分。

| ID | 角色 | 优先级 | 任务 | 依赖 |
|---|---|---|---|---|
| TEAM-01 | Team | P0 | 确认角色、邀请成员并共同确认契约 | 无 |
| TEAM-02 | Team | P0 | 补充课程要求并确定里程碑日期 | 无 |
| TEAM-03 | Team | P0 | 四人各自验机并练习分支与 PR | TEAM-01 |
| A-01 | A | P0 | 实现扫描与预览的正式 WPF 页面 | 无 |
| A-02 | A | P0 | 接通人工分类、模板与计划失效的数据流 | A-01 |
| A-03 | A | P0 | 完善结果、历史恢复与异常七状态 | A-01 |
| B-01 | B | P0 | 实现只读 Shell probe 与 G1 扫描校准 | 无 |
| B-02 | B | P0 | 验证单图标执行、回读和串行超时控制 | B-01, D-01 |
| B-03 | B | P0 | 实现严格身份匹配的恢复预览与恢复 | B-01, D-02 |
| C-01 | C | P0 | 实现离线规则分类和人工优先级 | 无 |
| C-02 | C | P0 | 实现确定性矩形布局与阻断规则 | C-01 |
| C-03 | C | P1 | 实现自定义区域、类别次序与锁定模板 | C-02 |
| D-01 | D | P0 | 实现可核验的 JSON 快照存储 | 无 |
| D-02 | D | P0 | 实现快照历史、索引与模板接口 | D-01 |
| D-03 | D | P1 | 验证 Zones B1 视觉原型与 G3 | 无 |
| INT-01 | Team | P0 | 集成生产 P0 适配器并保留默认 Mock | A-03, B-02, B-03, C-02, D-02 |
| QA-01 | Team | P0 | 完成 P0 回归与故障矩阵 | INT-01 |
| QA-02 | Team | P0 | 组织真实 3–5 人可用性走查 | INT-01 |
| REL-01 | Team | P0 | 整理课程交付、运行说明与演示 | TEAM-02, QA-01, QA-02 |

## TEAM-01 确认角色、邀请成员并共同确认契约

角色：Team；优先级：P0；里程碑：M0 开工与环境。
依赖：可独立开始。
目录：docs/team/team.json、.github/CODEOWNERS、docs/CONTRACTS.md。

交付物：

- 填写四人姓名/GitHub账号、组长角色、集成负责人和审查搭档；通过真实账号接受私有仓库邀请。
- 四人分别阅读 V2.0、Contracts 与 ADR-0001 并确认；以真实用户名启用 CODEOWNERS。

完成标准：

- 四个实际账号都有访问权限，角色和审查责任明确。
- 各成员本人确认，AI 不代签；不得虚构用户名或自动开放仓库。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## TEAM-02 补充课程要求并确定里程碑日期

角色：Team；优先级：P0；里程碑：M0 开工与环境。
依赖：可独立开始。
目录：docs/team/team.json、docs/PLAN.md。

交付物：

- 填写老师明确的必交物、截止日期、评分要求和成员可投入时间。
- 将相对里程碑换成实际日期，留出集成、修复、UAT 和课程材料时间。

完成标准：

- 只采用实际课程要求，未知项继续标 pending。
- 四人知道下一次检查节点，P0/P1/P2 范围确认。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## TEAM-03 四人各自验机并练习分支与 PR

角色：Team；优先级：P0；里程碑：M0 开工与环境。
依赖：TEAM-01。
目录：scripts/doctor.ps1、docs/START_HERE.md、docs/GITHUB_WORKFLOW.md。

交付物：

- A/B/C/D 分别 clone，在自己的 Windows 电脑运行 doctor -Member 角色 -Verify。
- 各自启动 WPF，完成 Mock 整理和恢复；提交一份小型文档练习 PR，由另一位成员审查。

完成标准：

- 四人分别附脱敏结果、Commit 和问题，不能用准备机器结果代替。
- 每人实际完成任务分支→推送→网页 PR→他人审查流程，源码不从 ZIP 长期分叉。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## A-01 实现扫描与预览的正式 WPF 页面

角色：A；优先级：P0；里程碑：M1 独立模块。
依赖：可独立开始。
目录：src/SmartDesktop.App、tests/SmartDesktop.App.Tests。

交付物：

- 在已有演示脚手架上实现 S01–S04 的页面结构、扫描/分类显示和目标格点预览。
- 明确 Mock 标识、加载状态、阻断原因、键盘焦点；不等待 B 的真实 Shell。

完成标准：

- 用固定夹具可完整走到预览，blocked 不能确认。
- 取消预览不写坐标，UI 流程与 V2.0 第4章一致；测试和截图说明真实覆盖范围。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## A-02 接通人工分类、模板与计划失效的数据流

角色：A；优先级：P0；里程碑：M1 独立模块。
依赖：A-01。
目录：src/SmartDesktop.App、src/SmartDesktop.Application。

交付物：

- 将人工修改传给 IPlanner 的 overrides，保持人工来源与原因。
- 模板/类别/锁定输入变化时废弃旧预览；选择新布局须新确认，纯视觉隐藏不写坐标。

完成标准：

- 与 C 用共同接口完成编辑流，未知项保留原位。
- 输入改变后不能执行旧计划，未完成生产模块时可用明确标识的 Mock 开发。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## A-03 完善结果、历史恢复与异常七状态

角色：A；优先级：P0；里程碑：M2 P0 集成。
依赖：A-01。
目录：src/SmartDesktop.App、src/SmartDesktop.Application、tests/SmartDesktop.App.Tests。

交付物：

- 完善结果/历史/恢复页及七状态；显示逐项 ok/partial/failed/blocked/unknown。
- 保留已有写前重扫、备份复读、一次确认和未知结果阻断，补齐正式 UI 的错误与恢复入口。

完成标准：

- T07–T10 在 Mock 下验证，保存失败/过期/取消写入为0。
- 恢复预览→确认→备份当前→恢复，视觉失败与坐标结果分别显示。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## B-01 实现只读 Shell probe 与 G1 扫描校准

角色：B；优先级：P0；里程碑：M1 独立模块。
依赖：可独立开始。
目录：src/SmartDesktop.Shell.Windows、tests/SmartDesktop.Windows.IntegrationTests。

交付物：

- 验证 Windows Shell 获取链，全量枚举图标身份、像素位置、间距和可操作网格。
- 按 ADR 维护状态版本和指纹，异常返回明确错误且不改系统设置。

完成标准：

- G1-01/G1-02 在独立测试环境有真实证据。
- 包含特殊/不支持项占位；无法完整定位则 canWrite=false；全程无位置写入。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## B-02 验证单图标执行、回读和串行超时控制

角色：B；优先级：P0；里程碑：M2 P0 集成。
依赖：B-01、D-01。
目录：src/SmartDesktop.Shell.Windows、tests/SmartDesktop.Windows.IntegrationTests。

交付物：

- 实现受控 ExecutePlan，核验 plan/source/approval/持久快照，首选单次批量 API，逐项回读。
- 先在隔离环境移动一个测试图标再恢复；处理过期、Explorer变化、STA和调用未知状态。

完成标准：

- G2-01–G2-04/T15，有前后坐标、回读、错误和恢复记录。
- 伪审批、旧摘要、保存失败、环境变化均0新写入；超时不允许并发新写入。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## B-03 实现严格身份匹配的恢复预览与恢复

角色：B；优先级：P0；里程碑：M2 P0 集成。
依赖：B-01、D-02。
目录：src/SmartDesktop.Shell.Windows、tests/SmartDesktop.Windows.IntegrationTests。

交付物：

- 实现 PrepareRestore 和 RestoreSnapshot，以 persistentKey 唯一复核身份、目标占位和显示环境。
- 与 D/A 联通恢复前备份与重新确认，不按显示名猜测。

完成标准：

- G2-05/G2-06/T16，丢失/同名不同身份/新占位/DPI变化严格阻断。
- 真实闭环恢复成功且其他图标不受影响；明确跨会话支持边界。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## C-01 实现离线规则分类和人工优先级

角色：C；优先级：P0；里程碑：M1 独立模块。
依赖：可独立开始。
目录：src/SmartDesktop.Planning、tests/SmartDesktop.Planning.Tests。

交付物：

- 实现 manual > userRule > builtinRule > ai > unclassified，返回来源、理由与确认状态。
- AI 默认关闭，未知/不支持项不强制猜分类。

完成标准：

- T05/T06 的真实规则单测，含人工与其他来源冲突、未知项。
- 不调用 Shell、网络或文件命令，不将 Mock 固定类别当生产分类。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## C-02 实现确定性矩形布局与阻断规则

角色：C；优先级：P0；里程碑：M1 独立模块。
依赖：C-01。
目录：src/SmartDesktop.Planning、tests/SmartDesktop.Planning.Tests、fixtures。

交付物：

- 按 V2.0 第6章实现预设类别块和固定候选规则；锁定/未知/不支持项占位。
- 对全部项目生成唯一有效目标和摘要；容量、区域重叠、越界、锁定冲突返回 blocked。

完成标准：

- T01–T06 相关生产算法测试，通过12×8黄金夹具及独立多组负例。
- 不能硬编码夹具答案或修改黄金文件迎合实现；重复输入结果可复算。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## C-03 实现自定义区域、类别次序与锁定模板

角色：C；优先级：P1；里程碑：M3 可选增强。
依赖：C-02。
目录：src/SmartDesktop.Planning、tests/SmartDesktop.Planning.Tests。

交付物：

- 实现显式矩形、类别次序、锁定项和 Native/Zones 新布局规划。
- 与 A/D 对接模板，修改布局必须重新确认；不增加 B2 容器或壁纸理解。

完成标准：

- T03/T04 的区域/容量/锁定负例完整，坐标与区域不冲突。
- 时间不足时不阻塞 P0，AI 仍为 P2。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## D-01 实现可核验的 JSON 快照存储

角色：D；优先级：P0；里程碑：M1 独立模块。
依赖：可独立开始。
目录：src/SmartDesktop.Storage、tests/SmartDesktop.Storage.Tests。

交付物：

- 注入测试根路径，实现安全GUID文件名、版本/大小/checksum校验、同目录临时写入提交与保存后复读。
- SaveSnapshot 成功必须代表文件和可查索引均有效，不返回虚假引用。

完成标准：

- T11/T12/T13 与故障注入，使用隔离临时目录，坏数据无成功对象。
- 验证实际文件系统行为并说明保证边界；不写成员个人数据。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## D-02 实现快照历史、索引与模板接口

角色：D；优先级：P0；里程碑：M1 独立模块。
依赖：D-01。
目录：src/SmartDesktop.Storage、tests/SmartDesktop.Storage.Tests。

交付物：

- 实现 List/LoadSnapshot 和 Save/List/LoadTemplate，展示不可用记录与原因。
- 索引损坏可只读重建，旧版本备份保留；日志清理不得删除恢复快照。

完成标准：

- 坏JSON/缺文件/版本不支持/索引缺失可解释，不能伪造空布局。
- 与 B 的 SnapshotRef/恢复前备份对接，契约往返测试通过。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## D-03 验证 Zones B1 视觉原型与 G3

角色：D；优先级：P1；里程碑：M3 可选增强。
依赖：可独立开始。
目录：src/SmartDesktop.Zones、tests/SmartDesktop.Windows.IntegrationTests。

交付物：

- 只操作自有视觉背景，图标仍由 Explorer 管理。实现幂等显隐和资源释放。
- 按G3测试输入、Win+D/Alt+Tab/全屏、Explorer/DPI及反复显隐，失败隐藏。

完成标准：

- G3-01/02/03 全部真实记录后才能称支持真实Zones，T14不调用Shell写入。
- 失败回退 Native，不抢焦点、不全局置顶、不重启Explorer补救。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## INT-01 集成生产 P0 适配器并保留默认 Mock

角色：Team；优先级：P0；里程碑：M2 P0 集成。
依赖：A-03、B-02、B-03、C-02、D-02。
目录：src/SmartDesktop.App 组合根、相关集成测试。

交付物：

- 集中评审并接入生产 Shell/Planner/Store，保持默认 Mock 和可切换适配器边界。
- 在已授权的隔离环境走通完整整理与恢复链，统一错误和真实状态。

完成标准：

- 全仓CI通过，真实 P0 闭环有记录，未经确认/保存失败/过期0写入。
- 多人接口版本一致，不出现重复DTO或UI静默回退Mock成功。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## QA-01 完成 P0 回归与故障矩阵

角色：Team；优先级：P0；里程碑：M2 P0 集成。
依赖：INT-01。
目录：tests、docs/testing、docs/handoffs。

交付物：

- 按T01–T16/G1/G2检查生产实现，整理真实通过/失败/未执行清单。
- 覆盖部分执行、未知结果、恢复身份、存储损坏、计划变化和重入。

完成标准：

- 修复有回归记录，未跑项目明确标注，CI与实机证据分开。
- main仍可运行，剩余缺陷有优先级和负责人，满足V2.0 P0门槛才称真实可交付。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## QA-02 组织真实 3–5 人可用性走查

角色：Team；优先级：P0；里程碑：M4 课程交付。
依赖：INT-01。
目录：docs/testing、脱敏UAT记录。

交付物：

- 邀请真实参与者无引导完成扫描、预览、执行和恢复，匿名记录问题与任务完成。
- 按反馈改进恢复入口、确认与错误说明，保留修改依据。

完成标准：

- UAT-01 有真实记录，AI不代替参与者，不虚构访谈或通过结论。
- 与课程要求对齐；若只演示Mock则清楚声明测试对象。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。

## REL-01 整理课程交付、运行说明与演示

角色：Team；优先级：P0；里程碑：M4 课程交付。
依赖：TEAM-02、QA-01、QA-02。
目录：docs、课程要求的最终材料。

交付物：

- 按老师实际要求整理需求/设计、源码、测试/缺陷、部署运行、演示和报告/PPT。
- 记录版本、功能范围、限制、回退与问卷口径，保留可追溯代码与证据。

完成标准：

- 在另一台组员电脑复现运行，材料中的功能状态与实际一致。
- 29份真实与71份模拟分开，未完成能力不写成已验收；不擅自发布公开产品。

提交前运行 scripts/verify.ps1，按 docs/agent/HANDOFF_TEMPLATE.md 交接，由他人审查。
