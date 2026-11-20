# 第四阶段 A 角色交接

- 分支 `phase/04-a`，共同基线 `8a8e7d6ed886350b4a269176df3853d61847eeee`。
- 实施 A-10 #25、A-11 #38、A-12 #39。审查记录与最终提交以 PR 为准，本文不代填 C/B/D 的真人意见。

## A-10 应用生命周期

生产入口使用按 Windows 用户区分、跨交互会话的互斥锁。第二条进程启动路径在构造适配器前拒绝；未知写入仍以 B-07 的持久锁判断。关闭窗口后停止受理新操作，等待已接收的操作返回，再解除订阅和释放 Zones、Shell 资源。等待超时的真实 COM 状态以 B-07 报告为准，关闭或重启不自动执行恢复。

真实 Windows 只读入口测试：外部进程持锁时 SmartDesktop 返回退出码 4；释放后返回 0。外部测试进程持锁直接退出后也能重新启动，零坐标写入，无新增数据目录。离屏 WPF 验证覆盖有进行中任务时关闭等待及资源释放；使用受控任务模拟正在提交。

## A-11 完整应用接线

- 生产组合使用 WindowsShellAdapter、RuleBasedPlanner、JsonStore、LocalDiagnosticLog 和 WindowsZonesOverlay。显式人工确认、备份复读、计划再核验及未知阻断仍由既有模块保障。
- 已保存规则走 C-05 严格精确名、关键字、扩展名、优先级与持久身份校验。首次扫描读取偏好和模板，支持首选模式、模板、锁定和确认后的分区显隐。
- 受支持分区环境为单显示器 100% 或 125% 缩放。自动显示遵从设置；也可复核状态后手动显隐，零坐标调用。显示变化会清除旧预览，未知写入需要明确确认前次调用结束并重扫解锁。
- 用户可核验选中历史记录并明确确认删除；存储层绑定对应 checksum。恢复与删除独立，应用不重命名或移动桌面文件。

自动化覆盖真实规划器、临时目录的真实 JSON 存储、受控桌面及视觉的组合。真实整理、恢复与 Zones 显隐已有隔离证据；长期 Zones 原生输入和隔离环境重开仍待验证。G2-04 与 B-07 的残余实机项由 #28 跟踪。#38 的开发关闭及审查偏差见本页阶段收尾记录。

隔离环境可显式设置 `SMARTDESKTOP_A09_ALLOW_REAL_WRITE=1`，在合成测试桌面调用 `--native-chain <报告路径>` 做整理、恢复及过期计划拒写。负例由执行人手动移动合成图标并复位。报告以真实提交批次数和返回状态核对，跳过的实机步骤不计入通过。

### #38 隔离联验复跑

1. 在隔离 Windows 11 x64 桌面检出待验提交。先用 `--startup-check` 验证零派发和可写条件，再记录初始桌面状态。准备完全合成的测试图标，确保预览至少有一项需移动。历史、模板和规则使用单独的数据目录。
2. 在同一隔离账号内执行下列命令。人工分别确认整理和恢复，按提示完成过期预览负例，最后手动复位负例图标。若没有观察到实际变化、实际写入和逐项回读，报告不会判定通过。

   ```powershell
   $data = Join-Path $PWD 'artifacts/a11-isolated-data'
   $report = Join-Path $PWD 'artifacts/a11-isolated/chain.json'
   $env:SMARTDESKTOP_A09_ALLOW_REAL_WRITE = '1'
   try {
       dotnet run --project src/SmartDesktop.App -c Release -- --settings $data --native-chain $report
       if ($LASTEXITCODE -ne 0) { throw 'Native chain failed; preserve the report and verify the desktop state.' }
   } finally {
       Remove-Item Env:SMARTDESKTOP_A09_ALLOW_REAL_WRITE -ErrorAction SilentlyContinue
   }
   ```

3. 使用同一数据目录打开正式窗口。核对首选模板、规则和历史跨重开；在 100%/125% 单屏下对已核验的 Zones 方案单独试验显示和隐藏，记录图标位置不变、原生输入/快捷键可用及退出无残留。换显示环境后核对旧预览与旧视觉作废。按 G3 分支记录实际覆盖和失败。
4. 依 [验证记录模板](../testing/EVIDENCE_TEMPLATE.md) 记录提交、环境、子项、批次数和结果。原始报告和截图保留在隔离环境的 `artifacts/`。#28 的超时复跑见 [Shell 关卡说明](../../tests/SmartDesktop.Windows.IntegrationTests/Shell/REAL_GATE_RUNBOOK.md)。

## A-12 生产入口

无参数启动默认 Native；`--mock`、`scripts/start-demo.ps1`、`--smoke`、`--ui-self-test` 使用合成数据。无静默回退，启动只读检查 Windows 11 x64、本机数据目录和扫描，AI 保持关闭。当前主机实测 `--startup-check --settings <未创建的测试目录>` 输出 `mode=Native status=OK canWrite=True dispatchedWriteBatches=0`，未创建该目录；此检查未运行真实移动和实机 Zones。

## 验证命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1 -WpfSmoke
dotnet run --project src/SmartDesktop.App -c Release --no-build -- --ui-self-test
```

全仓 372 项测试、9 个 Mock 场景和 WPF 冒烟通过，13 项实机手动用例跳过。离屏 WPF 152 项检查通过，绑定错误 0。另实测冲突参数、普通文件作为数据目录和未授权实机链均明确拒绝。

后续先补隔离 G2/G3、实际整理与恢复、启动和关闭流程联验，再安排专项回归、无 SDK 候选包及 A-14。未开启暂缓任务。

## 阶段收尾记录（2026-11-20）

PR#84 合入 A-10/A-11/A-12 的实现，PR#85 补齐 G2-04 复跑入口与 Native 联测取证，PR#86 引入单维护者推进模式；main 上 Baseline CI 全绿，`check-phase.ps1 -Phase 4 -CheckRemote -MaintainerModeRecord docs/deviations/phase-04-maintainer-20261120.json` 通过（输出两条 `DEVIATION:`，不是审查通过）。

隔离环境的实机证据见 [第四阶段隔离实测记录](../testing/phase-04-a-isolated-20261120.md)。A-11 的「真实他人审查」与「四人联调」两条条件由组长授权登记为永久未满足，`#38` 按 `not planned` 关闭，成员恢复后须按 ADR-0004 决定 7 复核。#28（B-07）继续开放：代码已合入、G2-04 已在隔离环境补测，但隔离重启复验与角色 D 审查未完成。

收尾修正了 Native 扫描按钮的文案并复跑 `scripts/verify.ps1 -WpfSmoke`。372 项自动测试、9 个 Mock 场景和 WPF 冒烟通过，14 项手动关卡明确跳过。离屏 WPF 自检通过 153 项，绑定错误为 0。

本轮开发流程到此结束；专项测试、候选包、A-14 验收与交付仍按 `docs/tasks/DEFERRED.md` 另行安排，不能据此宣称产品可交付。
