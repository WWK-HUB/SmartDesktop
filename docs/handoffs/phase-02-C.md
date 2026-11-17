# 第2阶段 C 交接

基线 e3cbc84d282080968a7cb7c94c2ffa3bd2d5fe7f，关联 #30、#32 与 PR #72。

C-05 通过 RuleBasedPlanner 的偏好分类入口消费既有 ManualOverrideSet 和 UserRuleSet。按当前快照唯一身份与类型复核，保留拒绝记录，优先应用人工分类。规则按 Priority 升序、RuleId 的 N 格式 ordinal 排序，禁用规则跳过。持久化由 D 的接口实现，算法自检使用合成快照及 JSON 往返。

C-06 从经过 PlanGuard 的最终坐标生成移动数量和总项数，供已有 LayoutPlan.Warnings 消费。逐项目标和阻断原因仍来自同一个计划，摘要规则遵循公共契约。

审查保留第一阶段分类入口与通用内置分类规则，撤回共享 SDK 配置变更。新增跨会话身份、类型变更、重复键、规则排序与实际计划摘要回归。
