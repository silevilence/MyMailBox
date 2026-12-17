# 98 按原始需求逐项完成发布前验收

Spec: 000-mymailbox
Status: needs-info
Progress: in-progress
Type: task
Scope: 必做
Estimate: 2–3 人日
Requirements: REQ-01, REQ-02, REQ-03, REQ-04, REQ-05, REQ-06, REQ-07, REQ-08, REQ-09, REQ-10, REQ-11, REQ-12, REQ-13, REQ-14, REQ-15, REQ-16, REQ-17, REQ-18, REQ-19, REQ-20, REQ-21, REQ-22, REQ-23, REQ-24
Blocked by: 81, 83, 84, 85, 52, 94, 97, 27, 28, 54, 57, 36, 37, 38, 39

## Parent

[000-mymailbox · MyMailBox 开发规格](../spec.md) · [需求覆盖矩阵](../coverage.md) · [任务索引](../index.md)

## What to build

对需求覆盖矩阵逐条记录实现、测试证据、限制和阻塞，形成是否满足原始需求的结论。

本任务应交付可独立演示或验证的完整行为，包含所需数据、服务、UI、插件接入和错误处理；技术路线及通用完成标准见父规格。

## Acceptance criteria

- [ ] 必做项全部有证据，公司实际 Exchange 路线、QQ/163、Outlook.com、POP3、配置/PST 导入不能仅凭通用接口勾选。
- [x] 条件项记录采用/不采用及理由，未确认扩展不被伪装为完成，也不无故阻塞原始需求。
- [x] 只在用户届时明确要求发布时执行 changelog→提交→Tag→push；此任务的完成不自动触发发布。

## Blocked by

- [81 完成键盘与无障碍的核心使用路径](81-ux-acceptance.md)
- [83 达到长列表搜索阅读和后台任务性能目标](83-performance.md)
- [84 联调各提供者的故障与恢复矩阵](84-reliability.md)
- [85 受控地自动回复转发与调用外部动作](85-automatic-replies.md)
- [52 完成 PST 复杂邮件的保真与异常报告](52-pst-fidelity.md)
- [94 验证每一类内置能力都可被外部实现替换](94-extensibility-audit.md)
- [97 完成安装迁移与故障恢复的使用指引](97-user-guides.md)
- [27 用可替换地址建议完成收件人输入](27-address-suggestions.md)
- [28 安排稍后发送并取消尚未发送的邮件](28-scheduled-send.md)
- [54 识别可转换的 Outlook 规则子集](54-rules-import-spike.md)
- [57 将邮件导出为 PDF HTML 和纯文本](57-readable-export.md)

- [36–38 公司 ActiveSync 路线](36-ews-read.md)，按 35 的部署结论验收
- [39 Microsoft 365 组织账户](39-exchange-online.md)，独立纳入首版

## 外部条件与范围

依赖实际公司路线任务、各授权账户实测，以及已确认范围；见总览的条件依赖门槛。

本项属于必做或必要支撑；模拟/准备工作不能替代要求的真实集成验收。

条件门槛：公司邮箱门槛与可靠性联调相同；规则导入必须有评估结论，结论可行且纳入范围时还需完成转换任务。可选项只有明确采用后才加入验收。

## 验证与交付记录

### 2026 年 12 月 17 日首版核对

按用户确认的 01–98 范围实现，包含 Microsoft 365 工作或学校账户。99–108 暂不加入。首版功能已在本地实现，真实邮箱和测试 Release 验收仍然保留。状态按各项完整验收标准统计，82 项完成、15 项进行中、1 项阻塞。另有 10 项首版外扩展未启动。

本轮从 337a025 开始。先逐项定向验证，再集中执行以下检查。所有邮件、附件和账户均来自本地测试工作空间或既有离线样本。

