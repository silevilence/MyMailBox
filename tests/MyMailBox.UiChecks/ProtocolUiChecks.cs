using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using MyMailBox.Contracts;
using MyMailBox.Mail;
using Application = FlaUI.Core.Application;

internal static class ProtocolUiChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern bool PostMessage(nint hwnd,uint msg,nint wParam,nint lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern bool IsWindowVisible(nint hwnd);
    public static void Run()
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var output = Path.Combine(repo, "artifacts/protocol-acceptance/ui-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var workspace = Path.Combine(output, "workspace"); var store = new SqliteMailStore(Path.Combine(workspace, "mail"));
        var accounts = new AccountService(store); var service = new ProtocolMailService(store);
        var alice = accounts.Save(new(null, "Alice IMAP SMTP", "imap-smtp", "alice@localhost", Order: 1)).GetAwaiter().GetResult();
        var bob = accounts.Save(new(null, "Bob POP", "pop3", "bob@localhost", Order: 2)).GetAwaiter().GetResult();
        var pin = File.ReadAllText(Path.Combine(repo, "artifacts/protocol-acceptance/certificate-sha256.txt")).Trim();
        var endpoint = new MailEndpoint("127.0.0.1", 3993, "alice@localhost", CertificateSha256: pin);
        service.Save(alice.Id, new(endpoint, endpoint with { Port = 3465 }), "local-alice", "local-alice").GetAwaiter().GetResult();
        service.Save(bob.Id, new(endpoint with { Port = 3995, User = "bob@localhost" }), "local-bob", null).GetAwaiter().GetResult();
        const string longFolder = "界面动作来源与跨部门多年项目往来归档以及包含多个地区名称的中文文件夹";
        var actionSource = service.Create(SqliteMailStore.LocalAccount,null,longFolder).GetAwaiter().GetResult();
        var sample = System.Text.Encoding.UTF8.GetBytes("From: fixture@example.test\r\nSubject: Local action\r\n\r\nFixture");
        store.Import(actionSource,sample,new MyMailBox.Mail.MimeReader().Parse(sample).GetAwaiter().GetResult()).GetAwaiter().GetResult();
        var archiveRoot=service.Create(SqliteMailStore.LocalAccount,null,"界面归档").GetAwaiter().GetResult();
        var archiveInput=service.Create(SqliteMailStore.LocalAccount,null,"归档来源").GetAwaiter().GetResult();
        var old=System.Text.Encoding.UTF8.GetBytes("Subject: Archive fixture\r\nDate: Tue, 01 Apr 2025 12:00:00 +0000\r\n\r\nArchive");
        store.Import(archiveInput,old,new MyMailBox.Mail.MimeReader().Parse(old).GetAwaiter().GetResult()).GetAwaiter().GetResult();
        var auto=new MailAutomationService(store,new MailSearchService(store,service),service);
        var archive=auto.Save(new AutomationPlan(Guid.NewGuid(),0,"旧邮件测试",new(SqliteMailStore.LocalAccount,archiveInput,"","count>=1",0,0),true)
        {
            Target=new(SqliteMailStore.LocalAccount,archiveInput,false,"",null,null,30,0,true,"保留",SearchOrder.Oldest,10,0,null),
            Archive=new(SqliteMailStore.LocalAccount,archiveRoot,false,540,"UTC")
        }).GetAwaiter().GetResult();
        var systemPlan=auto.Save(archive with{Id=Guid.NewGuid(),Version=0,Name="恢复事件",Archive=null,Actions=[new(TaskActionKind.Notify,Argument:"已收到恢复事件")],Triggers=[new("resume")]}).GetAwaiter().GetResult();
        // A standalone run on a fresh local server needs a second IMAP page before exercising navigation.
        var firstPage = service.Summaries(alice.Id, "INBOX", 0, 20).GetAwaiter().GetResult();
        for (var i = firstPage.Items.Count; i < 20; i++)
        {
            var delivery = service.Send(alice.Id, new("alice@localhost", "", "", $"分页样本 {i + 1}", "界面分页检查")).GetAwaiter().GetResult();
            if (delivery.State != "sent") throw new Exception("未能建立本机分页样本。");
        }
        var seedSubject = "UIA-" + Guid.NewGuid().ToString("N");
        var seed = service.Send(alice.Id, new("alice@localhost","","",seedSubject,"真实 SMTP 界面同步样本")).GetAwaiter().GetResult();
        if (seed.State != "sent") throw new Exception("本机 SMTP 验收样本未投递。");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("MYMAILBOX_UI_EXE") ?? Path.Combine(repo, "artifacts/publish/MyMailBox.Desktop.exe")) { UseShellExecute = false };
        start.Environment["MYMAILBOX_HOME"] = workspace;
        using var automation = new UIA3Automation(); using var app = Application.Launch(start);
        var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(15)) ?? throw new Exception("No desktop window"); var ui = new Ui(window);
        void Status(string expected) => ui.Status("protocol-status", expected);
        void Tab(int index) { ui.Find("protocol-tabs").FindAllChildren(cf => cf.ByControlType(ControlType.TabItem))[index].AsTabItem().Select(); Thread.Sleep(150); }
        try
        {
            ui.Find("nav-diagnostics"); ui.Click("nav-accounts/protocols"); Status("已载入");
            foreach (string provider in new[]{"QQ 邮箱","网易 163 邮箱"})
            {
                var choices = ui.Find("protocol-preset").AsComboBox();choices.Expand();
                choices.Items.Single(i=>i.Text==provider).Select();choices.Collapse();ui.Click("protocol-apply-preset");
                ui.Status("protocol-preset-guide","授权");ui.Status("protocol-status",provider);
                if(ui.Find("incoming-port").AsTextBox().Text!="993" || ui.Find("outgoing-port").AsTextBox().Text!="465")
                    throw new Exception("厂商 TLS 端口没有填入。");
            }
            // Reopen our saved loopback configuration; vendor presets were only previewed.
            ui.Click("nav-accounts/manage");ui.Click("nav-accounts/protocols");Status("已载入");
            if(ui.Find("incoming-host").AsTextBox().Text!="127.0.0.1")throw new Exception("预览厂商参数覆盖了连接配置。");
            Console.WriteLine("PASS QQ/163 preset guidance and local-only preview through the desktop");
            ui.Text("incoming-port", "0"); ui.Click("protocol-save"); Status("端口");
            ui.Text("incoming-port", "3993"); ui.Click("protocol-save"); Status("配置已保存");
            ui.Click("nav-accounts/manage"); ui.Click("nav-accounts/protocols"); Status("已载入");
            if (ui.Find("incoming-port").AsTextBox().Text != "3993" || ui.Find("incoming-secret").AsTextBox().Text.Length != 0) throw new Exception("Reopen lost settings or exposed secret");
            Tab(1); ui.Click("imap-connect"); Status("连接成功"); ui.Click("imap-read"); Status("第 1 页");
            ui.Click("imap-next"); Status("第 2 页"); ui.Click("imap-previous"); Status("第 1 页");
            Capture.Element(window).ToFile(Path.Combine(output, "01-imap.png"));
            Tab(4); ui.Click("sync-once"); ui.Status("sync-status", "同步完成");
            var synced = ui.Find("sync-messages").AsListBox();
            var fixture = synced.Items.First(i => i.FindAllDescendants().Any(text => text.Name.Contains(seedSubject)) || i.Text.Contains(seedSubject));
            fixture.Select(); ui.Click("sync-open");
            if (!SpinWait.SpinUntil(() => ui.Find("sync-body").AsTextBox().Text.Contains("真实 SMTP"), 10000))
                throw new Exception("Downloaded IMAP message was not readable");
            ui.Expand("离线修改（下次同步时应用）"); ui.Click("offline-Star"); ui.Status("offline-status","待同步 1");
            ui.Click("sync-once"); ui.Status("offline-status","已确认 1");
            ui.Click("sync-watch"); ui.Status("sync-status", "等待新邮件"); ui.Click("sync-stop"); ui.Status("sync-status", "同步已停止");
            Tab(0); ui.Text("incoming-secret", "wrong-ui-password"); ui.Click("protocol-save"); Status("配置已保存");
            Tab(1); ui.Click("imap-connect"); Status("认证失败");
            Tab(0); ui.Text("incoming-secret", "local-alice"); ui.Click("protocol-save"); Status("配置已保存");
            Tab(1); ui.Click("imap-connect"); Status("连接成功");
            Tab(2); ui.Text("smtp-to", "invalid address"); ui.Click("smtp-send"); Status("地址无效");
            ui.Text("smtp-to", "bob@localhost"); ui.Text("smtp-cc", "alice@localhost"); ui.Text("smtp-bcc", "bob@localhost");
            ui.Text("smtp-subject", "UI-真实测试-中文"); ui.Text("smtp-body", "通过桌面发送的正文"); ui.Click("smtp-send"); Status("服务器已接收");
            if (ui.Find("smtp-send").IsEnabled) throw new Exception("Completed send can be accidentally repeated");
            Capture.Element(window).ToFile(Path.Combine(output, "02-smtp.png"));
            Tab(5); ui.Click("outbox-refresh"); ui.Status("outbox-detail", "服务器已接收");
            if (ui.Find("outbox-retry").IsEnabled) throw new Exception("Delivered mail can be retried");
            ui.Select("protocol-account", 1); Status("已载入"); Tab(3); ui.Click("pop-receive"); Status("本批新增");
            ui.Click("pop-receive"); Status("本批新增 0");
            Capture.Element(window).ToFile(Path.Combine(output, "03-pop.png"));
            var folder = store.Folders().GetAwaiter().GetResult().Single(f => f.AccountId == bob.Id);
            var messages = store.List(folder.Id, 0, 100).GetAwaiter().GetResult().Items;
            if (!messages.Any(m => m.Subject == "UI-真实测试-中文")) throw new Exception("UI POP did not persist SMTP message");
            ui.Click("nav-accounts/organize");
            var orgFolders = ui.Find("org-folder").AsComboBox();
            orgFolders.Expand();
            if (!SpinWait.SpinUntil(() => orgFolders.Items.Length > 0, 5000)) throw new Exception("Organization folders missing");
            orgFolders.Items.Single(i => i.Text.Contains(longFolder)).Select(); orgFolders.Collapse();
            ui.Status("org-status", "第 1 页"); ui.Find("org-messages").AsListBox().Select(0);
            ui.Expand("移动、复制与删除"); ui.Click("org-action-Trash"); ui.Status("org-status", "已移入垃圾箱");
            ui.Click("org-undo"); ui.Status("org-status", "已撤销 1");
            var orgAccounts = ui.Find("org-account").AsComboBox();
            orgAccounts.Expand(); orgAccounts.Items.Single(item => item.Text == "Alice IMAP SMTP").Select(); orgAccounts.Collapse();
            ui.Click("org-refresh"); ui.Status("org-status", "第 1 页");
            var marked = ui.Find("org-messages").AsListBox(); marked.Select(0);
            ui.Text("org-label", "验收"); ui.Click("org-add-label"); ui.Status("org-status", "成功 1");
            // Copy the same selection immediately after marking, without selecting the message again.
            ui.Expand("跨邮箱归档"); ui.Click("transfer-copy"); ui.Status("org-status", "复制完成");
            ui.Status("transfer-detail", "完整性已验证");
            if (ui.Find("transfer-resume").IsEnabled) throw new Exception("Completed transfer offered a retry");
            if (ui.Find("transfer-history").AsListBox().Items.Length == 0) throw new Exception("Archive history missing");
            ui.Click("nav-accounts/inbox"); ui.Select("unified-filter", 1);
            ui.Check("inbox-sync-details");ui.Click("unified-auto"); ui.Status("unified-status", "接收完成");
            ui.Find("unified-list").AsListBox().Select(0); ui.ClickIfVisible("unified-open");
            if (!SpinWait.SpinUntil(() => ui.Find("unified-body").AsTextBox().Text.Length > 0, 10000)) throw new Exception("Unified body missing");
            ui.Click("unified-auto"); ui.Status("unified-status", "已暂停");
            ui.Click("nav-accounts/search"); ui.Text("search-value","Local action"); ui.Click("search-run"); ui.Status("search-status","第 1 页");
            var cancelSearch = ui.Find("search-cancel").AsButton(); var searchStatus = ui.Find("search-status");
            var feedback = System.Diagnostics.Stopwatch.StartNew(); cancelSearch.Invoke();
            if (!SpinWait.SpinUntil(() => searchStatus.Name.Contains("已取消搜索"), 100) || feedback.ElapsedMilliseconds >= 100)
                throw new Exception($"取消搜索反馈超出 100 ms：{feedback.ElapsedMilliseconds} ms");
            Console.WriteLine($"PASS cancel feedback via UI Automation: {feedback.ElapsedMilliseconds} ms");
            ui.Find("search-results").AsListBox().Select(0); ui.Click("search-open");
            if (!SpinWait.SpinUntil(()=>ui.Find("search-body").AsTextBox().Text.Contains("Fixture"),5000)) throw new Exception("Search result not readable");
            ui.Click("search-locate"); ui.Click("search-back"); ui.Status("search-status","第 1 页");
            ui.Click("nav-accounts/compose");ui.Text("compose-subject","界面草稿");ui.Text("compose-body","editable body");
            ui.Expand("正文格式");
            ui.Click("compose-rich");ui.Status("compose-status","富文本编辑器已就绪");
            ui.Click("compose-plain");
            if (ui.Find("compose-body").AsTextBox().Text != "editable body") throw new Exception("Rich/plain draft handoff lost body");
            ui.Text("compose-body", "new plain version");
            ui.Click("compose-rich"); ui.Status("compose-status", "纯文本已有修改");
            if (ui.Find("compose-body").AsTextBox().Text != "new plain version") throw new Exception("Older rich copy replaced edited plain body");
            Console.WriteLine("PASS switch back from the native editor, preserve text and require explicit replacement after plain edits");
            ui.Click("nav-accounts/rules"); ui.Text("rule-name","界面试运行");ui.Expand("编辑条件表达式");ui.Text("rule-condition","subject:Local");
            ui.Click("rule-add-action");ui.Click("rule-preview");ui.Status("rule-status","命中");
            ui.Click("rule-new"); ui.Text("rule-name","界面受控转发");ui.Text("rule-condition","subject:absent-outbound-test");
            var outboundScope = ui.Find("rule-scope").AsComboBox();
            outboundScope.Expand();outboundScope.Items.Single(i=>i.Text=="Alice IMAP SMTP").Select();outboundScope.Collapse();
            ui.Select("rule-kind",(int)RuleActionKind.AutoForward);ui.Text("rule-label","bob@localhost");ui.Click("rule-add-action");
            ui.Click("rule-save");ui.Status("rule-status","试运行并确认");
            ui.Click("rule-preview");ui.Status("rule-status","bob@localhost");ui.Status("rule-status","不含附件");
            ui.Check("rule-confirm-mail");ui.Click("rule-save");ui.Status("rule-status","已保存");
            ui.Text("rule-condition","subject:changed-outbound-test");ui.Click("rule-save");ui.Status("rule-status","试运行并确认");
            Console.WriteLine("PASS real outbound rule UI: default-off, fixed recipient/body-only preview, explicit approval and stale-scope rejection");
            if(!PostMessage(window.Properties.NativeWindowHandle.Value,0x218,18,0))throw new Exception("Could not post resume to isolated application window");
            if(!SpinWait.SpinUntil(()=>auto.Runs(systemPlan.Id).GetAwaiter().GetResult().Any(r=>r.State=="done"),15000))throw new Exception("Windows resume event did not trigger automation");
            ui.Click("nav-accounts/automation");var planChoices=ui.Find("auto-plans").AsComboBox();planChoices.Expand();planChoices.Items.Single(i=>i.Text=="旧邮件测试").Select();planChoices.Collapse();ui.Click("auto-load");ui.Expand("动作、时间与执行记录");
            ui.Click("auto-archive-preview");ui.Status("auto-status","2025/04");ui.Click("auto-start");
            if(!SpinWait.SpinUntil(()=>auto.Runs(archive.Id).GetAwaiter().GetResult().Any(r=>r.State=="done"),15000))throw new Exception("UI archive failed to finish");
            ui.Click("auto-history-refresh");ui.Status("auto-status","完成 1");ui.Click("auto-run-details");ui.Status("auto-status","任务配置版本 1");
            planChoices.Expand(); planChoices.Items.Single(i => i.Text == "恢复事件").Select(); planChoices.Collapse();
            ui.Click("auto-load"); ui.Expand("组合动作");
            var kinds = ui.Find("auto-action-kind").AsComboBox();
            kinds.Expand(); kinds.Items.Single(i => i.Text == "移动").Select(); kinds.Collapse();
            var destinations = ui.Find("auto-action-destination").AsComboBox();
            destinations.Expand(); destinations.Items.Single(i => i.Text.EndsWith("界面归档")).Select(); destinations.Collapse();
            ui.Click("auto-step-add"); ui.Click("auto-actions-preview"); ui.Status("auto-status", "移出原目录");
            ui.Click("nav-reminders/activity");ui.Click("activity-refresh");ui.Status("activity-status","第 1");ui.Click("activity-open");
            ui.Click("nav-local-mail/inbox");
            Capture.Element(window).ToFile(Path.Combine(output, "04-local.png"));
            using var process = Process.GetProcessById(app.ProcessId);
            AccessibilityUiChecks.Run(window,ui,alice.Id,workspace);
            ui.Click("nav-desktop/lifetime");ui.Check("lifetime-close-tray");ui.Check("lifetime-min-tray");ui.Click("lifetime-save");ui.Status("lifetime-status","已保存");
            nint hwnd=window.Properties.NativeWindowHandle.Value;window.Close();
            if(!SpinWait.SpinUntil(()=>!IsWindowVisible(hwnd),5000)||process.HasExited)throw new Exception("关闭到托盘未保留宿主。");
            store.Import(archiveInput,old,new MyMailBox.Mail.MimeReader().Parse(old).GetAwaiter().GetResult()).GetAwaiter().GetResult();
            var hiddenRun=auto.Start(archive.Id,"manual/hidden").GetAwaiter().GetResult();
            var hiddenInbox=new UnifiedInboxService(store,accounts,new ProtocolReceiveProvider(store,service));hiddenInbox.Refresh(alice.Id).GetAwaiter().GetResult();
            if(!SpinWait.SpinUntil(()=>auto.Runs(archive.Id).Result.Any(r=>r.Id==hiddenRun.Id&&r.Done==1)&&
                hiddenInbox.Status().Result.Any(r=>r.Account==alice.Id&&r.State=="ready"),20000))throw new Exception("托盘后台任务或接收未完成。");
            void Activate()
            {
                using var second=Process.Start(start)!;if(!second.WaitForExit(8000)||second.ExitCode!=0||!SpinWait.SpinUntil(()=>IsWindowVisible(hwnd),5000))throw new Exception("再次启动没有恢复原窗口。");
            }
            Activate();window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Minimized);
            if(!SpinWait.SpinUntil(()=>!IsWindowVisible(hwnd),5000))throw new Exception("最小化到托盘失败。");
            Activate();ui.Click("lifetime-exit");
            if (!process.WaitForExit(15000)) throw new Exception("Protocol UI did not shut down cleanly");
            File.WriteAllText(Path.Combine(output, "result.txt"), "PASS actual desktop: protocol settings, IMAP paging/sync/offline edits, SMTP/POP, organization, cross-account transfer, unified inbox, search/cancel, compose, rules, Windows resume, archive history, activity, keyboard recovery, compact navigation, background tray work and shutdown");
            Console.WriteLine("PASS protocol UI: " + output);
        }
        catch
        {
            Capture.Element(window).ToFile(Path.Combine(output, "failure.png"));
            File.WriteAllText(Path.Combine(output, "tree.txt"), window.ToString());
            try { window.Close(); } catch { }
            if(!app.HasExited)app.Kill();
            throw;
        }
    }
}
