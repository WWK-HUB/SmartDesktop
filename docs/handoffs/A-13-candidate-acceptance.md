# A-13 候选包功能与键盘 / DPI 验收

关联 [#44](https://github.com/WWK-HUB/SmartDesktop/issues/44)。候选版本 `0.1.0-rc.1`，源码提交 `33ea5df5a8021b46462c5074fa6333f110106337`，ZIP SHA-256 `91B8D9BADF2BB8D77C0B6E45B23A52996E07695D076CC1DD6C28A2E6909A833E`，EXE SHA-256 `67FE58BABBC7FC1AB36D750A52290265DBAC846A8FD07E2FCBF5841013C3FD5B`。使用已解包的 EXE 与隔离数据根在 SD-Win11-Reval 的普通交互会话执行。Windows 11 26100，1280×800 单屏，`GetDpiForWindow` 回读 96 与 120。

## 需求与页面

| 需求 / 页面 | 检查结果 | 证据 |
| --- | --- | --- |
| FR-01 首页扫描 | 实机通过。扫描 12 项、可进入分类；扫描不完整阻写。 | [B-08](../testing/b-08-candidate-regression-20261121.md) 的 G1、A-13 实机 UI |
| FR-02 分类修正 | 实机通过。使用分类选择与应用按钮，覆盖写入隔离数据根。 | `a13-120/summary.json` 与 `manual-category.png` |
| FR-03 模板规划 | 同包模块的可复算、冲突检查通过；实机生成 Native 预览。 | [B-08](../testing/b-08-candidate-regression-20261121.md) T01–T03、A-13 预览 |
| FR-04 锁定与未知占位 | 同包模块通过锁定与占位；真实界面测试记录见下文。 | [B-08](../testing/b-08-candidate-regression-20261121.md) T04/T06、A-13 模板录入 |
| FR-05 预览、确认与取消 | 两种 DPI 均显示确认对话框、可取消，前后桌面坐标指纹一致。 | `a13-96`、`a13-120` |
| FR-06 快照 | 实机通过，真实整理先保存快照并回读。 | [B-08](../testing/b-08-candidate-regression-20261121.md) G2、[B-09](B-09-candidate-reopen.md) |
| FR-07 执行结果 | 实机的普通整理和恢复及逐项回读已有复验。注入测试覆盖部分成功和 Unknown；正常生产窗口尚缺部分成功和 Unknown 的结果页证据。本轮实际恢复失败的诊断单列。 | [B-08](../testing/b-08-candidate-regression-20261121.md) G2、[B-09](B-09-candidate-reopen.md)、随包 Mock |
| FR-08 历史与恢复 | 实机通过。从历史页删除测试副本中的一条快照，其他条目保留；同包跨进程曾真实恢复并匹配指纹。本轮另一次同进程恢复失败见下文。 | `a13-120/summary.json`、[B-09](B-09-candidate-reopen.md) |
| FR-09 自定义模板 | 见下文模板录入。类别次序有同包模块测试。 | [B-08](../testing/b-08-candidate-regression-20261121.md) T03/T04、A-13 |
| FR-10 Zones 显隐、异常降级 | 同包实机显隐通过。另有同生产源码构建的双 DPI G3，包含 Explorer 重启后失效降级；源范围 `git diff 235a0ff..33ea5df -- src` 无差异。 | [B-09](B-09-candidate-reopen.md)、[双 DPI G3](../testing/phase-04-g3-isolated-20261121.md) |
| FR-11 纯视觉不写坐标 | 同包实机显隐前后指纹一致。 | [B-09](B-09-candidate-reopen.md) |
| FR-12 设置与离线规则 | 实机保存后重开可见规则；断网后生产扫描、分类与预览均可用，配置默认关闭 AI。 | [B-09](B-09-candidate-reopen.md)、[B-11](B-11-offline-privacy-audit.md) |

## 键盘、显示和模板

| 检查 | 100% | 125% |
| --- | --- | --- |
| 实际窗口 DPI | 96 | 120 |
| Tab 导航 | 通过 | 通过 |
| 无执行结果时的禁用说明 | 通过 | 通过 |
| 预览二次确认与取消 | 通过，坐标未变 | 通过，坐标未变 |
| Alt+1、2、3、4、6、7 | 失败 | 失败 |
| 已有结果时的 Alt+5 | 未执行，125% 实测遇到恢复故障 | 失败 |

Alt 数字键由隔离 VM 的实际键盘输入驱动。125% 下从真实执行结果切到设置页，再按 Alt+5，页面保持设置。失败均归入角色 A 的 [#101](https://github.com/WWK-HUB/SmartDesktop/issues/101)，该 issue 记录复现与修复后逐键回归要求。

同一次 125% 实机用默认 Native 模式整理 12 个项目，结果页报告 2 项移动、10 项原位。立即从历史预览并确认恢复，约 42 秒后记录 `SHELL_WRITE_FAILED`，独立回读表明两个合成图标仍在排列后的坐标。另一次同包恢复在 B-09 通过。本次失败归入角色 B 的 [#102](https://github.com/WWK-HUB/SmartDesktop/issues/102)，保留诊断和坐标差异。随后仅在隔离桌面复位两个合成图标，独立指纹回到本次测试前。

125% 的初次模板输入与已有矩形相交，应用拒绝保存。重启后一次连跑中分类状态失效，测试脚本停在模板入口。以显式重扫后单独进编辑器、移动办公区域到空闲矩形的条件复测，保存了新模板并回读到区域及一个锁定键。候选程序窗口再次回读 120 DPI，坐标指纹一致。

包内运行 `--ui-self-test` 得到 153 项通过、0 条绑定错误。此方式用 Mock 注入部分成功、Unknown、坏数据和重入，并检查 WPF 路由、显示和禁用逻辑。B-08 的候选程序集测试覆盖原生模块的超时、待决与零写入判断。实际 UI 的按键结果使用独立桌面会话取得。

交互脚本用于控制并读取候选程序，另用桌面探针比较原始项和坐标。证据位于 `artifacts/maintainer-20261121/evidence/` 下的 `a13-96`、`a13-120`、`a13-ui-mock` 、`a13-120-final`、`a13-120-editor`、`a13-result-alt5` 与 `a13-dpi-config`。宿主 CI 继续运行 `scripts/verify.ps1` 和仓库原有验证流程。

## 自审记录

复核同包哈希、DPI 回读、组合键后的页面控件与禁用提示、确认对话框、桌面前后指纹、同包历史/恢复/显隐证据及双 DPI G3 的源码对应。已记录普通交互通过项、组合键失败和候选包 Mock 的结果。恢复故障尚待复现与定位，100% 下执行后的 Alt+5 和生产窗口部分成功／Unknown 仍缺实机证据，且单屏 VM 无法代表混合 DPI 多屏。C 角色独立人类审查在[本轮偏差登记](../deviations/maintainer-closeout-20261121.md)中为未满足。#44 保持打开，后续由 C-09 回归缺陷并补场景，产品发布门槛由 A-14 核验。