- 构建使用 .NET SDK 10.0.301、锁定还原和本机缓存的 50 个包。初次运行 [ci-build.ps1](../../../scripts/ci-build.ps1) 对应 36f6ee0。修复帮助导航测试和正文切换后，以 0b4c7c2 重新核对最终构建。默认非界面检查输出 82 条 PASS，另有发布、安装包和流程演练记录。无 AOT、裁剪或捆绑运行时。最终构建零警告、零错误。
- 通用收发、预设和故障测试使用本机 JDK 21、GreenMail 2.1.15 及隔离回环证书。测试服务器只监听本机。未连接 QQ、163、个人微软、组织租户或公司邮箱。授权、限流、条件访问和 ActiveSync 场景使用本地传输替身。
- 复用 [PST 对照脚本](../../../scripts/check-pst-fixtures.py) 和两种现有 PST 样本。[规则采集脚本](../../../scripts/inspect-outlook-rules.ps1)只执行自检。测试使用进程隔离的注册表和沙盒里的虚构 Profile，不访问用户的 Outlook 数据。
- 在同一个断网 Windows Sandbox 内完成桌面自动化。使用 .NET 10.0.12、WebView2 159、192 DPI、6 GiB 内存、关闭虚拟 GPU。初次通过缺运行时提示、安装后 89 个文件校验、组织账户、Graph 离线翻页和重连、办公流程、原生插件、性能、更新和卸载。两处问题集中修复后，复验 protocols、office-workflow 和完整 UI。11 组界面自动化的最终状态和输出日志均已核对。插件选择器完成 30 次注册和卸载，原生高级控件按提示在退出时释放。详见[正文切换](23-composer.md)和[帮助主题](97-user-guides.md)。
- 仅在回环测试中传输一次本地安装包，停服后从缓存复核签名并准备交接。沙盒升级以 36f6ee0 的本地安装包及临时 0.1.1 构建验证，临时版本号未写入项目。升级后保留邮件、归档、草稿、账户、规则、插件数据和独立备份，已执行的复制和服务器未确认的投递都没有重放。外部平台未上传、下载或发布资产。
- 本机原始证据保留在忽略目录 `artifacts/first-edition-20261217/` 下。包含 ci-final.log、loopback、pst、update-loopback.log 和 ui-results。只把脱敏结论写入工单。
- 最终安装包为本地构建的 MyMailBox-V0.1.0-win-x64-setup.exe，30,882,477 字节，SHA-256 为 `74ae48e2fcb971d3c2ec24b58d743a49b895c015ac3f90fdc694469c7f9f7800`。核对最终发布清单的 89 个文件，另比对桌面复验与最终发布目录中 10 个应用模块的方法体字节及托管资源，结果一致。未把本地版本发布到 GitHub。

### 桌面性能

测试主机为 Intel Core Ultra 7 165U。每档复用一份已索引数据库副本，在新的应用进程中打开并预热目录，后台归档同步推进。每类采集 10 次，取第 95 百分位。分页大小 50，窗口实际生成列表项 4 个。

| 邮件数 | 翻页 | 打开邮件 | 搜索首批 | 取消反馈 | 滚动帧间隔 | 进程峰值 | 进程读取 / 写入 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 万 | 58 ms | 85 ms | 147 ms | 25 ms | 31.8 ms | 208 MiB | 242 / 1.3 MiB |
| 10 万 | 48 ms | 70 ms | 1006 ms | 28 ms | 31.9 ms | 210 MiB | 1767 / 1.4 MiB |

两档均满足 [83 的本地门槛](83-performance.md)。滚动期间没有超过 50 ms 的帧，两档均在测量期间完成 2 封后台归档。结果适用于这些样本和该环境。

### 需求与本地证据

