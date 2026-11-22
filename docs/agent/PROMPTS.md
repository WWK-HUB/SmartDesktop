# 可复制的 Agent 启动提示词

## AI 智能整理独立开发（优先于下文旧角色提示词）

依据 [ADR-0006](../decisions/ADR-0006-ai-single-owner-workflow.md)，此扩展由用户本人统一负责，A-17/C-11/C-12 仅保留历史编号，不再按 A/C 派工或等待 B/D 审查。后续实现请求可使用：

```text
你在协助我独立开发 SmartDesktop AI 智能整理。先读 AGENTS、ADR-0005、ADR-0006、Contracts、三张 AI 任务卡和当前源码。
保留当前未提交工作并复用合适功能分支，跨模块按 A-17 → C-11 → C-12 的技术依赖连续完成。
无需询问我属于 A/B/C/D，不等其他角色分支、共同起点或阶段开启，不使用 start-phase/check-phase 作为此独立扩展的开工条件。
接口变更同步 ADR、样例、Mock、消费者和测试；遵守架构及用户隐私授权，不把跨目录权限当作任意系统操作许可。
运行 scripts/verify.ps1，真实服务和隔离实机验证分别记录；在统一 AI 交接中写负责人自审与实际限制，不生成独立 APPROVED、委托审查或成员代签。
这份规则不自动授予真实付费调用、日常桌面写入、提交、推送或合并权限，按当前任务中已有明确授权执行。
```

AI 扩展任务另读 [ADR-0005](../decisions/ADR-0005-ai-model-consent-and-organizing.md)（2026-11-22）：负责人已决定知情同意后发送桌面名称/路径等元数据、O/A 双协议及按用户需求整理；以下普通离线阶段提示词不是对该增补的否决。开发验证仍使用合成数据，真实调用需要产品内有效用户同意和相应试验授权；本次基线修订不代表运行时已完成。

统一安排：[各阶段各成员Issue完成安排](../phases/MEMBER_ISSUE_SCHEDULE.md)。以下按“角色＋当前阶段”派工，不默认每卡单开分支。

当前执行范围（2026-11-05）：仅task-cards.json中executionScope=development的33项、第1～4阶段；其余18项为deferred、3项为setup，不自动实施。专项测试/打包/验收/交付/AI后续另排，完整产品目标仍保留；功能自检、审查和必要实机关卡不得省略。

只填角色与组长通知的当前阶段，Issue列表从计划读取，基线由start-phase.ps1自动记录。不要向 agent 粘贴令牌、真实桌面路径清单或其他成员的私人信息。
当前开发只做task-cards.json中executionScope=development的33项、第1～4阶段；暂缓项不自动开工。完整需求仍见该文件；目标为P0+P1完整可用产品，基础闭环只是中间节点，必须通过A-14再交付演示。可选AI任务另列。

## 所有角色通用

```text
你正在SmartDesktop仓库完成[角色]的第[阶段号]阶段开发，组长已通知开工。
先检查并保留未提交工作；更新main后运行scripts/start-phase.ps1 -Role [角色] -Phase [阶段号]，无需BaseCommit参数。
先读docs/phases/MEMBER_ISSUE_SCHEDULE.md、docs/phases/phase-plan.json和docs/tasks/task-cards.json；
核对阶段号等于currentPhase，列出roles中本人本阶段全部Issue与GitHub数字，确认executionScope=development。
阶段不一致时先报告；本人本阶段无开发卡时只按指定职责审查/支持，不自行寻找暂缓卡。
同一阶段在phase/NN-小写角色分支连续完成本人多张卡，只交一个阶段PR，不逐卡等待合并。
告知成员回复“分支已建好”；所有实施成员建好分支前不合并PR。只用共同基线和本人代码，不取同阶段他人未合并实现，不自动进入下一阶段。
先读根目录 AGENTS.md、docs/agent/README.md、PROJECT_CONTEXT.md、STATE.md、对应模块 AGENTS.md、
docs/members/[角色].md、docs/CONTRACTS.md、docs/decisions/ADR-0001-contract-details.md 和 Issue 正文。
先检查分支、未提交文件、任务依赖和最新源码，再说明本次具体修改目录与完成标准，然后实施。
保留其他成员工作，不复制 DTO，不擅改公共接口或删除失败测试。
默认仅 Mock，不操作日常桌面、不移动磁盘文件、不上传真实桌面元数据。
实现后跑本模块必要测试和 scripts/verify.ps1，区分自动化、Mock、真实 Windows 的结果。
如果受外部条件阻塞，先完成独立部分并记录原因，不伪造通过。
按HANDOFF_TEMPLATE写docs/handoffs/phase-NN-大写角色.md，逐Issue记录更改/验证/未完成项，给出可审查diff；PR使用artifacts/phase-context/phase-NN-小写角色-pr.md，保留自动生成的Phase-Base及Closes行，补写真实结果。
按我已给出的授权决定是否提交/推送/建 PR；没有授权不要擅自执行远端发布或合并。
```

