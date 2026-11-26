# SmartDesktop

2026-11-22 AI 独立开发规则以 [ADR-0006](docs/decisions/ADR-0006-ai-single-owner-workflow.md) 为准：A-17/#52、C-11/#53、C-12/#54 统一由用户本人（项目负责人）负责，旧编号不再表示 A/C 分工；可跨模块在同一功能分支连续开发，不等待 B/D 协作审查或原四阶段开启，按负责人自审如实记录。本文旧成员/阶段规则对本扩展有冲突时由该例外覆盖；其他任务及技术/实机验证要求保留。

「智能整理」可配置 OpenAI / Anthropic 兼容服务，授权后按要求建议桌面分区名称和图标归属。真实文件、文件夹和独立可执行程序使用原路径。只有确认收纳的桌面快捷方式会在独立备份通过校验后移出桌面。「分区」页可以恢复已收纳项目，失联或同名冲突的项目会保留待处理记录。首次设置和支持范围见[智能整理使用指南](docs/AI_ORGANIZING.md)。

全部操作集中在一个管理窗口。「分区」页的现有分区和已收纳项目默认折叠，点击标题可展开管理。窗口默认 1000×680 DIP，窄屏时导航换行、页面内滚动。首次打开正式应用时，新手教程会提示开启登录自启动，并说明如何手动打开应用和恢复桌面。完成或跳过后，仍可从主窗口右上角「新手教程」或按 F1 重新打开。

使用右上角「新建分区」在 Windows 桌面右侧添加卡片。宽屏双列，窄屏单列。拖入支持收纳的快捷方式后在主窗口确认，拖回桌面可恢复，拖到资源管理器可导出副本。其他本地文件和文件夹可拖入添加引用。单击图标可打开项目，拖动可在分区内排序或跨分区移动。卡片菜单或分区页可改名、调整顺序；分区与图标列表会在下次启动时恢复。关闭主窗口后可从系统托盘打开管理窗口或退出。

在「设置 → 收纳与恢复」可查看默认的 Windows 文档位置、选择本机目录或导入恢复清单。应用将快捷方式及其备份保存在同级的「SmartDesktop 收纳」与「SmartDesktop 恢复备份」，两者都在应用数据目录之外。升级后可在「分区 → 已收纳项目」迁移旧版收纳，应用先复制并校验，再更新分区引用。旧副本会保留。

点击桌面右侧把手可收起或固定分区，悬停可临时展开。拖动分区标题可排序，拖动卡片左下角可调整高度和列宽。应用会记住分区顺序、尺寸和侧栏固定状态。「设置」可开启登录 Windows 后自动启动，登录时应用驻留托盘。

「小组件」页可以添加天气、时钟、月历、倒数日和专注计时。组件与文件卡片在桌面侧栏自由混排，拖动标题可排序，也可从卡片菜单前移、后移和切换宽度。在「设置」或托盘菜单开启「桌面分区置顶」后，侧栏会显示在普通窗口上方。天气使用 Open-Meteo 非商业免费接口，由用户手选城市。其他组件可离线使用，无需配置模型。

「个性化」页提供拖动选色、常用配色、十六进制颜色、背景透明度和圆角。文件分区、小组件和侧栏把手实时同步配色及透明度，设置会自动保存。

成员与Agent开工先看[各阶段各成员Issue完成安排](docs/phases/MEMBER_ISSUE_SCHEDULE.md)：包含4阶段顺序、每卡GitHub编号/审查人、分支和完成规则。只做已开启阶段本人任务，资料冲突先由组长核对。

Windows 桌面图标整理课程项目。四阶段 33 张开发卡的开发流程已结束（2026-11-20 记录开发基线，见[第四阶段任务单](docs/phases/PHASE_04.md)）；成员因不可抗力退出，本阶段审查按[单维护者推进模式](docs/GITHUB_WORKFLOW.md)登记为已披露偏差，不是他人审查。#28 的隔离重启复验与角色审查仍待补齐。后续暂缓项、候选包、验收与交付见[暂缓清单](docs/tasks/DEFERRED.md)。
当前产品以桌面分区、智能整理和本机收纳恢复为入口。后续产品改动以最新的 `origin/main` 为基线开分支。坐标整理、模板和 Zones 的开发验证仍可用项目测试和命令行入口运行。

