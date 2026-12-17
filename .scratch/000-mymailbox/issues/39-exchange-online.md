# 39 通过 Microsoft 365 组织账户完成收发

Spec: 000-mymailbox
Status: needs-info
Progress: in-progress
Type: task
Scope: 首版已选的组织账户路线
Estimate: 2–3 人日
Requirements: REQ-05, REQ-20, REQ-21
Blocked by: 32, 33, 34

## Parent

[000-mymailbox · MyMailBox 开发规格](../spec.md) · [需求覆盖矩阵](../coverage.md) · [任务索引](../index.md)

## What to build

在 Graph 提供者上补充组织租户、授权策略及 Microsoft 365 账户体验。

本任务应交付可独立演示或验证的完整行为，包含所需数据、服务、UI、插件接入和错误处理；技术路线及通用完成标准见父规格。

## Acceptance criteria

- [ ] 组织账户完成收发和增量同步，不把个人账号成功当组织账号验收。
- [x] 租户拒绝、管理员同意或条件访问阻止时提示可行处理，不尝试绕过策略。
- [ ] 公司发现任务选择云路线时，本任务结果覆盖实际公司邮箱，而不是另测无关租户。

## Blocked by

- [32 登录 Outlook.com 并阅读云端邮件](32-graph-login.md)
- [33 通过 Graph 发送并处理邮件状态](33-graph-send.md)
- [34 增量同步 Graph 邮箱并恢复失效游标](34-graph-sync.md)

## 外部条件与范围

用户已独立选入工作或学校账户，真实授权需使用获准的组织租户。公司邮箱若采用 Exchange Online，还需在实际公司租户验证。35 若选用其他协议，本项仍保留在首版。

## 验证与交付记录

本轮功能已实现。组织账户实测和公司部署判断分别留待授权验收。

## Comments

- 2026-11-16：用户确认任务拆分后创建，尚未开始开发。

- 2026-11-19：当前公司端证据支持评估 ActiveSync，部署位置尚未确认。39 仅在公司确认实际采用 Exchange Online 时启动；个人 Graph 样本不能确定组织授权和条件访问结果。[本轮验收](../../../docs/validation/2026-11-19-task-000-local.md)

- 2026-12-17：用户明确将组织账户选入首版，独立于公司部署判定。graph-organization 用隔离样本验证只读登录、独立授权与断开、租户/管理员/条件访问提示、MIME 回复和附件、发件箱回执、草稿、移动、增量重启及失效恢复。沿用本项目公共客户端注册，启用前须确认其支持组织受众。见[配置说明](../../../docs/validation/outlook-com-setup.md)。

- 2026-12-17：桌面在断网沙盒中通过两条入口。直接添加工作账户和从仅含名称及邮箱的 Outlook 样本导入，均能进入同一组织登录页，重新查看来源时保留映射。未触发真实授权。同步修正规格与索引中的旧条件描述。
