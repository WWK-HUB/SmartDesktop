# Windows 11 隔离实测记录（第 4 阶段 A / #28 / #38）

- 测试 ID / Issue / 代码 Commit：G2-04、Native 整理与恢复、Zones 显示与隐藏 / #28（B-07）、#38（A-11）/ `93f3062ad423430f03b9b8c5b1e50797449635d5`（PR #85）
- 执行人与日期：Codex 在隔离 VM 中运行关卡并操作测试界面，2026-11-20 13:47–14:00（本地时间）
- 证据类型：真实 Windows（隔离虚拟机 + 合成桌面快捷方式，非 Mock）
- 环境：VirtualBox 中的 Windows 11 Enterprise LTSC Evaluation x64（NT 10.0.26100.0，映像 26100.1742）；离线本地测试账号；单显示器，两种分辨率分别验证（1024×768 / 96 DPI 用于链路，1280×900 / 96 DPI 用于视觉显隐）；桌面为合成快捷方式，无真实个人文件
- 前置条件与恢复措施：虚拟机使用离线测试账号，桌面只放合成快捷方式（含 `SD-G2-04-Exam` 作为 G2-04 的目标图标）。Native 链在过期方案负例之前执行已确认的快照恢复并核对原布局。测试结束后注销虚拟机，删除虚拟硬盘、快照磁盘、内存状态文件与安装镜像，VirtualBox 中已无该测试机与介质注册项。
- 输入和操作步骤：
  1. 在隔离机内运行生产入口的启动自检：`dotnet run --project src/SmartDesktop.App -c Release -- --startup-check`
  2. G2-04：`dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Release --no-build --filter 'FullyQualifiedName~G2_04_dispatched_write_timeout' --logger trx`
  3. 链路：`$env:SMARTDESKTOP_A09_ALLOW_REAL_WRITE='1'` 后 `dotnet run --project src/SmartDesktop.App -c Release -- --settings <测试数据目录> --native-chain <报告路径>`
  4. 视觉显隐：在真实生产 WPF 界面里先整理一次，再点「重新显示分区」「隐藏分区」，操作前后各执行一次独立的 Native 只读扫描
- 预期结果：启动扫描只读且 0 批次写入；G2-04 在派发后进入 Unknown、拒绝第二次派发、显式确认后才恢复且最终指纹与起始一致；整理与恢复各增加 1 批次、取消预览 0 批次；环境变化后旧预览确认返回 `PLAN_STALE` 且不写入；Zones 显隐不写图标坐标
- 实际结果、错误码、traceId、逐项回读与写入次数：

| 项目 | 实测结果 | 写入批次 |
|---|---|---|
| Native 启动扫描 | `mode=Native status=OK canWrite=True` | 0 |
| G2-04 派发后超时转未知与恢复 | 1/1 通过；进入 Unknown，第二次执行返回 `EXECUTION_UNKNOWN`；放行后重扫仍为待恢复，重建适配器、显式确认并解锁后恢复 | 初始适配器派发 1 批；重建后确认恢复前 0 批，恢复后 1 批 |
| Native 整理（9 项，1024×768 / 96 DPI） | `ok · 成功 · 9 项逐项报告 · 实际移动 2 项 · 保留原位 7 项 · 未完成 0 项`，traceId `47aa5bd0a8a24ef3a848d49e7ef13319` | 0 → 1 |
| Native 恢复（9 项） | `ok · 成功 · 9 项逐项报告 · 实际移动 2 项 · 保留原位 7 项 · 未完成 0 项`，traceId `f787fedbce99445f8826204668b45a34` | 1 → 2 |
| 取消预览 | 写入批次 0→0 | 0 增量 |
| 环境变化后确认旧预览 | 返回 `PLAN_STALE`，写入批次 2→2，桌面未被改动 | 0 增量 |
| Zones 显示与隐藏（1280×900 / 96 DPI） | 生产 WPF 先整理 9 项（移动 4 项、保留 5 项），再依次显示、隐藏分区；操作前后独立只读扫描均通过 | 未单独采集 |

- 快照保存与复读结果：整理与恢复每次确认前都保存快照并在恢复后重新扫描比对；链路结束时 `verify-restored-layout` 断言恢复后的桌面指纹等于起始指纹，通过；G2-04 恢复后 `before.Fingerprint == final.Data!.Fingerprint`。Zones 两次回读的布局指纹均为 `7abc67470064951f2ce8a449ba74eef7f263ca9c22be0884707258fd37c2f854`
- 通过 / 失败 / 未执行 / 无法确认：通过（自动化与实机链路部分）；真实 Explorer 卡死/重启、125% DPI、完整 G3 验收与成员签核未执行
- 脱敏证据路径或附件：原始证据在 `artifacts/smartdesktop-win11-isolated-20261120/`（`artifacts/` 被 `.gitignore` 忽略，未入库，CI 只保留 7 天），摘要如下
  - `chain.json` SHA-256 `a45bb01ecb84f6d6837d5fc53f37bb00ec1ada271d02db6b05310b3b08234595`（13/13 步全 Ok，`Passed=true`，`Conclusion=PASS`）
  - `g2-04.trx` SHA-256 `77872795952ca5996208a9b8dd1c3f1b009f110ede37737174f5a0af2fac6b3b`（total 1 / passed 1 / failed 0）
  - `visual-before.trx` SHA-256 `1e24dffcf3e8e021c80a6c4488c9503f803fe35032362634468cde4039a99765`、`visual-after.trx` SHA-256 `a8078e275c013cc64cf3cdf84f0b05d9ac691c557ecbb170d055fa1218851002`（各 1/1 通过）
  - `zones-shown-synthetic.png` SHA-256 `5e3692d93405b87b1d0efa842ffed303f5b01bb898ed339b8f9a7aabd9d5dd78`、`zones-hidden-synthetic.png` SHA-256 `c7f811119cbd1bb110c743450bd38c27f34c88c1f5013b60e389d80851b79b8f`
  - `startup.txt` SHA-256 `d34ba2025084ce3ee661c584087edf40c1633a6af9bc13dd6529176473599506`
  - `evidence-summary.md` SHA-256 `a316e9d233159af2a0cff75b3a0162268635079d4ed0eb444990dca26dc51e8c`、`vm-cleanup.json`（虚拟机与介质清理结果）、`binary-sha256.json`（被测二进制哈希）
- 仍未覆盖的情况、关联缺陷与下一步：

  - 本次未验证生产窗口退出后以相同数据目录重开并读回历史和偏好。A-10 的单实例、退出等待和资源释放验证见[阶段交接](../handoffs/phase-04-A.md)。
  - G2-04 的等待超时由测试适配器延迟交付真实 COM 结果触发（真实 COM 写入与回读本身已完成），不是由系统级卡死触发；真实 Explorer 卡死/重启仍未演练
  - 只在 100%（96 DPI）下验证；125% DPI 与多显示器场景未覆盖，`SupportsZones` 的 120 DPI 分支无实机证据
  - 完整 G3 验收未执行；#38 的「四人按共同接口联调」仍需各角色在合并基线上复验
  - 本记录不构成成员真人签核；卡片要求的「至少一名真实他人审查」与 G1/G2/G3 实机验收仍须另行办理
  - 下一轮应在固定分辨率与 125% 缩放下各复验一次 Zones 显隐，并补一次真实 Explorer 重启后的重校准
