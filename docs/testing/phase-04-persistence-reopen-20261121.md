# 生产窗口退出重开后的历史与偏好读回（隔离环境）

- 测试 ID / Issue / 代码 Commit：G2-09（生产窗口退出重开后历史与偏好）、T14 视觉开关不写坐标 / A-11（#38）/ `10658c82b59c0ece890e65b1c75931e016ce04f0`
- 测试人角色与日期：代理实测（隔离虚拟机内驱动真实界面），2026-11-21 02:10 至 02:17（本地时间）；结果由组长复核归档，不代表他人审查
- 证据类型：真实 Windows（独立虚拟机、单显示器、真实 Explorer、真实 JSON 存储目录）
- 环境：Windows 11 Enterprise Evaluation 10.0.26100（VirtualBox 7.0.26，4 vCPU / 4 GB），隔离账号 `sdtest`（Administrators 组成员但被 UAC 过滤为 deny-only）；单显示器 100%（96 DPI）；数据目录 `C:\SDTest\zones-data`（经 `--settings` 指定，非默认生产目录）；桌面仅含 11 个合成项
- 前置条件与恢复措施：`--startup-check` 返回 `mode=Native status=OK canWrite=True dispatchedWriteBatches=0`；测试前数据目录快照记录文件清单、字节数与 SHA-256；两次会话之间只关闭窗口，不重启虚拟机、不改数据目录
- 输入和操作步骤：
  1. 第一次启动 Native，把首选模板改为「自动选择分区」、勾选「有有效布局时显示分区」、新增一条针对合成项目的分类规则并保存设置
  2. 生成预览 → 真实确认整理 → 记录历史条数与结果行
  3. 正常关闭窗口（`WindowPattern.Close()`），确认进程退出、无残留
  4. 用同一数据目录再次启动，读回首选模板、分区显示偏好、规则与历史条数
  5. 从历史记录生成恢复预览（只预览不确认），再取消
- 预期结果：模板、偏好、规则、历史在重开后一致；重开期间不产生任何坐标写入；布局指纹前后一致

## 实际结果

| 检查项 | 结果 |
|---|---|
| 历史条数 | `HistoryBefore=2` → 整理后 `HistoryAfterArrange=3` → 重开后 `HistoryAfterReopen=3` |
| 首选模板（保存值） | `preset-zones`（「自动选择分区」） |
| 首选模板（重开读回） | `ReopenPreferredTemplateId=preset-zones`，UIA 读回 `LayoutTemplate { TemplateId = preset-zones, Name = 自动选择分区, Mode = Zones, ... }` |
| 分区显示偏好 | 保存后 `ShowZonesAfterSave=True`；重开后文件值 `True`、界面值 `ReopenShowZonesUia=On` |
| 分类规则条数 | `RulesBefore=1` → 保存后 `RulesAfterSave=2` → 重开后 `RulesAfterReopen=2` |
| 规则内容 | `RulePatternPersisted=True`（新增规则落在合成项目前缀上） |
| 整理确实派发 | `ArrangeDispatched=True`，对话框 `确认本次操作 -> clicked: OK` |
| 整理结果行 | `ok · 成功 · 12 项逐项报告 · 实际移动 0 项 · 保留原位 12 项 · 未完成 0 项` |
| 恢复预览可生成 | `RestorePreviewShown=True`，确认按钮标签 `确认恢复`，预览文案含「已核验 12 项身份。确认前不会恢复；确认后先备份当前布局。」 |
| 重开期间坐标写入 | 0（`ZeroWritesOnReopen=True`） |
| 恢复预览期间坐标写入 | 0（`ZeroWritesOnRestorePreview=True`） |
| 布局指纹 | 四个采样点全部为 `0c59c5072e72c59bd759615bb3575f9ad57b87859b10126707b4f3c52cc60aa3`（整理前 / 整理后 / 重开后 / 恢复预览后） |
| 第一次会话退出 | `FirstSessionExited=True`，退出码 0，`RemainingProcessesS1=0` |
| 第二次会话退出 | `SecondSessionExited=True`，退出码 0，`RemainingProcessesS2=0` |

## 必须如实说明的两点

1. **本轮整理实际移动了 0 项。** 桌面上的 11 个合成项在扫描时已经处于规划目标位置，所以计划是「拟移动 0 项」，四个采样点指纹相同既有「没有多余写入」的含义，也意味着**本轮没有验证「移动后再恢复回最初布局」这条路径**。移动与恢复的往返证据在 [G3 记录](phase-04-g3-isolated-20261121.md)的 G3-01 拖动/复位与 `s2b` 的 `PLAN_STALE` 场景里，本节不重复主张。
2. **恢复预览只走到「已生成、可确认」，没有执行确认恢复。** 执行单第 3 条要求「明确确认后执行恢复，逐项回读并比对最初指纹」；本轮因计划为 0 项移动，确认恢复没有可观察的实际写入，因此没有执行，不能记为已通过。该子项留作后续补测。

## 通过 / 失败 / 未执行 / 无法确认

- **通过**：模板、分区显示偏好、分类规则、历史条数在退出重开后完整读回；重开与恢复预览期间坐标零写入；两次会话均正常退出且无残留进程。
- **未执行**：确认恢复并逐项回读（原因见上）；跨虚拟机重启后的读回（本轮只关闭应用窗口）。
- **无法确认**：真实用户数据目录（本轮用 `--settings` 指向测试目录）；用户在多显示器下的偏好读回。

## 脱敏证据路径与校验

原始证据在本地忽略目录 `artifacts/smartdesktop-win11-revalidation-20261120/s3-persist/`（未入库）。

- `s3-persist/summary.json` · SHA-256 `18391e2ba01c6be73fd7670dec447c8f9353fcfa540c4314190eec08d1a13841`
- `s3-persist/step.log`：逐步时间线，含两次会话的启动与退出
- `s3-persist/fp-before-first-run.json`、`fp-after-arrange.json`、`fp-after-reopen.json`、`fp-after-restore-preview.json`：四个采样点的独立桌面坐标探针输出（含逐项像素坐标）
- `s3-persist/store-before-first-run.json`、`store-after-first-run.json`、`store-after-second-run.json`：数据目录三次快照的文件清单、字节数与 SHA-256
- `s3-persist/s1-*.png` / `s2-*.png`：设置页、结果页、历史页与恢复预览页的真实界面截图

## 仍未覆盖的情况、关联缺陷与下一步

- 下一轮应在桌面被打乱的状态下重跑本关卡，让计划含非零移动项，才能把「恢复确认 → 逐项回读 → 与最初指纹一致」补成实测。
- 本记录的审查条件按 [单人维护者授权](../deviations/maintainer-closeout-20261121.md) 登记为 `permanently-unmet`。
