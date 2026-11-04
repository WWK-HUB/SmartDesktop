# C 分类与确定性布局

先读 V2.0 第 3/6/9/10 章、CONTRACTS 和 ADR-0001。
生产 RuleBasedPlanner 当前返回未实现；MockPlanner 只回放已知夹具，不是你的算法成果。

- C-01：规则分类，manual > userRule > builtinRule > ai > unclassified，返回 reason/source，未知项保留原位，离线可用。
- C-02：实现预设矩形布局与可复算候选规则；锁定、不支持、未分类项占位；所有项目恰好一个目标；冲突/容量不足/越界阻断。完成 T01–T06 的真实算法测试。
- C-03：完成 P1 自定义矩形区域、类别次序与锁定约束；新 Zones 模板仍需新预览确认。AI/自然语言不在这一轮必交范围。

使用 fixtures 的 12×8/8图标输入、预期目标和 digest 作为公共对照，但还必须写自己的负例与多组数据。
不能把预期表硬编码进 RuleBasedPlanner 以通过测试。相同输入坐标相同，planId 可不同。
不调用 Windows API、网络、系统命令或文件操作，不直接操作 D 的窗口。
输出通过 PlanGuard 校验，再按 ContractJson.Seal 生成摘要；C 还需自己校验类别区域和 unknown 项等语义。

模块测试：`dotnet test tests/SmartDesktop.Planning.Tests`；提交前全仓 verify。
与 A 协商人工修改字段流，与 D 协商模板持久化，先在共同 Contracts 内处理。
