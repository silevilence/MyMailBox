# 34 增量同步 Graph 邮箱并恢复失效游标

Spec: 000-mymailbox
Status: ready-for-agent
Progress: done
Type: task
Scope: 必做
Estimate: 2–3 人日
Requirements: REQ-21, REQ-23
Blocked by: 32, 18

## Parent

[000-mymailbox · MyMailBox 开发规格](../spec.md) · [需求覆盖矩阵](../coverage.md) · [任务索引](../index.md)

## What to build

保存各目录的增量同步状态，处理重命名、删除、限流和 delta token 失效。

本任务应交付可独立演示或验证的完整行为，包含所需数据、服务、UI、插件接入和错误处理；技术路线及通用完成标准见父规格。

## Acceptance criteria

- [x] 分页、delta 更新和删除后结果正确，多次运行不重复下载已有内容。
- [x] 遵守限流退避，token 失效可重建并保持本地引用和独立归档。
- [x] 离线和重连时界面可操作，显示同步范围与最后成功时间。

## Blocked by

- [32 登录 Outlook.com 并阅读云端邮件](32-graph-login.md)
- [18 在磁盘满和崩溃后恢复本地邮箱](18-storage-recovery.md)

## 外部条件与范围

无额外已知外部条件；仍须遵守父规格的资源复用、权限和验收规则。

本项属于必做或必要支撑；模拟/准备工作不能替代要求的真实集成验收。

## 验证与交付记录

本轮实施及验证见下方记录。

## Comments

- 2026-11-16：用户确认任务拆分后创建，尚未开始开发。

- 2026-11-19：Graph 只读 delta 按账户身份与目录持久化页游标，合并局部更新和删除，保留独立下载的 MIME。离线目录可分页查看并显示上次成功时间，410 或 syncStateNotFound 重新构建，遵守 Retry-After。graph-delta 复用本地 HTTP 替身验证分页中断重开、目录改名、删除、作用域拒绝、无重复 MIME 下载及限流。32 的个人账户登录与真实 Graph 验收仍待完成。

- 2026-11-19：Graph 桌面在目录同步等待或失败时可翻页阅读本地摘要，保留目录和上次成功时间。沙盒自动化实测缓存第 2 页断网前后为 1 封，重连后再次查看第 2 页时增至 2 封，总数从 26 到 27。个人账户授权及真实云端收发归 32、33、84。

- 2026-12-17：手动同步微软收件箱与统一接收共用增量进度和规则原文队列。规则首次启用且尚无收件箱映射时，按服务返回的标识定位，其他目录不会消费待处理邮件。cloud-rules、graph、graph-organization、graph-delta、provider-faults 通过，覆盖断网恢复、授权缺失、磁盘满回滚及限流。
