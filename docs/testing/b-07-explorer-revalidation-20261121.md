# B-07 隔离 Explorer 重启复验

复核日期 2026-11-21。关联 [#28](https://github.com/WWK-HUB/SmartDesktop/issues/28) 与 [PR #89](https://github.com/WWK-HUB/SmartDesktop/pull/89)。测试在隔离 Windows 11 x64 虚拟机内执行，桌面只使用合成项目。测试人属于代理实测。

| 检查项 | 结果和证据 |
|---|---|
| 125% 分区可见时真实重启 Explorer | 通过。被测提交 `235a0fff935faca3e5ba48f0e0d6b3417dd30933` 已经 PR #89 合入 `73ce67b`。单屏 120 DPI，重启前分区窗口为 1，Explorer PID 从 10712 变为 1588。应用继续运行，分区窗口变为 0，图标坐标指纹一致。随后在相同提交启动 Native、重扫并确认布局后，分区再次显示。 |
| 旧 Native 预览及网格复核 | 同一隔离机此前的 96 DPI 对照实测中，B02-04 第二次运行返回 0，Shell 会话标识和快照指纹改变，旧预览确认返回 `PLAN_STALE`，桌面坐标未改变。 |
| 已派发写入超时 | 既有 G2-04 在真实 COM 写入及回读后延迟交付结果，观察到 Unknown、后续写入被阻断、明确确认并重扫解锁，以及恢复后与初始指纹一致。 |

**收口判定。** 隔离 Explorer 重启复验通过。D 角色独立审查按 [2026-11-21 偏差登记](../deviations/maintainer-closeout-20261121.md) 保留为未满足。#28 保持开放，仍缺真实未决写入状态的跨进程重开证据。现有 G2-04 重建了适配器，真实 Explorer 重启时没有未决写入，两项观察均保留。Explorer 自发挂起后的恢复也未观察到。结果页可能保留上次的 Z 字样，本次通过独立窗口探针判定实际隐藏。

原始脱敏证据保存在本地 `artifacts/smartdesktop-win11-revalidation-20261120/`。

- `s4-g3/125-pr89-final/summary.json` · SHA-256 `389afa5d114d7a96d7f044af96a392a6f711201d03eb2ba4a95e4f5d0c33adcd`
- `s4-g3/125-pr89-strict-cycles/summary.json` · SHA-256 `d2f6e02047e3453c00f318e15aa2ecdae6b5bc0d978bc427dcfe98bd36f0a9da`
- `s2b-explorer/summary.json` · SHA-256 `915456564a31cb023776e919ca832ee983ddb5541d7b1885d589c1ca42014bb8`
- [前一轮 G2-04 隔离实测](phase-04-a-isolated-20261120.md)
