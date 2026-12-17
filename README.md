# MyMailBox

Windows x64 邮件工作空间，使用 Avalonia 和 .NET 10。支持 PST 导入、本地 EML 阅读、归档导出、账户管理、通用 IMAP、SMTP 与 POP3、提醒计划和插件扩展。各邮箱提供者的支持范围见[需求索引](.scratch/000-mymailbox/index.md)。

[下载 Windows x64 安装包](https://github.com/silevilence/MyMailBox/releases/latest) · [版本记录](changelog.md)

运行需要 x64 .NET 10 Runtime。阅读 HTML 邮件和导出 PDF 还需要 WebView2 Runtime。

## 使用与开发指南

- 在应用的“欢迎”页选择帮助主题，点“阅读步骤”，可离线查看安装、账户连接、Outlook/PST 迁移、归档与更新恢复。[使用指南](docs/user-guide.md)
- 开发插件可从打包样例和契约检查开始。[插件 SDK](docs/plugin-sdk.md)
- 贡献者按工单开发和验收。正式发布时使用 generate-changelog 同步记录与版本，提交发布准备变更，再打 Tag 并推送，由 GitHub Actions 构建发布。[仓库贡献与发布约定](AGENTS.md)

## 当前功能

- 在“从文件导入邮件”中选择 PST、预览目录并指定已打开的本地邮箱。旧版 ANSI 文件缺少编码信息时可填写源代码页。PST 邮件由可读取的 MAPI 属性重建为 MIME，逐项报告列出转换差异、跳过原因和失败项目。导入中断后可在同一页面恢复。
- 导入完整 EML，离线阅读纯文本、MIME 结构、原文和安全 HTML；支持编码切换、CID 图片、附件预览与另存。远程多媒体默认阻止，可按单封、发件地址或精确域名放行。
- 创建本地邮箱与目录，关闭后保留归档；管理账户名称、alias、标签、颜色与能力，按稳定 ID 或动态标签保存选择范围。
- 在“邮箱连接与收发”分别配置收信与发信服务器、加密方式、凭据和代理；IMAP 只读浏览目录和分页摘要，SMTP 发送 To/Cc/Bcc 纯文本，POP3 下载到本地、重启去重并默认保留服务器副本。保存配置不会自动联网。本机 GreenMail 已验证实际收发。QQ 与 163 可从预设开始配置，实际服务商授权及特殊目录待验。公司 Exchange 的设备授权、同步、发送和整理已用 ActiveSync 协议样本验证。[公司邮箱接入范围](docs/validation/exchange-activesync.md)
- “微软邮箱”支持 Outlook.com 个人账户与 Microsoft 365 工作或学校账户分别登录、目录分页、只读增量同步和离线摘要。追加授权后可发送、另存云端草稿、标记和在同一邮箱内移动邮件。选中邮件后可下载正文与附件。分页中断和游标失效恢复已通过本地替身验证，个人和组织账户的云端验收仍待完成。见[使用步骤与发布者配置](docs/validation/outlook-com-setup.md)。
- 导出 EML、归档包、CSV/JSON、附件、PDF/HTML/TXT 阅读副本；工作空间一致性备份可恢复到新目录。PDF 与 HTML 阅读需要 WebView2 Runtime。
- 保存一次性提醒和循环计划，支持日期规则、5 字段 CRON、时区、错过补跑、重叠控制、重试与执行记录。仅在应用和提醒插件运行期间执行，完全退出后等待下次启动恢复。
- 在“软件更新”中查看 GitHub Releases 上的新版本并下载。应用会用内置公钥校验更新清单和安装包，安装前保存草稿并备份工作空间。

## 构建与运行

安装 `global.json` 指定的 x64 .NET SDK 10.0.301 后：

```powershell
dotnet build MyMailBox.slnx
dotnet run --project src/MyMailBox.Desktop
dotnet run --project tests/MyMailBox.Checks
./scripts/publish.ps1
# 已安装 NSIS 3.12 时生成安装包
./scripts/package-installer.ps1
```

发布目录为 `artifacts/publish`。双击 `MyMailBox.Desktop.exe`，需要系统安装 x64 .NET 10 Runtime。产物明确为框架依赖发布，无 AOT、裁剪或捆绑运行时。`--runtime-check` 仅验证运行时启动，不打开窗口。

SDK 固定在 global.json，包版本和依赖闭包记录在各项目及 packages.lock.json。主要组件为 Avalonia 12.1.1、CordiSharp 0.2.0、MailKit/MimeKit 4.17.0、SQLite、Cronos 和 NetSparkle。已有安装包、运行时和 NuGet 缓存应优先复用。

## Profile、插件与演示

默认工作目录为 `%LOCALAPPDATA%/MyMailBox`，可用进程环境变量 `MYMAILBOX_HOME` 指向隔离目录。

- `profiles/default/core.json`：核心实例，只在启动时读取。错误时进入安全修复页，恢复默认值前自动备份。
- `profiles/default/plugins.json`：普通实例，文件编辑或设置页保存后热重载。无效变更保持上次有效运行状态；不要放入凭据或邮件正文。
- `plugins/<id>/<version>/`：插件版本文件。插件管理页先预览 ZIP，再安装和启用；安装不会自动授权。
- `logs/`、`exports/`：轮转诊断及用户导出。诊断只保留操作元数据。
- `mail/mail.db`：原始 MIME、账户、目录、提醒与调度状态。凭据单独使用 Windows 当前用户保护；备份不包含凭据。
- `plugin-data/`、`updates/`：插件设置及更新下载、安装状态、独立恢复备份。

新工作空间默认启用本地邮件、账户、邮箱预设、邮件选择、提醒和更新插件，演示原型默认关闭。旧工作空间保留原有插件配置，可在插件管理页启用新增内置插件。普通插件版本仍为 1.0.0。

构建解决方案后执行 `./scripts/package-samples.ps1`，可从 `artifacts/packages` 安装 example v1/v2、alternative-selector 和 native 样例。替换选择器前停用默认 selector 实例；外部实现无需修改宿主。native 需要显式授予 `ui.native`，它用于验证高级控件的边界：此版本 Avalonia 的自定义动画控件不能可靠热卸载，需重启。普通页面/选择器支持经过验证的热卸载。

实例配置示例：

```json
{
  "schemaVersion": 1,
  "instances": [
    { "id": "example", "plugin": "example", "version": "1.0.0", "enabled": true,
      "options": { "greeting": "你好" }, "grants": [] }
  ]
}
```

权限以 capability 或 `capability:accountId` 表示，例如 `mail.read:work`；插件同时声明且用户授予后，才能调用相应宿主操作入口。邮箱提供者和自动化动作的接入方式见[插件 SDK](docs/plugin-sdk.md)。插件在应用进程内运行，请仅安装来源可信的插件。

## 验证

`./scripts/verify.ps1` 执行完整非 UI 验证；本轮所有工作完成后执行 `./scripts/verify.ps1 -Ui` 集中运行 FlaUI。UI 工具还需要本机 Windows Desktop Runtime；正式 Avalonia 应用不依赖它。

控制台检查自动使用隔离测试工作空间；可追加组名运行定向检查，例如 `dotnet run --project tests/MyMailBox.Checks -- mime html readable-export`。界面测试使用合成数据，`MYMAILBOX_UI_OUTPUT` 可指定证据目录，`MYMAILBOX_UI_EXE` 可指向已安装的测试应用。

构建与发布契约见 [release.md](docs/release.md)，更新机制和当前限制见 [updater.md](docs/updater.md)。正式发布必须经过版本与 changelog 准备、提交、Tag 和推送；本地验证不会发布 Release。

首版本地验证与待验范围见[交付记录](.scratch/000-mymailbox/issues/98-acceptance.md#验证与交付记录)。PST ANSI 修复及选型见 [50 验收](docs/validation/2026-11-17-pst-ansi-fix.md)，公司端点及两次 401 结果见 [35 调查](docs/validation/2026-11-17-exchange-discovery.md)。前轮协议及 Outlook/PST 结果见 [集中验收](docs/validation/2026-11-17-protocol-outlook.md)，完整结果见 [独立任务整体验收](docs/validation/2026-11-17-independent-tasks.md)。早期插件基线见 [01–09 验收记录](docs/validation/framework-plugins.md)，交互规范见 [ux-flows.md](docs/ux-flows.md)，插件依赖及上游边界见 [cordisharp.md](docs/cordisharp.md)。
