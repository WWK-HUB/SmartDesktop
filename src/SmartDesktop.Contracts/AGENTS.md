# 共同接口负责人 模块约定

先遵循根目录 AGENTS.md，读 docs/CONTRACTS.md、ADR-0001、对应成员任务与当前 Issue。
路径说明均相对仓库根目录；先确认真实 Git 根目录再执行命令。

变更需同步 DTO、JSON、摘要、Mocks、fixtures 和受影响测试；保持 2.0-predev.1 或明确升级版本。不要自行接受数字枚举或静默忽略坏字段。

当前任务只修改归属目录与必要测试；共享接口变更先协调。测试前区分 Mock/生产/手动关卡。
交付前运行本模块测试和 scripts/verify.ps1，更新 docs/handoffs 的任务记录。
不提交密钥、个人数据、bin/obj/artifacts，不覆盖其他成员未提交变更。