## A 补充

下面模块补充适用于相应实现任务；本轮CON/INT开发按Issue指定目录实施。QA/PKG/ACC/REL等任务暂缓，不因模块补充提到相关能力而自行开工。

```text
本次按Issue指定范围工作；A模块实现主要修改App/Application和App.Tests，用Mocks独立起步，跨模块任务依Issue协作。
先实现 Issue 指定页面和数据流，不把生产算法写进 UI。
明确显示 Mock；预览变更废弃确认；保存失败、过期、取消不能发起写入。
结果部分成功/未知必须准确显示，Zones 状态单独呈现。
```

## B 补充

```text
本次按Issue指定范围工作；B模块实现主要修改Shell.Windows和Windows.IntegrationTests，按G1→G2推进，部署/专项QA任务暂缓，不自动实施。
先只读验证，不把官方 API 存在视为已验证桌面获取链。
严格遵守 snapshotId 状态版本、persistentKey 唯一匹配、像素/格点、STA 串行、写前备份、写后回读。
真实写入仅使用已明确授权的独立测试环境，未满足条件时继续只读和 Mock 工作。
超时不能假定取消；禁止并发新写入。提交真实证据并保留未验证项。
```

## C 补充

```text
本次按Issue指定范围工作；C模块实现主要修改Planning和Planning.Tests，用共享fixtures实现纯计算算法，UAT/专项性能/交付暂缓，不自动实施。
manual > userRule > builtinRule > ai；未知项、锁定项、不支持项保留占位。
布局可复算，目标完整唯一不越界，容量/区域/锁定冲突明确阻断。
不要硬编码夹具输出来冒充通用算法，不调用 Windows 或网络。
```

## D 补充

```text
本次按Issue指定范围工作；D模块实现主要修改Storage/Zones和相关测试，按阶段顺序实现存储与Zones，G3依对应开发卡完成；打包/专项稳定性任务暂缓。
开发存储注入临时根目录；核验版本、大小、checksum、索引和复读，失败不能返回成功引用。
坏记录不可伪造为空布局，日志清理不能删除恢复快照。
Zones 只画背景、不接管图标、不抢焦点、不重启 Explorer；真实兼容性未验证时保持禁用。
```

## 新开会话或接续

```text
请按 docs/agent/README.md 恢复上下文，读取本任务最近 handoff，并检查当前源码、Git 状态和 Issue。
不要仅凭上一个 agent 的总结宣称已经完成；从真实未完成项继续，不重复已通过且无新疑点的测试。
重新核对currentPhase及本人任务，不依据旧聊天自动续做下一阶段。
本次角色、阶段及授权为：[填写]。已有阶段分支直接继续，基线从artifacts/phase-context记录读取，不要求用户手填SHA或重新建分支。
```

## PR 审查

```text
只审查指定 PR，不替作者重写其他模块。对照 Issue 完成标准、Contracts、负例与 CI，
优先检查：接口漂移、零写入阻断、结果误报、Mock 冒充实机、恢复身份、存储坏数据和越权目录变更。
有问题指出具体触发条件和文件位置；没有证据不要编造缺陷，也不能替真实成员签署人工验收。
```

当前阶段约束：先读 docs/phases/PHASE_04.md 与 phase-plan.json。A 在 phase/04-a 依次接通 A-10～A-12，其他角色审查。不把实机缺口写成已通过，不自动开启暂缓卡。
