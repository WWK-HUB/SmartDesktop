# 合成测试夹具

此目录不是实际桌面扫描或真实问卷数据。`demo:` 身份和 `demo-session` 不得用于 Explorer 写入。

- desktop-12x8.json：12列8行，8图标，完整演示源快照。
- template-left-blocks.json：四个不重叠矩形区域，myweb 原位锁定。
- assignments.json：固定类别，仅示例。
- expected-native-plan.json：V2.0 示例目标，Native，无视觉区域。
- plan-digest-input.json：冻结摘要输入的规范 JSON 字节，供其他工具对照。

生成命令：`dotnet run --project tools/SmartDesktop.DevHarness -- --export-fixtures`。
仅在有意更新公共基准时执行，必须审查差异；开发 C 算法时不要改夹具来迎合错误结果。
文件的 SHA-256 与 ContractJson 的规则见 docs/CONTRACTS.md 和 ADR-0001。
