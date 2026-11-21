# B 第一阶段隔离实机关卡复跑

只在独立 Windows 11 测试账号或可回退 VM 中执行。当前没有此环境，本文件是待执行步骤，不是通过记录。
不得在日常桌面自动改设置、移动图标或重启 Explorer；这些变化由测试者在隔离环境人工操作。

1. 检出 PR #61 的最终提交，记录 SHA、Windows build、单显示器、分辨率/DPI、测试者与隔离环境类型。
2. 准备无个人信息的测试图标，保留初始状态；执行 `scripts/verify.ps1`。
3. 在 PowerShell 中显式设置 `$env:SMARTDESKTOP_WINDOWS_GATE='1'`，运行：
   `dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Release --filter 'Category=ManualWindowsGate' --logger trx --results-directory artifacts/g1-isolated`
4. B02-04 第一次运行仅采集基线并明确失败，这是预期的“未验证”；此时不能记通过。后续只运行 `--filter 'FullyQualifiedName~B02_04'`，人工切至100%/125%DPI、改变分辨率或重启Explorer后各自重跑，分别保存TRX和证据。不发生变化的运行也必须失败。
5. 保持同一测试账号，在基线下确认G1-01项目数/身份/像素/格点与隔离桌面一致；G1-02分别人工开启自动排列、隐藏图标、还原后执行测试并记录拒绝分支及写入次数0；视图获取失败还要保留失败证据。
6. B02-01～03核对版本复用、广播失效与释放；另记录外部拖动、Explorer新会话、100%/125%DPI的版本及标定变化。一次B02-04只能证明当次发生的变化，不能替代所有分支。
7. 按 `docs/testing/EVIDENCE_TEMPLATE.md` 写明每个子项的实际结果、失败、commit与脱敏证据路径。只提交脱敏摘要，原始桌面数据留在artifacts。
8. 任一失败保留PR打开，修复后复测；全部真实完成后更新handoff/PR，再进行合并和第二阶段核对。

G2/G3保留本分工外的Skip。合成探针测试与DevHarness不能替代以上记录。

## B-07 / #28：G2-04 定时返回未知并恢复

在可回退的 Windows 11 x64 隔离桌面执行。先记录提交、Windows build、分辨率、DPI 与显示器数，并保存桌面初始状态。关闭已运行的 SmartDesktop。只准备无个人数据的图标，并创建一枚名称以 `SD-G2-04-` 开头的测试快捷方式。写入目标按完整显示名唯一匹配。

```powershell
$env:SMARTDESKTOP_WINDOWS_GATE = '1'
$env:SMARTDESKTOP_G2_ALLOW_REAL_WRITE = '1'
$env:SMARTDESKTOP_G2_TEST_ICON = 'SD-G2-04-Example'
try {
    dotnet test tests/SmartDesktop.Windows.IntegrationTests -c Release --filter 'FullyQualifiedName~G2_04_dispatched_write_timeout' --logger trx --results-directory artifacts/g2-04
    if ($LASTEXITCODE -ne 0) { throw 'G2-04 failed; preserve evidence and use the isolation rollback.' }
} finally {
    Remove-Item Env:SMARTDESKTOP_WINDOWS_GATE, Env:SMARTDESKTOP_G2_ALLOW_REAL_WRITE, Env:SMARTDESKTOP_G2_TEST_ICON -ErrorAction SilentlyContinue
}
```

关卡将一枚真实测试图标移至空格，使用真实 COM 写入和回读，以测试适配层延迟结果返回，复现调用方超时。应出现 `Unknown`，后续写入拒绝且批次数保持 1；STA 返回后重扫仍锁定，重建适配器沿用原 traceId，明确确认并重扫解锁后才能恢复。恢复后要求初始指纹一致。该关卡不制造 Explorer 自身挂起，也不代替实际 Explorer 停滞、进程重开或显示变化证据；这些场景分别记录。失败时先保留 TRX 和现场，使用隔离回退手段复原，避免在状态未知时重复写入。

## #93 自动排列拒绝码复测

在 Windows 11 build 26100、125% 单屏 VM 上，D-09 候选 EXE 的 `--startup-check` 报告 `canWrite=False dispatchedWriteBatches=0`。旧关卡收到 `SCAN_INCOMPLETE` 却报失败，因为它的断言遗漏了只读快照拒绝码。

PR #92 修正断言并检查实际派发计数。相同候选 ZIP 上自动排列返回 `SCAN_INCOMPLETE`，隐藏图标返回 `SCAN_UNAVAILABLE`，两项修复后均通过。原失败、复测和驱动来源均见 [B-08 回归记录](../../../../docs/testing/b-08-candidate-regression-20261121.md)。本次复测覆盖该隔离环境。独立人类审查仍按[偏差台账](../../../../docs/deviations/maintainer-closeout-20261121.md)保留为未满足。