| 需求 | 首版实现和本轮验证 |
| --- | --- |
| REQ-01、02 | .NET 10、Avalonia、win-x64 框架依赖发布。安装前验证缺少运行时的提示，安装后逐个核对程序文件。卸载默认保留数据，选择移除默认工作空间时需二次确认。 |
| REQ-03 | 检查 GitHub 更新、筛选版本、验证 appcast 与安装包、交给更新助手安装。update-checks、update-install、update-loopback 与离线升级验证。真实 Release 见 92、93。 |
| REQ-04 | CordiSharp 插件生命周期、依赖和授权，使用 extension-matrix、mailbox-provider、import-plugin、task-plugins 等检查第二实现。 |
| REQ-05 | 本地、通用 IMAP/SMTP、POP3、QQ 和 163 预设经回环验证。个人和组织 Graph 分别验证读写、草稿、移动、增量及过期恢复。exchange-eas 覆盖 ActiveSync 的设备同意、同步、收发和标记。实际服务商与公司部署仍待验。 |
| REQ-06 | outlook-import、outlook-registry 与桌面模拟 Profile。已识别的配置可预览和映射，仅有名称与地址时先选类型，再到相应账户重新授权。 |
| REQ-07 | 复用 Unicode 和 ANSI PST，分别通过 51 和 18 项比对，样本未记录保真损失。产品导入比对 35 和 3 个附件字节，测试损坏、截断、磁盘写满及进程中断恢复。 |
| REQ-08 | 规则采集脚本自检和 outlook-rules 按同一批原文验证地址、邮件头、例外、动作顺序和同账户复制。转换到停用草稿，未知项单列报告，待在真实存储两端对照。 |
| REQ-09、10 | 导出原文、归档、PDF、HTML、文本、附件及元数据。search-fields、search-conditions 及 IMAP 检查覆盖发件人、收件人、抄送、内容和多条件组合。地址匹配忽略显示名称。 |
| REQ-11 | receive-rules、rule-preview、rule-stages、cloud-rules 验证试运行、异常重试、历史基线和新邮件处理。云端规则整理已下载副本，手动和后台同步都可补齐待下载原文。 |
| REQ-12 | recurrence、cron、schedule-recovery、task-events 与 task-events-live 验证定时、错过补跑、重复事件、任务依赖、收件、发送和同步触发。 |
| REQ-13、14 | task-conditions、task-targets、task-archive 验证阈值、独立账户范围、条件组合和目标快照。已下载目录可计数，不能由本地副本推算整箱配额。 |
| REQ-15 | task-actions、task-archive-live、transfer-live、automatic-mail-live 验证指定目录移动、按月归档、复制、通知和受控外发。移除来源前重查批准和目标副本，发送范围变化需要再次确认。 |
| REQ-16、17 | selectors、profiles、configuration、upgrade 覆盖选择、配置热加载、核心快照、替换、回滚和独立资源释放。桌面另测原生插件停用。 |
| REQ-18 | accounts 和桌面操作覆盖多个同类型账户、名称、别名、颜色、标签、排序、收发能力和稳定引用。个人与工作账户各自登录、追加授权和断开。 |
| REQ-19、20 | office-workflow、protocols、drafts、compose-parts、compose-live 验证收信阅读、窄窗口、写信、草稿恢复、发信身份、附件与内联图、回复转发和收件人隐私。 |
| REQ-21 | multi-sync 覆盖十个账户，provider-faults 覆盖限流、授权恢复和事务回滚。下载中断时依赖正文的任务等待，其他邮箱的任务可继续。 |
| REQ-22 | mime、html、remote、attachments、encoding 验证多语言、HTML 隔离、远程内容拦截及按范围放行、损坏回退和附件处理。 |
| REQ-23 | 复用 1 万和 10 万封已索引样本，后台归档时测试翻页、打开普通邮件、搜索和取消，见性能表。 |
| REQ-24 | actionlint 校验两个工作流。test-release 与 test-publish-release 在隔离样本中核对 V/v、非法版本、版本与提交不匹配、变更记录、预发布、签名、断点续传和公开资产只读复核。本项目没有新增 Tag、推送或发布。 |
| SUP-01、02 | storage、backup、transfer-recovery、diagnostics、release-signing 检查崩溃恢复、备份还原、原件保留、脱敏、权限和签名。临时测试密钥不进入仓库。 |

## 本轮代码复核

两次独立复核均针对从 337a025 到 6d22fc3 的实现。下列行号保留复核时的位置，修复表链接指向修复后的实现。

## Standards

