# B-10 自包含部署、更新、回退与卸载

受测 VM 为 SD-Win11-Reval，Windows 11 x64 build 26100。部署由普通用户令牌执行，应用目录使用中文及空格。数据来自隔离 B-09 测试快照副本，用户数据根位于 LocalAppData。

| 包 | 源码 | ZIP SHA-256 |
| --- | --- | --- |
| `0.1.0-rc.1` | `33ea5df5a8021b46462c5074fa6333f110106337` | `91B8D9BADF2BB8D77C0B6E45B23A52996E07695D076CC1DD6C28A2E6909A833E` |
| `0.1.0-rc.2` | `157f3e0d7e2472f114dfe8319833562dcb225797` | `051743B5228B599E064DA1A5B4EE07A98AAEFEB31A92C4DD306289ED924FB1D6` |

两版使用相同生产源码和运行时，rc.2 是验证替换所需的不同版本标识。已安装 SDK 与便携 SDK 在 VM 中暂时移出加载位置。全局宿主 `--list-sdks` 无输出，部署进程 PATH 无 dotnet、devenv、code，应用实际从部署目录加载 `coreclr.dll`。两份 SDK 测试结束后复原。

- rc.1 从指定中文/空格目录启动，Native 检查退出码为 0。
- 将 rc.2 解压到新目录并替换程序。rc.2 的 Native 检查退出码 0，实际窗口可分类、生成和取消预览、读取历史，测试用户快照、模板、设置与规则的 SHA-256 一致。
- 在测试副本暂移 `coreclr.dll`，观察新版本启动失败且退出非零。把 rc.1 恢复到同一程序目录后 Native 检查通过，LocalAppData 摘要一致。
- 删除测试创建的两个程序目录，LocalAppData 摘要不变，桌面 12 项坐标指纹不变。原始包、测试用户数据和 VM 回退点均保留。

原始证据在 `artifacts/maintainer-20261121/evidence/b10-deployment/`。测试覆盖无可用 SDK/IDE 的便携部署、手动目录替换和回退。同代码不覆盖跨存储版本迁移、自动更新服务或全新 Windows 镜像。独立人类审查按[本轮偏差](../deviations/maintainer-closeout-20261121.md)保留为未满足。
