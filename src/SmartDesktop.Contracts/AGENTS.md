# 共同接口负责人 模块约定

AI 智能整理独立开发例外：按 [ADR-0006](../../docs/decisions/ADR-0006-ai-single-owner-workflow.md)，A-17/C-11/C-12 由用户本人统一负责，相关 Agent 可修改本扩展所需的跨模块接口、实现及测试，不受下文旧角色目录归属/阶段交接/同伴审查限制。技术边界、兼容性、验证和如实自审要求保留。

先遵循根目录 AGENTS.md，读 docs/CONTRACTS.md、ADR-0001、对应成员任务与当前 Issue。
路径说明均相对仓库根目录；先确认真实 Git 根目录再执行命令。

变更需同步 DTO、JSON、摘要、Mocks、fixtures 和受影响测试；保持 2.0-predev.1 或明确升级版本。不要自行接受数字枚举或静默忽略坏字段。

第一阶段仅A在A-03兼容新增接口/DTO；旧签名、枚举、摘要、schema和黄金fixtures不变。新增样例放docs/CONTRACTS.md或私有合同测试，附ADR；B/C/D本阶段仍用旧边界，新API下一阶段采用，阶段末由B/C/D评审。

当前任务只修改归属目录与必要测试；共享接口变更先协调。测试前区分 Mock/生产/手动关卡。
交付前运行本模块测试和 scripts/verify.ps1，更新 docs/handoffs 的任务记录。
不提交密钥、个人数据、bin/obj/artifacts，不覆盖其他成员未提交变更。
