# D-09 Windows x64 自包含候选包

关联 [#41](https://github.com/WWK-HUB/SmartDesktop/issues/41)。按组长本轮安排先打包并固定 B-08 回归输入，原任务依赖 [B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40) 另行安排。

## 构建与使用

在 Windows x64 上用 Git、PowerShell 7 和 `global.json` 的 .NET SDK 10.0.301 构建。恢复运行时包需要 NuGet 源或本地缓存。候选包来自发布命令执行时的 Git HEAD。

```powershell
git switch --detach 33ea5df5a8021b46462c5074fa6333f110106337
pwsh -NoProfile -File scripts/publish-candidate.ps1 -CandidateVersion 0.1.0-rc.1
```

脚本从 HEAD 解出独立源码快照，再执行 `dotnet publish -c Release -r win-x64 --self-contained true`。本次通过 `-RestoreSource D:\softbuild\artifacts\d09-nuget-cache` 使用已验证 NuGet 签名的微软运行时包。常规开发锁文件仍用于 `scripts/verify.ps1`。应用目录包含 `Microsoft.NETCore.App` 与 `Microsoft.WindowsDesktop.App` 10.0.9。构建失败及产物目录已存在时均退出非零。

在 Windows 11 x64 上将整个 ZIP 解到新目录，双击 `SmartDesktop.App.exe`，默认进入 Native 模式。保留 EXE 旁的运行时 DLL；用户无需另装 .NET SDK、IDE 或共享 .NET 运行时。包内含显式 `--mock` 入口所用程序集，未包含开发脚本、案例源文件、密钥或个人桌面数据。

## 固定产物

本地目录 `artifacts/SmartDesktop-0.1.0-rc.1-win-x64-33ea5df5a802/` 内含 ZIP、独立的 `app/`、`build-info.json` 与逐文件 `sha256-manifest.txt`。

| 项目 | 记录 |
| --- | --- |
| 候选版本 | `0.1.0-rc.1` |
| 应用源码 | `33ea5df5a8021b46462c5074fa6333f110106337` |
| 配置及架构 | Release，win-x64，EXE PE Machine `0x8664` |
| ZIP 大小 | 65,295,852 字节 |
| 解包体积 | 146,723,933 字节，406 个文件 |
| ZIP SHA-256 | `91B8D9BADF2BB8D77C0B6E45B23A52996E07695D076CC1DD6C28A2E6909A833E` |
| EXE SHA-256 | `67FE58BABBC7FC1AB36D750A52290265DBAC846A8FD07E2FCBF5841013C3FD5B` |

## 验证

- `scripts/verify.ps1` 执行成功，397 项模块测试、9 项 Mock 情景通过，14 项手动测试跳过。
- `SD-Win11-Reval` 的 Windows 11 build 26100 中校验 ZIP 及 EXE SHA-256，解到新目录后直接启动并关闭窗口。排除测试机上的 .NET SDK 路径，进程实际从包目录加载 `coreclr.dll`。生产只读检查返回 `mode=Native status=OK canWrite=True dispatchedWriteBatches=0`，12 个测试桌面项的坐标指纹一致。
- G1 在 1280 × 800、120 DPI、单屏的隔离桌面通过。12 项都有唯一身份及格点，校准间距 97 × 122、原点（18, 2）。自动排列、隐藏图标和暂时无法获取 Shell 视图均拒绝写入，派发批次为 0。
- 从同一解包 EXE 运行原生链，13/13 通过。整理和恢复各派发 1 批，12 项逐项回读均成功，独立坐标探针验证恢复指纹一致。取消预览派发 0，外部拖动后确认返回 `PLAN_STALE`，新增派发 0。撤销测试拖动后，隔离桌面指纹回到本链起点。记录见 `artifacts/B-08-0.1.0-rc.1-33ea5df5a802-20261121/d09-chain-classified/native-chain.json`。
- 首次使用未分类快捷方式只生成零移动预览，未写入。改用内置规则可识别的合成文档，处理对话框焦点后跑完真实链。在线快照停滞后取消，已冷启动恢复虚拟机并保留离线回退点。
- 候选 EXE 未签名，产物仅落本地。B 角色独立审查按[本轮偏差登记](../deviations/maintainer-closeout-20261121.md)保留为未满足。干净环境部署和正式验收另行验证。
