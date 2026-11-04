# D 模块约定

先遵循根目录 AGENTS.md，读 docs/CONTRACTS.md、ADR-0001、对应成员任务与当前 Issue。
路径说明均相对仓库根目录；先确认真实 Git 根目录再执行命令。

只控制自有视觉窗口；不调用 B 写入、不抢焦点、不全局置顶、不重启 Explorer。G3 失败保持隐藏。

当前任务只修改归属目录与必要测试；共享接口变更先协调。测试前区分 Mock/生产/手动关卡。
交付前运行本模块测试和 scripts/verify.ps1，更新 docs/handoffs 的任务记录。
不提交密钥、个人数据、bin/obj/artifacts，不覆盖其他成员未提交变更。
