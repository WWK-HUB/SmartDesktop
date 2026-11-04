# 组长完整流程：从第一阶段开发到大作业展示与交付

这份文档可直接发给全组。**目前只开启第一阶段；按下方顺序推进，上一阶段全部审查合并、最终main CI通过后，再统一开启下一阶段。**

组长负责通知、排期、合并把关与最终提交；A/B/C/D沿用已分好的开发角色，组长不默认等于A。箭头表示同一人依次完成；同一阶段一人一个分支、一个PR，不逐卡等合并。“审查/支持”表示本轮没有新的主责开发Issue。

这是计划，表中任务尚不代表已完成。所有Issue链接可直接点击；标题内个人编号是顺序，GitHub的#数字用于关联PR。

术语：Issue是任务卡；PR是提交审查请求；main是全组共享主分支；CI是GitHub自动构建与测试；SHA是准确定位代码版本的编号。

必做路线：**1～4开发/集成 → 5～6连续使用/打包 → 7～9测试/修复 → 10～11最终产物/验收 → 12～14文档/展示/交付。**
可选AI的A-17、C-11、C-12保留在[原阶段计划](../phases/README.md)，不计入本次必做14阶段，不阻塞大作业交付；本流程不额外承诺AI已实现。

## 一眼看全程（和通知图片一样按成员看）

每格按编号顺序做；详细Issue链接和本阶段审查人见下方对应阶段。

| 成员 | 第1阶段 | 第2阶段 | 第3阶段 | 第4阶段 |
|---|---|---|---|---|
| A | A-01～03 | A-04～06 | A-07～09 | A-10～12 |
| B | B-01～02 | B-03～06 | B-07 | B-08 |
| C | C-01～04 | C-05～06 | 审查/支持 | 审查/支持 |
| D | D-01～03 | D-04～08 | 审查/支持 | 审查/支持 |

| 成员 | 第5阶段 | 第6阶段 | 第7阶段 | 第8阶段 |
|---|---|---|---|---|
| A | 审查/支持 | 审查/支持 | A-13 | 审查/支持 |
| B | B-09 | 审查/支持 | B-10～11 | 审查/支持 |
| C | 审查/支持 | 审查/支持 | C-07 | C-08 |
| D | 审查/支持 | D-09 | D-10 | 审查/支持 |

| 成员 | 第9阶段 | 第10阶段 | 第11阶段 |
|---|---|---|---|
| A | 按实际Bug分工 | 审查/支持 | A-14 |
| B | 按实际Bug分工 | 审查/支持 | 审查/支持 |
| C | C-09 | 审查/支持 | 审查/支持 |
| D | 按实际Bug分工 | D-11 | 审查/支持 |

| 成员 | 第12阶段 | 第13阶段 | 第14阶段 |
|---|---|---|---|
| A | A-15 | 审查/支持 | A-16 |
| B | 审查/支持 | 审查/支持 | 审查/支持 |
| C | 审查/支持 | C-10 | 审查/支持 |
| D | 审查/支持 | 审查/支持 | 审查/支持 |

## 开始第一阶段前：组长先落实

