# B-08 候选包回归交接

关联 [#17](https://github.com/WWK-HUB/SmartDesktop/issues/17)。候选版本 `0.1.0-rc.1`，应用提交 `33ea5df5a8021b46462c5074fa6333f110106337`，ZIP SHA-256 `91B8D9BADF2BB8D77C0B6E45B23A52996E07695D076CC1DD6C28A2E6909A833E`。

使用同一 ZIP 的候选程序集完成 397 项模块测试。T01–T16 及 G1/G2 中间检查点的逐项结果见[回归矩阵与实机记录](../testing/b-08-candidate-regression-20261121.md)。

自动排列拒绝码导致旧关卡误报的缺陷已修正并在同一候选包上复测通过。原始失败 TRX 与修正后 TRX 一并保留。 [#93](https://github.com/WWK-HUB/SmartDesktop/issues/93)

中间检查点已完成。D 角色独立审查见[本轮偏差登记](../deviations/maintainer-closeout-20261121.md)，保留为未满足。实机覆盖一个 Windows 11 x64、125% 单屏环境，G2-06 的历史 DPI 差异通过故障驱动注入。
