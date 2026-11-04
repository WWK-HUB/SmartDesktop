# 开发环境与故障处理

统一使用 Windows 11 x64、.NET SDK 10.0.301 起的同一 10.0.3xx 补丁带、WPF、C# 14、Git。
`global.json` 采用 `latestPatch`，不接受预览 SDK，不跨 feature band 自动切换。
SDK 解析规则见 [微软 global.json 文档](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)。
App/Shell.Windows/Zones/Windows.IntegrationTests 已预设 Windows 目标；App/Zones 已启用 WPF，B/D 不必先修改公共工程才能加入平台实现。

安装入口：[.NET SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)、[Git for Windows](https://git-scm.com/downloads/win)。
必须安装 SDK，只有 Runtime 不够；CLI 构建 WPF 不要求安装额外 workload。
可选编辑器自行选择，能够调用本地 dotnet 和 Git 的 AI 工具即可。无需 GitHub Desktop，也不要求购买 IDE。
如果选 Visual Studio，确认所安装版本支持此 SDK；命令行验证是共同判断标准。

```powershell
dotnet --list-sdks
dotnet --version
git --version
```

在仓库根目录执行，dotnet 的结果应符合 global.json。
第一次提交前，在本机设置自己的 Git 身份；不要复制组长的姓名和示例邮箱：

```powershell
git config user.name "自己的名字"
git config user.email "自己的 GitHub 提交邮箱"
```

建议使用 GitHub 提供的 noreply 邮箱。认证采用 Git Credential Manager 的浏览器登录或自己的已授权工具；
不要把 PAT 粘贴给 AI、写进 remote URL 或提交到文件中。GitHub CLI 仅是可选工具，不是普通组员前提。

## 故障处理

| 现象 | 处理 |
|---|---|
| 找不到 SDK / SDK 不匹配 | 安装 global.json 对应 SDK，重新打开终端；不要先删 global.json |
| NuGet 网络超时 | 检查网络/代理，确认 api.nuget.org 可达后重新 restore；不要加入来源不明的镜像 |
| NU1004 锁文件不匹配 | 确认是否有意更改依赖；有意变更用 verify.ps1 -UpdateLocks，审查所有 lock 差异 |
| 找不到 WPF Windows 框架 | 确认在 Windows x64 使用 SDK；不要把 App 改成普通 net10.0 绕过 |
| PowerShell 禁止脚本 | 使用 README 的进程级 -ExecutionPolicy Bypass；不必永久修改本机策略 |
| 无权访问私有仓库 | 用被邀请的 GitHub 账号接受邀请，再重新认证；不要由组长共享账号密码 |
| main 无法 fast-forward | 保留现有修改和分支，请集成负责人处理；禁止 reset --hard / force-push |
| UI 结果未知后无法继续 | 当前 Mock 会话刻意阻断后续写入；重启演示可重置内存。真实 COM 超时必须先确认旧调用结束 |
| Codespaces / 网页无法运行 WPF | 网页管理协作，本地 Windows 运行；网页编辑器不能代替 Windows 实机验证 |

所有构建产物和本地验机报告位于忽略的 artifacts/bin/obj；不要上传真实桌面信息。
