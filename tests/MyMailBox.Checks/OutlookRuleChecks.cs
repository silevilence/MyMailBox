using System.Text;
using System.Text.Json;
using MyMailBox.Contracts;
using MyMailBox.Mail;

internal static class OutlookRuleChecks
{
    internal static async Task CompareClassic(string evidence, string source)
    {
        var workspace = Path.Combine(Environment.GetEnvironmentVariable("MYMAILBOX_HOME")!, "classic-rules");
        var store = new SqliteMailStore(workspace);
        var mime = new MimeReader();
        var local = new LocalMailboxService(store, new AccountService(store), mime);
        var target = await local.Create(new(null, "经典 Outlook 对照", "local"));
        var importer = new PstImportService(store, local, mime);
        var input = await importer.Preview(source, 936, default);
        using var result = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(evidence, "rule-results.json")));
        var expected = result.RootElement;
        MailChecks.Check(expected.GetProperty("available").GetBoolean() && input.Fingerprint == expected.GetProperty("sourceHash").GetString(), "Different source PST or unavailable Outlook rules");
        await importer.Import(input, target.Id, null, default);
        var folder = (await local.Folders(target.Id)).Single(f => f.Name == "嵌套目录");
        var protocols = new ProtocolMailService(store);
        var archive = await protocols.Create(target.Id, null, "规则匹配");
        var rules = new ReceiveRuleService(store, new(store, protocols), protocols);
        var inventory = await OutlookRuleImport.Read(Path.Combine(evidence, "rule-inventory.json"), default);
        var original = inventory.Rules.Single(r => r.Name == expected.GetProperty("rule").GetString());
        var converted = OutlookRuleImport.Convert(inventory, original, new(target.Id, folder.Id, folder.Name), new(target.Id, archive, "规则匹配"));
        var draft = converted.Rule ?? throw new Exception(string.Join("\n", converted.Report));
        var preview = await rules.Preview(draft);
        var matches = expected.GetProperty("matched").EnumerateArray().Select(x => x.GetString()).Order().ToArray();
        var actual = preview.Samples.Where(s => s.StartsWith("命中 · ")).Select(s => s["命中 · ".Length..]).Order().ToArray();
        MailChecks.Check(!draft.Enabled && draft.Stop && matches.SequenceEqual(actual) && matches.Length == preview.Matches &&
            preview.Samples.Count == expected.GetProperty("subjects").GetArrayLength(), "Actual Outlook decisions differ from the imported draft");
        Console.WriteLine($"PASS classic Outlook rule comparison: {preview.Samples.Count} original PST messages, {preview.Matches} identical matches, {preview.Exceptions} exceptions; move mapping and stop preserved");
    }

    public static async Task Run()
    {
        var path = Path.Combine(Environment.GetEnvironmentVariable("MYMAILBOX_HOME")!,"rule-comparison");
        var store = new SqliteMailStore(path);
        var protocols = new ProtocolMailService(store);
        var rules = new ReceiveRuleService(store,new MailSearchService(store,protocols),protocols);
        var target = await protocols.Create(SqliteMailStore.LocalAccount,null,"归档",default);
        var scope = new SearchScope(SqliteMailStore.LocalAccount,SqliteMailStore.Inbox,"收件箱");
        var destination = scope with { Folder = target,Name = "归档" };
        var source = new OutlookSourceRule("合同",7,true,true,0,
            [new(1,2,"subject",["Order","Invoice"],true,"")],
            [new(1,2,"subject",["private","skip"],true,"")],
            [new(1,19,"mark-read",[],true,""), new(2,2,"categories",["审阅"],true,""),
             new(3,1,"move",["Archive","entry-fixture","store-fixture"],false,"Requires mapping."),new(4,21,"stop",[],true,"")]);
        static object Collection(params object[] values)
        {
            dynamic collection = new System.Dynamic.ExpandoObject();
            collection.Count = values.Length; collection.Item = (Func<int,object>)(i=>values[i-1]);
            return collection;
        }
        dynamic subjectPart = new System.Dynamic.ExpandoObject();
        subjectPart.Enabled = true; subjectPart.ConditionType = 2; subjectPart.Text = new[] {"合同"};
        dynamic stop = new System.Dynamic.ExpandoObject();
        stop.Enabled = true; stop.ActionType = 21;
        dynamic unsupported = new System.Dynamic.ExpandoObject();
        unsupported.Enabled = true; unsupported.ActionType = 100;
        dynamic example = new System.Dynamic.ExpandoObject();
        example.Name = "办公规则"; example.ExecutionOrder = 1; example.Enabled = true; example.RuleType = 0;
        example.Conditions = Collection((object)subjectPart); example.Exceptions = Collection();
        example.Actions = Collection((object)stop,(object)unsupported);
        var fromOutlook = ClassicOutlookRules.ReadInventory(new("本机配置","fixture","办公邮箱"),Collection((object)example),default).Rules.Single();
        if (fromOutlook.ClientOnly != null || fromOutlook.Conditions.Single().Values.Single() != "合同" ||
            fromOutlook.Actions[0].Field != "stop" || fromOutlook.Actions[1].Candidate)
            throw new Exception("经典 Outlook 规则读取遗漏或误判规则内容。");
        dynamic address = new System.Dynamic.ExpandoObject();
        address.Enabled = true; address.ConditionType = 17; address.Address = new[] { "@example.invalid", "sales@" };
        dynamic header = new System.Dynamic.ExpandoObject();
        header.Enabled = true; header.ConditionType = 15; header.Text = new[] { "X-Project:" };
        example.Conditions = Collection((object)address, (object)header);
        var parts = ClassicOutlookRules.ReadInventory(new("本机配置", "fixture", "工作"), Collection((object)example), default)
            .Rules.Single().Conditions;
        MailChecks.Check(parts[0].Field == "sender-address" && parts[0].Values.SequenceEqual(new[] { "@example.invalid", "sales@" })
            && parts[1].Field == "header" && parts[1].Values.Single() == "X-Project:", "Lost sender address or message header");
        var file = Path.Combine(path,"inventory.json");
        await File.WriteAllBytesAsync(file,JsonSerializer.SerializeToUtf8Bytes(new OutlookRuleInventory(1,"测试","邮件",[source]),new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var inventory = await OutlookRuleImport.Read(file,default);
        var mapped = OutlookRuleImport.Convert(inventory,inventory.Rules.Single(),scope,destination);
        foreach (var (value, label) in new (bool?, string)[] { (true,"仅限经典"), (false,"未标为仅客户端"), (null,"未提供执行位置") })
        {
            var comparison = OutlookRuleImport.Convert(inventory, source with { ClientOnly = value }, scope, destination);
            MailChecks.Check(comparison.Report.Any(line => line.Contains(label)) && comparison.Rule?.Enabled == false, "Wrong rule origin or activation");
        }
        var draft = mapped.Rule ?? throw new Exception(string.Join("/",mapped.Report));
        MailChecks.Check(!draft.Enabled && draft.Stop && draft.Order==7 && draft.Account==scope.Account && draft.Folder==scope.Folder &&
            draft.Actions.Select(a=>a.Kind).SequenceEqual([RuleActionKind.Read,RuleActionKind.Label,RuleActionKind.Move]) && draft.Actions.Last().Destination==target,"Converted rule changed action semantics");
        var subjects = new[]{"Invoice summer","Order new","Order private","Invoice skip","Unrelated"};
        foreach (var subject in subjects)
        {
            var raw = Encoding.UTF8.GetBytes("From: a@example.invalid\r\nTo: b@example.invalid\r\nSubject: "+subject+"\r\n\r\nbody");
            await store.Import(SqliteMailStore.Inbox,raw,await new MimeReader().Parse(raw));
        }
        var preview = await rules.Preview(draft);
        foreach (var subject in subjects)
        {
            var include = source.Conditions[0].Values.Any(word=>subject.Contains(word,StringComparison.OrdinalIgnoreCase));
            var except = source.Exceptions[0].Values.Any(word=>subject.Contains(word,StringComparison.OrdinalIgnoreCase));
            var expected = !include ? "未命中" : except ? "被例外排除" : "命中";
            MailChecks.Check(preview.Samples.Contains(expected+" · "+subject),"Source and converted rule disagreed on "+subject);
        }
        await rules.Save(draft);
        MailChecks.Check(!(await rules.Dashboard()).Rules.Single().Enabled && await rules.Process()==0,"Preview or saving executed imported rule");
        foreach (var blocked in new[] {
            source with { Direction=1 }, source with { Exceptions=[new(1,999,"opaque",[],false,"")] },
            source with { Actions=[..source.Actions,new(5,20,"script",[],false,"")] }, source with { Conditions=[] } })
            MailChecks.Check(OutlookRuleImport.Convert(inventory,blocked,scope,destination).Rule==null,"Unsupported rule became executable");
        MailChecks.Check(OutlookRuleImport.Convert(inventory,source,scope,null).Rule==null,"Move destination inferred");
        MailChecks.Check(OutlookRuleImport.Convert(inventory,source,scope,destination with { Account=Guid.NewGuid() }).Rule==null,"Cross-account move mapping accepted");
        await CheckAddressesAndCopy(store, protocols, rules, inventory, scope, destination);
        await File.WriteAllTextAsync(file,"{}");
        await PluginChecks.Reject(()=>OutlookRuleImport.Read(file,default),"规则清单");
        Console.WriteLine("PASS Outlook rule inventory: same MIME corpus, explicit account/destination, order, exceptions, stop, disabled draft, unsupported actions, malformed input");
    }

    private static async Task CheckAddressesAndCopy(SqliteMailStore store, ProtocolMailService protocols, ReceiveRuleService rules,
        OutlookRuleInventory inventory, SearchScope scope, SearchScope destination)
    {
        var copy = new OutlookRulePart(1, 5, "copy", ["Archive", "entry", "store"], false, "Map folder");
        var source = new OutlookSourceRule("团队来信", 8, true, true, 0,
            [new(1, 17, "sender-address", ["sales@", "orders@"], true, ""),
             new(2, 16, "recipient-address", ["team@"], true, ""),
             new(3, 15, "header", ["X-Project: trial"], true, "")],
            [new(1, 16, "recipient-address", ["private@"], true, "")],
            [copy, new(2, 19, "mark-read", [], true, "")]);
        var mapped = OutlookRuleImport.Convert(inventory, source, scope, destination);
        var draft = mapped.Rule ?? throw new Exception(string.Join("/", mapped.Report));
        MailChecks.Check(!draft.Enabled && draft.Actions[0].Kind == RuleActionKind.Copy &&
            OutlookRuleImport.Convert(inventory, source, scope, null).Rule is null &&
            OutlookRuleImport.Convert(inventory, source, scope, scope).Rule is null &&
            OutlookRuleImport.Convert(inventory, source with { Actions = [copy, copy] }, scope, destination).Rule is null,
            "Copy must be explicitly mapped once to another folder");
        async Task<Guid> Deliver(string subject, string from, string cc, string project = "trial")
        {
            var raw = Encoding.UTF8.GetBytes($"From: {from}\r\nTo: other@example.invalid\r\nCc: {cc}\r\nSubject: {subject}\r\nX-Project: {project}\r\n\r\nhello");
            return await store.Import(SqliteMailStore.Inbox, raw, await new MimeReader().Parse(raw));
        }
        const string team = "team@example.invalid", sales = "sales@example.invalid";
        await Deliver("match", sales, team);
        await Deliver("display-only", "\"sales@example.invalid\" <user@example.invalid>", team);
        await Deliver("cc-name", sales, "\"team@example.invalid\" <user@example.invalid>");
        await Deliver("wrong-header", sales, team, "private");
        await Deliver("except", sales, team + ", private@example.invalid");
        var preview = await rules.Preview(draft);
        MailChecks.Check(preview.Matches == 1 && preview.Exceptions == 1 && preview.Samples.Contains("命中 · match") &&
            preview.Effects[0].Contains("复制") && preview.Effects[0].Contains(destination.Name), "Address/header preview broadened");
        var search = new MailSearchService(store, protocols);
        var page = await search.Search(new([new("recipientaddress", SearchMatch.Equals, team)]));
        MailChecks.Check(page.Items.Count == 4, "Address field matched the display name or ignored Cc");
        await rules.Save(draft with { Enabled = true, IncludeHistory = true });
        var key = await Deliver("copy", "orders@example.invalid", team);
        await rules.Process();
        var run = (await rules.Dashboard()).Runs.Single();
        var log = await rules.Actions(run.Id);
        MailChecks.Check(run.State == "applied" && log.Count == 2 && log[0].Target != key.ToString() &&
            log[0].Target == (await protocols.Messages(SqliteMailStore.LocalAccount, destination.Folder!.Value, 0, 10)).Items.Single().Key &&
            log[1].Key == key.ToString() && log[1].Source == scope.Folder && await rules.Process() == 0,
            "Copy changed the source for a later action or ran twice");
    }
}
