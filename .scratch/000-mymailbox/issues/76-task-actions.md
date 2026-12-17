# 76 在任务中组合复制标记导出和提醒动作

Spec: 000-mymailbox
Status: ready-for-agent
Progress: done
Type: task
Scope: 必做
Estimate: 2–3 人日
Requirements: REQ-15
Blocked by: 75, 58, 42

## Parent

[000-mymailbox · MyMailBox 开发规格](../spec.md) · [需求覆盖矩阵](../coverage.md) · [任务索引](../index.md)

## What to build

任务可以按顺序执行复制、标记、分类、保存附件、导出及通知，并查看逐步结果。

本任务应交付可独立演示或验证的完整行为，包含所需数据、服务、UI、插件接入和错误处理；技术路线及通用完成标准见父规格。

## Acceptance criteria

- [x] 动作参数使用同一账户/目录选择器，能力不支持时不能保存成可执行任务。
- [x] 失败后停止/继续/有限重试策略明确，已完成步骤不盲目重放。
- [x] 删除和永久删除独立表达，执行前有影响预览；不把所有动作都承诺可撤销。

## Blocked by

- [75 按计划把超过 30 天的邮件归档到本地](75-archive-task.md)
- [58 批量导出附件和邮件元数据](58-bulk-export.md)
- [42 在同一邮箱内复制移动和删除邮件](42-same-store-actions.md)

## 外部条件与范围

无额外已知外部条件；仍须遵守父规格的资源复用、权限和验收规则。

本项属于必做或必要支撑；模拟/准备工作不能替代要求的真实集成验收。

## 验证与交付记录

2026-11-18：检查组 task-actions 在隔离实际 SQLite 邮库验证复制、标记、分类、附件、EML、通知及垃圾箱/永久删除流程。删除确认绑定配置预览；步骤落盘后恢复只继续失败项，有限重试实测三次、继续策略保留错误计数。IMAP 未确认的复制不自动重放，远端自动导出/删除能力未经声明时禁止保存。

## Comments

- 2026-11-16：用户确认任务拆分后创建，尚未开始开发。

- 2026-12-17：微软、Exchange 和插件邮箱已下载的完整原文可以参与本地目录统计、标记、复制、导出和归档任务。保持整箱、待同步及配额未知，不开放云端自动删除。cloud-rules 用组织账户样本验证预演无写入、复制及导出，task-actions、task-conditions、task-targets、task-archive 通过。

- 2026-12-17：补齐任务直接移动到指定目录。移动放在最后，要求预览确认，来源或批准变更时跳过或暂停。同账户走已有移动，跨邮箱复用已验证传输和操作 ID。task-actions、task-archive、task-history、task-events、automatic-mail、settings-templates 通过。本机 GreenMail 的 task-archive-live 同时验证了指定 IMAP 文件夹移动和跨邮箱归档失败恢复。

- 2026-12-17：审核复查后，任务长步骤、实际移动或删除、跨邮箱最终清理前重新读取启用和批准状态。task-actions 在通知期间停用任务及在目标写入后撤销批准，均保留来源并暂停，已落盘目标也得到保留。task-history、task-archive、transfer-recovery、mail-actions 均通过。

- 2026-12-17：移动和复制按实际来源过滤目标目录，任务、规则和 Outlook 导入共享判断。仅允许当前 IMAP 映射，排除本地已发送副本、原目录和不可用的跨账户目标。整账户匹配也会跳过目标中已有邮件。task-actions、task-targets、task-conditions、task-history、cloud-rules、settings-templates、automatic-mail、receive-rules、outlook-rules 通过。
