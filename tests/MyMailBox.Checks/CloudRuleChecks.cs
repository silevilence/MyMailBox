using System.Net;
using MyMailBox.Contracts;
using MyMailBox.Mail;

internal static partial class GraphChecks
{
    public static async Task CloudRules()
    {
        var home = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("MYMAILBOX_HOME")!, "cloud-rules"));
        // A workspace created before cloud tasks had no pending MIME fields.
        var legacy = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(home.FullName, "mail.db"), Pooling = false };
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(legacy.ToString()))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE automation_signal(plan TEXT NOT NULL,kind TEXT NOT NULL,origin TEXT NOT NULL,event TEXT NOT NULL,at INTEGER NOT NULL,
                    chain TEXT NOT NULL,outcome INTEGER,handled INTEGER NOT NULL DEFAULT 0,PRIMARY KEY(plan,kind,origin,event))
                """;
            cmd.ExecuteNonQuery();
        }
        var store = new SqliteMailStore(home.FullName);
        var accounts = new AccountService(store);
        var account = await accounts.Save(new(null, "组织收件", "microsoft-365", "team@example.invalid"));
        var handler = new Handler();
        using var http = new HttpClient(handler);
        using var graph = new GraphMailService(store, new Authorization(new(store)) { Username = account.Address }, http, Guid.NewGuid().ToString());
        await graph.SignIn(account.Id);
        var receiver = new GraphReceiveProvider(store, graph);
        var protocols = new ProtocolMailService(store) { Graph = graph };
        var rules = new ReceiveRuleService(store, new MailSearchService(store, protocols), protocols);
        var rule = await rules.Save(new(Guid.NewGuid(), 0, "新信加星", account.Id, null, "body:重启", "",
            [new(RuleActionKind.Star)], 1, true, false, false));
        int pages = 0, downloads = 0;
        handler.Respond = request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/inbox"))
                return Json("""{"id":"F","displayName":"收件箱","childFolderCount":0}""");
            if (request.RequestUri.AbsolutePath.EndsWith("/other/messages/delta"))
                return Json("""{"value":[],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/other/messages/delta?next"}""");
            if (request.RequestUri.AbsolutePath.EndsWith("/delta"))
            {
                var id = ++pages == 1 ? "old" : "new";
                return Json($$"""{"value":[{"id":"{{id}}","subject":"消息"}],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/F/messages/delta?round={{pages}}"}""");
            }
            Check(request.RequestUri.AbsolutePath.EndsWith("/new/$value"), "Historical body was requested");
            if (++downloads == 1) throw new HttpRequestException();
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(MailChecks.Sample("消息")) };
        };
        var inbox = new GraphFolder("F", "收件箱", 0);
        await graph.Sync(account.Id, inbox, default);
        Check((await rules.Dashboard()).Runs.Count == 0 && downloads == 0, "First page was treated as live mail");
        var folder = (await store.Folders()).Single(f => f.AccountId == account.Id);
        var tasks = new MailAutomationService(store, new(store, protocols), protocols);
        AutomationPlan OnArrival(Guid owner, Guid scope) => new(Guid.NewGuid(), 0, "新邮件分类", new(owner, scope, "", "count>=1", 0, 0), true)
        {
            Triggers = [new("received", account.Id)],
            Actions = [new(TaskActionKind.Label, Argument: "已触发")],
            Target = new(owner, scope, false, "", null, null, 0, 0, false, "", SearchOrder.Oldest, 10, 0, null)
        };
        var reliant = await tasks.Save(OnArrival(account.Id, folder.Id));
        var independent = await tasks.Save(OnArrival(SqliteMailStore.LocalAccount, SqliteMailStore.Inbox));
        await Reject(() => graph.Sync(account.Id, inbox, default), "网络");
        await WaitForArrival(tasks, independent.Id, "skipped");
        Check((await tasks.Runs(reliant.Id)).Count == 0, "Arrival consumed before cloud body was available");
        Check((await rules.Dashboard()).Runs.Single().State == "waiting" && await rules.Process() == 0, "Missing body should wait");
        await graph.Sync(account.Id, new("other", "其他目录", 0), default);
        Check((await rules.Dashboard()).Runs.Single().State == "waiting" && downloads == 1, "Unrelated folder consumed pending inbox work");
        await new GraphReceiveProvider(store, graph).Receive(account, 20, default);
        Check(await rules.Process() == 1 && (await rules.Dashboard()).Runs.Single().State == "applied", "Rule did not resume");
        var restart = new MailAutomationService(store, new(store, protocols), protocols);
        await WaitForArrival(restart, reliant.Id, "done");
        Check((await restart.Runs(reliant.Id)).Single().Done == 1, "Resumed arrival did not select its downloaded mail");
        await restart.Save(reliant with { Enabled = false });
        Check((await protocols.Messages(account.Id, folder.Id, 0, 10)).Items.Single().Starred, "Local star was not stored");
        await receiver.Receive(account, 20, default);
        Check(await rules.Process() == 0 && downloads == 2, "Repeated delta replayed a rule or download");
        await DownloadedActions(store, protocols, account.Id, folder.Id);
        await ProviderRules(store, accounts, protocols, rules, rule);
        await rules.Save(rule with { Enabled = false });
        handler.Respond = request => request.RequestUri!.AbsolutePath.EndsWith("/inbox")
            ? Json("""{"id":"F","displayName":"收件箱","childFolderCount":0}""")
            : request.RequestUri.AbsolutePath.EndsWith("/delta")
                ? Json("""{"value":[{"id":"no-rule","subject":"新邮件"}],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/F/messages/delta?last"}""")
                : throw new Exception("Disabled rules downloaded a body");
        await receiver.Receive(account, 20, default);
        Check(await rules.Process() == 0, "Disabled rule triggered");
        var taskOnly = await tasks.Save(OnArrival(account.Id, folder.Id));
        handler.Respond = request => request.RequestUri!.AbsolutePath.EndsWith("/delta")
            ? Json("""{"value":[{"id":"task-only","subject":"仅任务"}],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/F/messages/delta?end"}""")
            : request.RequestUri.AbsolutePath.EndsWith("/task-only/$value")
                ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(MailChecks.Sample("仅任务")) }
                : throw new Exception("Unexpected body request");
        await graph.Sync(account.Id, inbox, default);
        await graph.Sync(account.Id, inbox, default);
        await WaitForArrival(tasks, taskOnly.Id, "done");
        Check((await tasks.Runs(taskOnly.Id)).Single().Done == 2, "Task without rules missed a download or replayed an arrival");
        Console.WriteLine("PASS Graph inbox rules and tasks: baseline, deferred body, restart, duplicate delta, local marking and independent tasks");
    }

    private static async Task WaitForArrival(MailAutomationService tasks, Guid id, string state)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var runner = new AutomationRunner(tasks, null);
        while (!(await tasks.Runs(id)).Any(r => r.State == state)) await Task.Delay(50, timeout.Token);
    }

    private static async Task DownloadedActions(SqliteMailStore store, ProtocolMailService protocols, Guid account, Guid folder)
    {
        var tasks = new MailAutomationService(store, new(store, protocols), protocols);
        var dest = await protocols.Create(SqliteMailStore.LocalAccount, null, "本机备份");
        var output = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(store.DatabasePath)!, "export")).FullName;
        var plan = new AutomationPlan(Guid.NewGuid(), 0, "保存已下载原文", new(account, folder, "", "count=1", 0, 0), true)
        {
            Target = new(account, folder, false, "", null, null, 0, 0, false, "", SearchOrder.Oldest, 10, 0, null),
            Actions = [new(TaskActionKind.Copy, dest), new(TaskActionKind.Label, Argument: "已备份"), new(TaskActionKind.ExportEml, Argument: output)]
        };
        var report = await tasks.Inspect(plan);
        Check(report.Result == ConditionResult.True && report.Values.Single(v => v.Id == "count").Basis.Contains("本地") &&
            report.Values.Where(v => v.Id is "pending" or "quota").All(v => v.Value is null), "Downloaded count misrepresented server state");
        var remote = await tasks.Inspect(plan with { When = plan.When with { Folder = null } });
        Check(remote.Result == ConditionResult.Unknown, "A downloaded copy was counted as an entire online mailbox");
        await Reject(() => tasks.Save(plan with { Actions = [new(TaskActionKind.DeletePermanently)] }), "删除");
        var preview = await tasks.PreviewActions(plan);
        Check(preview.Selected == 1 && !Directory.EnumerateFiles(output).Any(), "Downloaded action preview wrote data");
        plan = await tasks.Save(plan);
        var run = await tasks.Advance((await tasks.Start(plan.Id, "manual")).Id);
        Check(run.Done == 1 && (await store.List(dest, 0, 10)).Items.Count == 1 &&
            Directory.GetFiles(output, "*.eml").Length == 1 && (await store.List(folder, 0, 10)).Items.Count == 1, "Local copy/label/export failed: " + run.Detail);
    }

    private static async Task ProviderRules(SqliteMailStore store, AccountService accounts, ProtocolMailService protocols,
        ReceiveRuleService rules, ReceiveRule rule)
    {
        var exchange = await accounts.Save(new(null, "本地 Exchange", "exchange-eas", "employee@example.invalid"));
        var provider = new DeltaSource();
        var receive = new MailboxReceiveProvider(store, () => [provider]);
        await rules.Save(rule with { Account = exchange.Id, Id = Guid.NewGuid(), Version = 0 });
        await receive.Receive(exchange, 1, default);
        await new MailboxReceiveProvider(store, () => [provider]).Receive(exchange, 1, default);
        Check(await rules.Process() == 0 && provider.Reads == 0, "Continuation of initial mailbox download is historical");
        await receive.Receive(exchange, 1, default);
        Check(await rules.Process() == 1 && provider.Reads == 1, "New provider delivery never reached rule engine");
        var folder = (await store.Folders()).Single(f => f.AccountId == exchange.Id);
        var item = (await protocols.Messages(exchange.Id, folder.Id, 0, 10)).Items.Single();
        Check(item.Starred && item.Read, "Read flag or rule effect lost");
        await receive.Receive(exchange, 1, default);
        var mail = (await receive.Inbox(exchange, null, 10, default)).Single(m => m.Subject == "new");
        Check(mail.Cached && (await receive.Open(exchange, mail.Position.Key, default)).Contains("重启") &&
            await rules.Process() == 0 && provider.Reads == 1, "Flag-only change replayed the rule or lost the original");
        Check(new MailDraftStore(store).SourceAccount(mail.Position.Key) == exchange.Id, "Reply lost original mailbox");
        Console.WriteLine("PASS provider inbox rules: initial paging, cached MIME, observed read flag, single trigger and offline reply identity");
    }

    private sealed class DeltaSource : IMailboxProvider
    {
        public int Reads;
        public MailboxType Type => new("exchange-eas", "Exchange", MailboxFeatures.Read | MailboxFeatures.Delta);
        public Task Connect(MailboxIdentity a, CancellationToken t) => Task.CompletedTask;
        public Task<MailboxFolder[]> Folders(MailboxIdentity a, CancellationToken t) => Task.FromResult<MailboxFolder[]>([new("in", "收件箱", "inbox")]);
        public Task<MailboxPageResult> List(MailboxIdentity a, string f, string? cursor, int limit, CancellationToken t) => throw new NotSupportedException();
        public Task Read(MailboxIdentity a, string f, string id, Stream destination, CancellationToken t)
        {
            Reads++;
            return destination.WriteAsync(MailChecks.Sample(id), t).AsTask();
        }
        public Task<MailboxDelta> Delta(MailboxIdentity a, string f, string? cursor, int limit, CancellationToken t)
        {
            int page = cursor == null ? 1 : int.Parse(cursor) + 1;
            var id = page <= 2 ? "old" + page : "new";
            var item = new MailboxItem(id, id, "", DateTimeOffset.UtcNow, true) { OriginalUnchanged = page > 3 };
            return Task.FromResult(new MailboxDelta([item], [], page.ToString(), page == 1));
        }
    }
}
