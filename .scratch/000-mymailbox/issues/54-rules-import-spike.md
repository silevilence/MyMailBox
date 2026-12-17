# 54 识别可转换的 Outlook 规则子集

Spec: 000-mymailbox
Status: needs-info
Progress: in-progress
Type: research
Scope: 必做验证
Estimate: 2–3 人日
Requirements: REQ-08
Blocked by: 48

## Parent

[000-mymailbox · MyMailBox 开发规格](../spec.md) · [需求覆盖矩阵](../coverage.md) · [任务索引](../index.md)

## What to build

只读枚举规则及条件/动作/例外/顺序，形成转换矩阵和样本，不先承诺完整迁移。

本任务应交付可独立演示或验证的完整行为，包含所需数据、服务、UI、插件接入和错误处理；技术路线及通用完成标准见父规格。

## Acceptance criteria

- [x] 清单与本地样本区分规则能否在服务器执行，记录常见字段、目标目录和特殊动作可访问性。
- [ ] 在具备规则的 Outlook 投递存储核对可读取的源字段及客户端、服务器规则样本。
- [x] 未知条件、脚本或失效目标都有原始描述，不因无法识别而丢弃。
- [x] 明确可实现子集、无法转换项及后续任务输入；若接口不可用形成明确结论和替代指引。

## Blocked by

- [48 验证本机 Outlook 配置读取及位数边界](48-outlook-discovery.md)

## 外部条件与范围

需要允许读取规则的 Outlook Profile 与代表性规则样本。

本项属于必做或必要支撑；模拟/准备工作不能替代要求的真实集成验收。

## 验证与交付记录

本轮实施及验证见下方记录。

## Comments

- 2026-11-16：用户确认任务拆分后创建，尚未开始开发。

- 2026-11-19：新增只读规则清单与[转换矩阵](../../../docs/validation/outlook-rule-inventory.md)。PowerShell 7 离线自测通过条件、例外、顺序、停止标志、脚本、未知类型和失效目标；用户选择复用现有本地样本，其中无获准读取的有规则 Profile。未连接实际 Outlook 会话，真实代表性规则及 68 条件门槛待验。

- 2026-11-19：使用本机实际经典 Outlook 16、独立无账户 Profile 和原 ANSI PST 的副本，读到 4 封样本后，默认存储 GetRules 明确返回“此存储区不支持规则”。已核对原文件哈希、退出测试进程并恢复测试前的空 Profile 列表。清单采集在不支持的存储给出迁移指引，无法枚举的条目保留位置和原因。可执行规则的实际投递存储及服务器规则语义仍待验证。

- 2026-11-19：清单采集及转换报告已分别验证仅客户端、可在服务器执行和来源未知。实际经典 Outlook 的零账户默认存储和附加 PST 均返回“不支持规则”。有实际规则的投递存储留待统一验收。[本轮验收](../../../docs/validation/2026-11-19-task-000-local.md)

- 2026-12-17：经典 Outlook 取词按属性区分，地址条件使用 Address，主题、正文和邮件头使用 Text。检查组 outlook-rules 及 inspect-outlook-rules.ps1 -SelfTest 已用不同字段结构验证，缺失值不拼成放宽的条件。仍待有规则的投递存储实测。
