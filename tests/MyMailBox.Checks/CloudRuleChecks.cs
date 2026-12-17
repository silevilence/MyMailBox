using System.Net;
using MyMailBox.Contracts;
using MyMailBox.Mail;

internal static partial class GraphChecks
{
    public static async Task CloudRules()
    {
        var store = new SqliteMailStore(Path.Combine(Environment.GetEnvironmentVariable("MYMAILBOX_HOME")!, "cloud-rules"));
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
            if (request.RequestUri.AbsolutePath.EndsWith("/delta"))
            {
                var id = ++pages == 1 ? "old" : "new";
                return Json($$"""{"value":[{"id":"{{id}}","subject":"消息"}],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/F/messages/delta?round={{pages}}"}""");
            }
            Check(request.RequestUri.AbsolutePath.EndsWith("/new/$value"), "Historical body was requested");
            if (++downloads == 1) throw new HttpRequestException();
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(MailChecks.Sample("消息")) };
        };
        await receiver.Receive(account, 20, default);
        Check((await rules.Dashboard()).Runs.Count == 0 && downloads == 0, "First page was treated as live mail");
        await Reject(() => receiver.Receive(account, 20, default), "网络");
        Check((await rules.Dashboard()).Runs.Single().State == "waiting" && await rules.Process() == 0, "Missing body should wait");
        await new GraphReceiveProvider(store, graph).Receive(account, 20, default);
        Check(await rules.Process() == 1 && (await rules.Dashboard()).Runs.Single().State == "applied", "Rule did not resume");
        var folder = (await store.Folders()).Single(f => f.AccountId == account.Id);
        Check((await protocols.Messages(account.Id, folder.Id, 0, 10)).Items.Single().Starred, "Local star was not stored");
        await receiver.Receive(account, 20, default);
        Check(await rules.Process() == 0 && downloads == 2, "Repeated delta replayed a rule or download");
        await ProviderRules(store, accounts, protocols, rules, rule);
        await rules.Save(rule with { Enabled = false });
        handler.Respond = request => request.RequestUri!.AbsolutePath.EndsWith("/inbox")
            ? Json("""{"id":"F","displayName":"收件箱","childFolderCount":0}""")
            : request.RequestUri.AbsolutePath.EndsWith("/delta")
                ? Json("""{"value":[{"id":"no-rule","subject":"新邮件"}],"@odata.deltaLink":"https://graph.microsoft.com/v1.0/me/mailFolders/F/messages/delta?last"}""")
                : throw new Exception("Disabled rules downloaded a body");
        await receiver.Receive(account, 20, default);
        Check(await rules.Process() == 0, "Disabled rule triggered");
        Console.WriteLine("PASS Graph inbox rules: baseline, deferred body, restart, duplicate delta and local marking");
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