按[第四阶段任务单](docs/phases/PHASE_04.md)连续实施，A 交一个阶段 PR。专项测试、打包与交付另行安排。

**组长通知全组请用[开发流程表：第1～4阶段与逐阶段审查](docs/team/LEADER_WORKFLOW.md)。**

**第一次使用先读 [开发入口](docs/START_HERE.md)。AI 编程工具先读 [AGENTS.md](AGENTS.md)。**

当前开发范围为第1～4阶段33张功能/集成任务；专项测试、打包、验收与交付暂缓，见[暂缓清单](docs/tasks/DEFERRED.md)。完整需求仍保留。
A-09 只是基础闭环；全部必需工作汇入 A-14 后，才进入课程交付和演示。
具体范围与责任见[完整开发计划](docs/PLAN.md)和[需求覆盖表](docs/tasks/COVERAGE.md)。

## 启动与开发自检

在 Windows 11 x64 安装 Git 和 `global.json` 指定的 .NET SDK，然后在仓库根目录运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\doctor.ps1 -Member A -Verify
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-demo.ps1
```

将 `A` 换成自己的角色。上面的演示脚本显式传入 `--mock`，只使用合成数据；快照仅在本次演示会话内。
正常启动 SmartDesktop.App 不需要开关，默认使用 Native。启动只读探测；整理和恢复需要逐次确认。本机数据默认保存在 `%LOCALAPPDATA%\SmartDesktop`，不支持的显示环境会提示原因。分区支持单显示器 100%/125% 缩放。
`--startup-check` 可只读检查启动，输出能力与写入调用计数，不输出桌面文件名或路径。

## 常用入口

| 内容 | 入口 |
|---|---|
| 组长启动与剩余事项 | [启动检查表](docs/team/STARTUP_CHECKLIST.md) |
| GitHub 网页 + 本地 Git 的完整流程 | [协作手册](docs/GITHUB_WORKFLOW.md) |
| A/B/C/D 工作范围 | [成员任务](docs/members/README.md) |
| 编译级公共接口 | [Contracts](docs/CONTRACTS.md) |
| AI 启动提示词与上下文 | [Agent 入口](docs/agent/README.md) |
| 任务与依赖、排期 | [开发计划](docs/PLAN.md)、[任务清单](docs/tasks/README.md) |
| 自动化与真实 Windows 测试 | [测试说明](docs/testing/README.md)、[G1–G3](docs/testing/G1-G3.md) |
| 当前准备状态与证据 | [准备报告](docs/PREPARATION_REPORT.md) |

需求基线为根目录 `SmartDesktop_开发准入软件设计说明书_V2.0.docx`。
供 Agent 直接阅读的[全文与图示导出](docs/design/V2.0-extracted.md)保留表格和原型图。
代码层细节见 [ADR-0001](docs/decisions/ADR-0001-contract-details.md)，未改写原始文档。
仓库不包含真实问卷原始数据；需求口径是 29 份真实样本，71 份模拟不得合并冒充真实调查。

## 工程结构

- `src/SmartDesktop.Contracts`：共同 DTO、接口、枚举、JSON、摘要和校验。
- `src/SmartDesktop.App`、`Application`：A 的 WPF 和编排边界。
- `src/SmartDesktop.Shell.Windows`：B 的只读扫描、受控写入、恢复与调用追踪。
- `src/SmartDesktop.Planning`：C 的离线分类和确定性布局。
- `src/SmartDesktop.Storage`、`Zones`：D 的持久存储与分区视觉适配器。
- `src/SmartDesktop.Mocks`：内存桌面、存储、固定夹具和视觉状态。
- `tests`：公共边界、Mock 流程测试及明确跳过的实机关卡。
- `tools/SmartDesktop.DevHarness`：无需 UI 的九场景演示验证。
- `.github`：CI、Issue 和 PR 模板。

课程用途与仓库私有可见性不等同于开源授权；目前未擅自添加开源许可证。