1. 🔴 [AutomationArchive.cs](../../../src/MyMailBox.Mail/AutomationArchive.cs#L94) 原第 94–100、171–186 行只在开始推进时核对移动授权。前一步导出或跨邮箱复制期间若停用任务或改了目标，后续清理仍可能使用旧快照。这涉及[不可逆操作的边界](../spec.md#L83)。
2. 🟠 [AutomationView.Steps.cs](../../../src/MyMailBox.Desktop/AutomationView.Steps.cs#L77) 原第 77 行和 [AutomationSteps.cs](../../../src/MyMailBox.Mail/AutomationSteps.cs#L50) 第 50–56 行允许 IMAP 选择没有服务器映射的“已发送（本地副本）”。保存后无法执行，[收件规则](../../../src/MyMailBox.Mail/ReceiveRuleService.cs#L45)也有同类风险。见[任务动作](76-task-actions.md#L24)。
3. 🟡 [AccountsView.cs](../../../src/MyMailBox.Desktop/AccountsView.cs#L16) 原第 16–17 行分开维护名称和类型数组，[OutlookAccountsView.cs](../../../src/MyMailBox.Desktop/OutlookAccountsView.cs#L19) 又声明一次相同选项。建议让标识和名称共用同一份定义。
4. 🟡 [AutomationArchive.cs](../../../src/MyMailBox.Mail/AutomationArchive.cs#L190) 与 [AutomationSteps.cs](../../../src/MyMailBox.Mail/AutomationSteps.cs#L130) 反复传递执行记录、计划、快照、邮件和操作标识。建议将共同参数放在一起。

## Spec

1. 🔴 [77 的验收条件](77-event-tasks.md#L23)要求“收件、发送完成、同步完成……可注册触发”。[RuleInbox.cs](../../../src/MyMailBox.Mail/RuleInbox.cs#L43) 在摘要落库时发出事件，[GraphMailService.Delta.cs](../../../src/MyMailBox.Mail/GraphMailService.Delta.cs#L70) 和 [MailboxReceiveProvider.cs](../../../src/MyMailBox.Mail/MailboxReceiveProvider.cs#L114) 稍后才下载原文。慢网或中断时，任务可能按空目录跳过，恢复后漏掉邮件。
2. 🟠 [84](84-reliability.md) 要求“错误分类和恢复入口一致”。[GraphAuthorization.cs](../../../src/MyMailBox.Mail/GraphAuthorization.cs#L80) 找不到原授权身份时给出普通异常，[统一收件箱](../../../src/MyMailBox.Mail/UnifiedInboxService.cs#L162) 无法给出针对性的登录引导。
3. 🟠 [规格](../spec.md#L48)要求“选择器支持识别、搜索、能力过滤和稳定引用”。[动作目录](../../../src/MyMailBox.Desktop/AutomationView.Steps.cs#L77) 原先会列出来源本身、不支持的远程目标和 POP3 跨邮箱移动目标，直到预览或保存才拒绝。未发现额外扩展范围。

实现规范共 4 项，首要问题是撤销批准后仍可能清理原件。规格符合性共 3 项，首要问题是云端收件事件丢失。

## 复核处理结果

| 编号 | 发现与决策 | 核实、修复和验证 |
| --- | --- | --- |
| Q1 🔴 | 操作原件前的批准检查，✅ 采纳 | 在前一步和目标副本写入后均能复现撤销授权。[执行前重查](../../../src/MyMailBox.Mail/AutomationArchive.cs#L107)与[清理前回调](../../../src/MyMailBox.Mail/AutomationArchive.cs#L210)保留已验证的副本并阻止清理。1219fad，[撤销授权测试](../../../tests/MyMailBox.Checks/AutomationActionChecks.cs#L123)和 task-archive-live 通过。 |
| Q2 🟠 | IMAP 本地副本的目录能力，✅ 采纳 | 本地副本没有对应的 IMAP 目录。[目录能力判断](../../../src/MyMailBox.Contracts/SavedSearch.cs#L9)和[保存校验](../../../src/MyMailBox.Mail/AutomationSteps.cs#L54)现共用条件。713a478，task-actions、receive-rules 与指定 IMAP 目标实测通过。 |
| Q3 🟡 | 账户类型重复声明，✅ 采纳 | 原先必须同步维护名称和索引。[统一选项](../../../src/MyMailBox.Desktop/AccountProviderChoices.cs#L10)将标识与名称绑定，保留两处的显示顺序。36f6ee0，accounts、outlook-import、outlook-registry 和沙盒两条组织入口通过。 |
| Q4 🟡 | 移动时传递成组参数，✅ 采纳 | 归档和组合动作都需要同一份来源信息。[MoveWork](../../../src/MyMailBox.Mail/AutomationArchive.cs#L190)集中保存操作与快照。1219fad，task-actions、task-archive-live 和 transfer-live 通过。 |
| Q5 🔴 | 原文到达前漏跑任务，✅ 采纳 | [断网测试](../../../tests/MyMailBox.Checks/CloudRuleChecks.cs#L62)先复现提前跳过。[事件](../../../src/MyMailBox.Mail/AutomationSignals.cs#L33)和[下载](../../../src/MyMailBox.Mail/CloudInbox.cs#L50)现在共享等待状态，依赖原文的任务延后触发。7317d7a，cloud-rules 覆盖旧表升级、重启、重复增量、单独启用任务和无关任务。 |
| Q6 🟠 | 授权丢失提示，✅ 采纳 | [空授权缓存样本](../../../tests/MyMailBox.Checks/GraphChecks.cs#L20)复现错误分类，[静默登录](../../../src/MyMailBox.Mail/GraphAuthorization.cs#L80)现返回需要重新授权。a68f0ce，graph、graph-organization、provider-faults 通过。 |
| Q7 🟠 | 目录选择时机，✅ 采纳 | [选项列表](../../../src/MyMailBox.Desktop/AutomationView.Steps.cs#L83)根据来源与动作及时筛选。713a478，已排除同目录和不支持的远端，POP3 跨账户只可复制。task-actions 和目录能力回归通过。 |

7 条均已处理，本次复核没有需要用户裁定的代码问题。外部验收按下文范围保留。

### 仍需外部验收的 16 项

- 29、30、32、33 需真实 QQ、163 和个人微软账户验证实际授权、收发、附件和特殊目录。
- 35 的部署位置和测试目录权限尚未确认。36–38 已按 ActiveSync 路径实现，39 的组织账户独立纳入首版。真实使用前需确认本项目的微软应用注册支持组织和个人账户，并满足租户同意要求。84 仍缺各服务商及实际公司的故障恢复记录。
- 49、54、68 需带在线账户和规则的经典 Outlook，核实可读字段、重新授权、原规则和转换后的样本命中。
- 92、93 需获准的测试 Release、签名配置、实际 Actions 运行及升级证据。当前未授权发布。98 待上述外部条件满足后再作最终发布验收。

## Comments

- 2026-11-16：用户确认任务拆分后创建，尚未开始开发。

- 2026-11-19：已逐项核对 REQ-01 至 REQ-24、SUP-01 至 SUP-02，记录 ActiveSync 和规则转换选择、组织 Graph 条件、可选扩展及正式发布范围。详见 [整体验收](../../../docs/validation/2026-11-19-task-000-continuation.md)。真实服务商与公司端、本机带在线账户的经典 Outlook 和授权测试 Release 仍待验收。

- 2026-11-19：本地可执行项与真实环境的验收范围已逐项登记。34 完成；99–108 各有本地评估，未选入首版。[本轮验收](../../../docs/validation/2026-11-19-task-000-local.md)

- 2026-12-17：已明确选入组织账户。个人与组织样本分别验收，实际公司部署仍由 35 决定，保留 ActiveSync 候选。

- 2026-12-17：首版功能及组织账户已实现，本地复核和集中回归见[验证与交付记录](#验证与交付记录)。真实邮箱、经典 Outlook 有效来源和测试 Release 仍按原验收门槛保留。99–108 未纳入。