| 准备Issue | 你需要安排的事 |
|---|---|
| [TEAM-01](https://github.com/WWK-HUB/SmartDesktop/issues/1) | 沿用已有ABCD分工；取得真实GitHub账号、邀请成员并由本人接受；确认公共契约和审查分工 |
| [TEAM-02](https://github.com/WWK-HUB/SmartDesktop/issues/2) | 补齐教师必交材料、截止时间和评分要求；信息暂缺可稍后补，但第十二阶段前必须明确 |
| [TEAM-03](https://github.com/WWK-HUB/SmartDesktop/issues/3) | 四人在自己Windows环境完成doctor、Mock启动与分支/PR练习，记录真实结果 |

先审查合并开发准备计划与本文档，再公布统一main的40位提交SHA。姓名/日期等未知项保留待填，不代替成员验机或签字。

## 每阶段完成后，都按这五步审查

1. **作者提交PR**：完成本角色全部阶段Issue，运行 `scripts/verify.ps1`，写交接和真实验证结果；PR的base选main，每个Issue各写一行 `Closes #数字`，并填写 `Phase-Base: 组长公布的40位SHA`。
2. **下表指定成员审查**：打开PR的Files changed，对照Issue的产出/验收条件、目录边界和测试证据；在Review中记录Approve或Request changes。作者不审自己的PR，Agent分析不能代替真人结论。
3. **作者修复、审查人复核**：有问题就在原分支修改并更新PR；修复后重新检查最终提交，确认CI通过。公共契约变动请所有受影响成员确认。
4. **组长依次合并**：确认本阶段各PR都有对应审查、CI和真实完成证据，再合并到main；有冲突由相关作者协调解决并重新验证。等最后一个PR合并后的main CI成功，不能只看某个PR绿灯。
5. **组长核对后再通知下一阶段**：核对本阶段Issue和证据，运行阶段检查；通过后在计划PR更新currentPhase、开发入口/成员当前阶段提示。计划PR审查合并且main CI通过后，同步Issue标签并公布新SHA，所有实施成员从新SHA开本阶段分支。

功能失败、实机关卡未过或审查要求修改，继续留在当前阶段解决。第七、八阶段以真实测试报告为产出，发现的产品缺陷按后文第九阶段闭环；“报告完成”不等于“产品通过”。

## 第一阶段：独立模块与共同契约

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-01](https://github.com/WWK-HUB/SmartDesktop/issues/4) → [A-02](https://github.com/WWK-HUB/SmartDesktop/issues/6) → [A-03](https://github.com/WWK-HUB/SmartDesktop/issues/20) | 扫描/预览页面 → 结果/历史/恢复页面（现有Mock）→ 兼容新增公共契约 |
| B | [B-01](https://github.com/WWK-HUB/SmartDesktop/issues/7) → [B-02](https://github.com/WWK-HUB/SmartDesktop/issues/26) | 真实只读扫描/G1 → 环境变化与快照失效 |
| C | [C-01](https://github.com/WWK-HUB/SmartDesktop/issues/10) → [C-02](https://github.com/WWK-HUB/SmartDesktop/issues/11) → [C-03](https://github.com/WWK-HUB/SmartDesktop/issues/12) → [C-04](https://github.com/WWK-HUB/SmartDesktop/issues/31) | 规则分类 → 矩形布局 → 自定义/锁定 → 极端输入测试 |
| D | [D-01](https://github.com/WWK-HUB/SmartDesktop/issues/13) → [D-02](https://github.com/WWK-HUB/SmartDesktop/issues/14) → [D-03](https://github.com/WWK-HUB/SmartDesktop/issues/15) | 快照保存/复读 → 历史/索引/模板 → Zones原型/G3 |

**本阶段审查：**C审A-01/A-02；B、C、D共同审A-03；D审B-01/B-02；A审C-01～04；B审D-01～03。

A-03由A独占兼容新增公共API/Mock；B/C/D仍用冻结旧接口，新接口第二阶段才采用。B的G1、D的G3在独立测试账号/VM记录真实证据；Mock结果不能代替实机。A的界面本阶段用现有Mock，不等待生产适配器。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第2阶段。

## 第二阶段：模板、执行恢复与持久化扩展

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-04](https://github.com/WWK-HUB/SmartDesktop/issues/5) → [A-05](https://github.com/WWK-HUB/SmartDesktop/issues/21) → [A-06](https://github.com/WWK-HUB/SmartDesktop/issues/23) | 人工分类 → 自定义模板/锁定界面 → Native/Zones切换 |
| B | [B-03](https://github.com/WWK-HUB/SmartDesktop/issues/8) → [B-04](https://github.com/WWK-HUB/SmartDesktop/issues/9) → [B-05](https://github.com/WWK-HUB/SmartDesktop/issues/27) → [B-06](https://github.com/WWK-HUB/SmartDesktop/issues/29) | 单图标执行 → 严格恢复 → 批量回读 → 跨会话恢复 |
| C | [C-05](https://github.com/WWK-HUB/SmartDesktop/issues/30) → [C-06](https://github.com/WWK-HUB/SmartDesktop/issues/32) | 用户规则/人工覆盖 → 布局差异与阻断原因 |
| D | [D-04](https://github.com/WWK-HUB/SmartDesktop/issues/33) → [D-05](https://github.com/WWK-HUB/SmartDesktop/issues/34) → [D-06](https://github.com/WWK-HUB/SmartDesktop/issues/35) → [D-07](https://github.com/WWK-HUB/SmartDesktop/issues/36) → [D-08](https://github.com/WWK-HUB/SmartDesktop/issues/37) | 设置/规则持久化 → 日志 → Zones生命周期 → 历史删除/保留 → 数据迁移 |

**本阶段审查：**C审A-04～06；D审B-03～06；A审C-05/C-06；B审D-04～08。

本阶段消费第一阶段已合并契约和模块，四人各自在自己的分支连续完成本轮任务。B的真实执行按G2在已授权的独立测试账号/VM验证；D的历史删除仅涉及工具自有记录。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第3阶段。

## 第三阶段：应用完善与真实Native基础闭环

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-07](https://github.com/WWK-HUB/SmartDesktop/issues/22) → [A-08](https://github.com/WWK-HUB/SmartDesktop/issues/24) → [A-09](https://github.com/WWK-HUB/SmartDesktop/issues/16) | 设置界面 → 七页面可用性 → 真实Native基础闭环 |
| B | [B-07](https://github.com/WWK-HUB/SmartDesktop/issues/28) | STA串行、超时诊断与未知写入解锁 |
| C | —（审查/支持） | 审查A-07/A-08，协助核对规划行为 |
| D | —（审查/支持） | 审查A-09/B-07，核对存储与恢复证据 |

**本阶段审查：**C审A-07/A-08；B、D审A-09；D审B-07。

阶段结束应能证明真实扫描→预览→确认→快照→执行/回读→恢复的基础闭环；此时还不能宣称完整产品可交付。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第4阶段。

## 第四阶段：完整应用集成与核心回归

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-10](https://github.com/WWK-HUB/SmartDesktop/issues/25) → [A-11](https://github.com/WWK-HUB/SmartDesktop/issues/38) → [A-12](https://github.com/WWK-HUB/SmartDesktop/issues/39) | 单实例/退出 → 全功能集成 → 正式入口与Mock分离 |
| B | [B-08](https://github.com/WWK-HUB/SmartDesktop/issues/17) | 在阶段开始时冻结的上一阶段版本执行Native核心回归 |
| C | —（审查/支持） | 审查A-10，协助检查完整集成 |
| D | —（审查/支持） | 审查A-11/B-08，核对Zones与存储接入 |

**本阶段审查：**C审A-10；B、D审A-11；B审A-12；D审B-08。

A完善集成时，B用本阶段开始时冻结的旧版本独立出回归报告，不等待A本轮PR。A新增集成的全量验证在第五阶段及第七阶段继续完成。生产入口明确采用真实适配器，开发Mock必须有标识。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第5阶段。

## 第五阶段：重启与跨会话验证

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | —（审查/支持） | 协助复现应用重启/配置加载 |
| B | [B-09](https://github.com/WWK-HUB/SmartDesktop/issues/40) | 验证重启、多会话连续使用的完整闭环 |
| C | —（审查/支持） | 协助核对分类/模板跨会话行为 |
| D | —（审查/支持） | 审查B-09，核对持久化与历史 |

**本阶段审查：**D审B-09。

证明关闭重开后设置/规则/模板/历史可继续使用，严格核验恢复身份，unknown状态不能靠重启掩盖；本阶段完毕才生成候选包。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第6阶段。

## 第六阶段：生成完整候选包

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | —（审查/支持） | 协助核对正式启动模式 |
| B | —（审查/支持） | 审查D-09，协助检查普通权限运行 |
| C | —（审查/支持） | 准备后续性能测试输入 |
| D | [D-09](https://github.com/WWK-HUB/SmartDesktop/issues/41) | 生成Windows x64自包含候选包并记录版本/commit/哈希 |

**本阶段审查：**B审D-09。

组长公布同一个候选包、源码commit、版本及SHA-256，供第七阶段全组使用。无需SDK/IDE运行是候选包要求，不能以开发机dotnet run代替。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第7阶段。

## 第七阶段：四人并行测试候选包

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-13](https://github.com/WWK-HUB/SmartDesktop/issues/44) | 完整功能、键盘和DPI交互测试 |
| B | [B-10](https://github.com/WWK-HUB/SmartDesktop/issues/42) → [B-11](https://github.com/WWK-HUB/SmartDesktop/issues/46) | 无SDK部署/卸载/回退 → 离线/隐私/安全边界测试 |
| C | [C-07](https://github.com/WWK-HUB/SmartDesktop/issues/45) | 扫描/规划/CPU/内存性能实测 |
| D | [D-10](https://github.com/WWK-HUB/SmartDesktop/issues/47) | 至少2小时闲置与100次循环、资源释放/故障恢复 |

**本阶段审查：**C审A-13/B-10/B-11；B审C-07/D-10。

四人使用第六阶段同一包；逐项记录通过/失败/未执行原因。每个失败建Bug、指定负责人和复测方法，汇入C-09。测试执行报告合格可关闭对应报告卡，产品仍须在第九、十一阶段达到严格标准。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第8阶段。

## 第八阶段：真实用户走查

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | —（审查/支持） | 协助组织参与者，保留原始真实结果 |
| B | —（审查/支持） | 审查C-08，核对反馈与缺陷记录 |
| C | [C-08](https://github.com/WWK-HUB/SmartDesktop/issues/18) | 组织真实3–5人可用性走查并记录问题 |
| D | —（审查/支持） | 协助提供候选包与测试环境 |

**本阶段审查：**B审C-08。

使用前序已冻结候选包组织真实参与者，不用模拟问卷或Agent代替真人。若前序问题使走查无法进行，先登记阻塞Bug并安排独立修复批次；修复合并和必要复测后再走查，不假填完成。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第9阶段。

## 第九阶段：分批修复缺陷并统一复测

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | 按实际新建Bug Issue分工 | 按归属修复界面/编排Bug；审查C-09 |
| B | 按实际新建Bug Issue分工 | 按归属修复Shell/执行/恢复Bug |
| C | [C-09](https://github.com/WWK-HUB/SmartDesktop/issues/48) | 汇总缺陷、分批分工、组织统一复测；修复规划Bug |
| D | 按实际新建Bug Issue分工 | 按归属修复存储/Zones/打包Bug，重建修复候选包 |

**本阶段审查：**A审C-09；各Bug修复PR由作者之外的对应模块审查人检查，公共接口变更请受影响成员共同审查。

C-09是总协调卡，实际修复按新建Bug Issue分配ABCD；未知缺陷不预造编号。同批仅安排可独立修复的Bug，有跨角色前置就分下一批。每批修复PR分别审查合并，D协助重建候选包，原测试负责人复测受影响场景；循环至阻断/高严重度未解决缺陷为0后，才能关闭C-09并进入第十阶段。

本阶段例外：新增Bug各用独立任务分支/修复PR，按[协作说明](../GITHUB_WORKFLOW.md)使用start-task.ps1；C-09仍由C提交phase/09-c汇总PR。A/B/D没有预置的第九阶段主责卡，不用start-phase强行建空阶段分支。组长除阶段检查外，还须逐项核对实际Bug的审查、合并和复测。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第10阶段。所有实际修复Bug也必须闭环。

## 第十阶段：固化最终候选包

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | —（审查/支持） | 核对功能范围和用户说明 |
| B | —（审查/支持） | 协助最终干净环境冒烟 |
| C | —（审查/支持） | 审查D-11，确认新包与回归证据对应 |
| D | [D-11](https://github.com/WWK-HUB/SmartDesktop/issues/43) | 固化最终候选包及版本/源码commit/SHA-256 |

**本阶段审查：**C审D-11。

包、源码commit、版本、SHA-256和测试证据必须对应；最终包在干净环境冒烟。若内容变化影响前序结论，补做相关回归，不能照搬旧包的通过记录。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第11阶段。

## 第十一阶段：完整产品验收

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-14](https://github.com/WWK-HUB/SmartDesktop/issues/49) | 组织完整P0+P1产品验收并汇总证据 |
| B | —（审查/支持） | 共同审查A-14，核对执行/恢复与部署 |
| C | —（审查/支持） | 共同审查A-14，核对规划/性能/UAT/缺陷 |
| D | —（审查/支持） | 共同审查A-14，核对持久化/Zones/最终包 |

**本阶段审查：**B、C、D共同审A-14；A组织和修改，不能代签三人的结论。

核对全部45项必需产品任务及真实G1/G2/G3、完整功能、性能、稳定性、隐私、部署、真人UAT。验收未过先回到缺陷修复与复测；通过后才允许课程材料定稿和最终展示准备。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第12阶段。

## 第十二阶段：准备课程报告与用户文档

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-15](https://github.com/WWK-HUB/SmartDesktop/issues/19) | 整理课程报告、用户手册、部署/卸载/回退和测试材料 |
| B | —（审查/支持） | 审查A-15；从另一台成员电脑核对运行说明 |
| C | —（审查/支持） | 提供真实需求/测试/分工资料 |
| D | —（审查/支持） | 提供构建、产物、版本与部署资料 |

**本阶段审查：**B审A-15。

先补齐TEAM-02的教师必交清单/截止日期，再按实际要求整理；未知课程要求不代填。报告只描述已验收能力，29份真实调查与71份模拟演示严格区分。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第13阶段。

## 第十三阶段：准备展示与答辩

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | —（审查/支持） | 审查C-10，核对展示内容与验收范围 |
| B | —（审查/支持） | 协助演示执行/恢复与失败拒绝场景 |
| C | [C-10](https://github.com/WWK-HUB/SmartDesktop/issues/50) | 制作PPT/演示脚本/答辩材料并组织排练 |
| D | —（审查/支持） | 协助演示Zones/持久化，核对展示用包 |

**本阶段审查：**A审C-10。

展示用第十一阶段验收通过的同一版本，覆盖扫描、人工修正、自定义/锁定、Native/Zones、快照恢复和安全拒绝。准备实际可核验的备用证据，并按教师允许的环境排练。

**完成后：**按上方五步完成提交→审查→修复复核→全部合并→main CI与阶段核对，再由组长统一通知第14阶段。

## 第十四阶段：最终展示与交付大作业

| 成员 | 本阶段要完成的Issue（按顺序） | 主要工作 |
|---|---|---|
| A | [A-16](https://github.com/WWK-HUB/SmartDesktop/issues/51) | 归档源码、验收包、报告/手册、测试与分工证据 |
| B | —（审查/支持） | 协助检查接收者可运行的应用和说明 |
| C | —（审查/支持） | 提供已审查的展示/答辩材料并参与最终展示 |
| D | —（审查/支持） | 审查A-16，复核压缩包、版本/哈希与材料完整性 |

**本阶段审查：**D审A-16；组长核对教师必交项并执行最终提交。

组长按教师真实要求核对提交清单与渠道；D检查另一位成员下载/解压/运行及文件完整性。材料或软件有影响验收的变更时先补审查与验证，再进行最终展示并提交大作业；提交人记录真实提交时间和回执，不由Agent代填。

**最后一步：**A-16材料齐全、D审查通过、归档PR合并且main CI成功后，由组长确认全部材料与已验收包一致，组织正式展示/答辩并向教师提交；核对真实回执与归档副本后，本次必做流程结束。

## 组长每次通知可以复制这段

```text
现在开启第【N】阶段：【阶段名称】。
统一基线main SHA：【40位SHA】。
A：【本阶段Issue顺序，或审查/支持】
B：【本阶段Issue顺序，或审查/支持】
C：【本阶段Issue顺序，或审查/支持】
D：【本阶段Issue顺序，或审查/支持】
请按本阶段表格找审查人。同一人多卡在一个阶段分支连续完成，交一个PR。
本轮反馈时间：【按实际安排填写】；遇到问题写Issue/交接并通知组长。
全部审查合并、main CI通过后，我再通知下一阶段；不要自行提前开工。
流程文档：docs/team/LEADER_WORKFLOW.md
```

## 组长和成员要用的最少命令

组长每阶段开工前获取统一SHA：

```powershell
git fetch origin
git rev-parse origin/main
```

有主责任务的成员开阶段分支（将A、1和SHA换成本轮实际值；只有审查/支持的成员无需运行）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-phase.ps1 -Role A -Phase 1 -BaseCommit 组长公布的40位SHA
```

第九阶段新建Bug的修复分支按该阶段例外处理，不套用以上空角色阶段分支命令。

同一人完成本阶段全部任务后运行verify并检查diff，再提交/推送本人分支，按[GitHub简明说明](../GITHUB_WORKFLOW.md)创建PR。第一阶段分支是phase/01-a等，第二阶段是phase/02-a等；不沿用上一阶段分支。

组长在所有本阶段PR合并后检查（把1替换为实际阶段号）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-phase.ps1 -Phase 1 -CheckRemote
```

返回WAIT就按原因补齐。检查通过仍须人工核对G1/G2/G3、UAT和产品验收证据。第十四阶段完成后不必开启可选AI阶段；以展示/提交回执和归档完成结束。

阶段切换由已授权且登录GitHub CLI的负责人维护[phase-plan.json](../phases/phase-plan.json)的currentPhase、[开发入口](../START_HERE.md)及成员当前阶段提示，经计划PR审查合并后同步标签：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/sync-backlog.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/sync-backlog.ps1 -Apply
```

同步后公布最新main SHA。首次开第一阶段无需把currentPhase从1改成其他值；第十四阶段结束后也无需改为15。
[第一阶段目录边界/PR编号示例](../phases/PHASE_01.md) · [全部任务与验收细节](../tasks/README.md) · [Agent工作约定](../agent/README.md)
