# 各模块负责人 模块约定

AI 智能整理独立开发例外：按 [ADR-0006](../docs/decisions/ADR-0006-ai-single-owner-workflow.md)，A-17/C-11/C-12 由用户本人统一负责，相关 Agent 可修改本扩展所需的跨模块接口、实现及测试，不受下文旧角色目录归属/阶段交接/同伴审查限制。技术边界、兼容性、验证和如实自审要求保留。

先遵循根目录 AGENTS.md，读 docs/CONTRACTS.md、ADR-0001、对应成员任务与当前 Issue。
路径说明均相对仓库根目录；先确认真实 Git 根目录再执行命令。

公共测试不能删改为迎合实现。规划/存储的起始 seam 测试只验证未实现入口；需由对应成员加入真实模块测试。G1/G2/G3 当前明确 Skip，不可改成空断言。

第一阶段Windows.IntegrationTests/Shell及原WindowsGateTests.cs归B，Zones子目录归D；Contracts.Tests仅A-03由A兼容新增。私有算法/存储测试数据放各自测试目录，黄金fixtures和项目/依赖文件只读。

当前任务只修改归属目录与必要测试；共享接口变更先协调。测试前区分 Mock/生产/手动关卡。
交付前运行本模块测试和 scripts/verify.ps1，更新 docs/handoffs 的任务记录。
不提交密钥、个人数据、bin/obj/artifacts，不覆盖其他成员未提交变更。
