using MimeKit;
using MyMailBox.Contracts;
using MyMailBox.Mail;

internal static partial class AutomationChecks
{
    public static async Task Actions()
    {
        var f=Fixture();var messages=new List<string>();var service=new MailAutomationService(f.Store,f.Search,f.Protocols,f.Time,messages.Add);
        var source=SqliteMailStore.Inbox;var local=SqliteMailStore.LocalAccount;var dest=await f.Protocols.Create(local,null,"动作副本");
        string directory=Path.Combine(Path.GetDirectoryName(f.Store.DatabasePath)!,"files");Directory.CreateDirectory(directory);
        var builder=new BodyBuilder{TextBody="导出测试"};builder.Attachments.Add("材料.bin",new byte[]{0,1,2,255});
        using var mime=new MimeMessage{Subject="组合",Date=DateTimeOffset.UtcNow.AddDays(-100),Body=builder.ToMessageBody()};
        using var stream=new MemoryStream();mime.WriteTo(stream);var raw=stream.ToArray();
        var original=await f.Store.Import(source,raw,await new MyMailBox.Mail.MimeReader().Parse(raw));
        var p=ArchiveDefinition(local,source,dest) with{Archive=null,Actions=[
            new(TaskActionKind.Copy,dest),new(TaskActionKind.Label,Argument:"财务"),new(TaskActionKind.Read),
            new(TaskActionKind.SaveAttachments,Argument:directory),new(TaskActionKind.ExportEml,Argument:directory,Failure:StepFailure.Retry,Retries:2),
            new(TaskActionKind.Notify,Argument:"处理完成"),new(TaskActionKind.Trash)]};
        async Task Reject(AutomationPlan candidate){try{await service.Save(candidate);throw new Exception("Invalid action accepted");}catch(InvalidDataException){}}
        await Reject(p);var preview=await service.PreviewActions(p);
        MailChecks.Check(preview.Selected==1&&preview.Effects.Last().Contains("垃圾箱")&&(await f.Store.List(dest,0,5)).Items.Count==0,"Destructive preview incorrect");
        p=await service.Save(p with{Approval=preview.Approval});
        await Reject(p with{Actions=[new(TaskActionKind.DeletePermanently)]});
        await Reject(p with{Actions=[new(TaskActionKind.Copy,Guid.NewGuid())]});
        var run=await service.Start(p.Id,"manual");Directory.Move(directory,directory+".held");File.WriteAllText(directory,"占用路径");
        run=await service.Advance(run.Id);var steps=await service.Steps(run.Id);
        MailChecks.Check(run.State=="failed"&&steps.Count==4&&steps[0].State=="done"&&(await f.Store.List(dest,0,5)).Items.Count==1,"Failed step replayed copy or ignored policy");
        File.Move(directory,directory+".held-file");Directory.Move(directory+".held",directory);
        await service.Control(run.Id,true);run=await service.Advance(run.Id);steps=await service.Steps(run.Id);
        MailChecks.Check(run.State=="done"&&run.Done==1&&steps.Count==7&&steps[0].Attempts==1&&steps[3].Attempts==2&&messages.Contains("处理完成")&&
            (await f.Store.List(source,0,5)).Items.Count==0 && (await f.Store.List(dest,0,5)).Items.Count==1,"Ordered actions failed: "+run.Detail);
        MailChecks.Check(File.ReadAllBytes(Directory.GetFiles(directory,"*.eml").Single()).SequenceEqual(raw)&&
            File.ReadAllBytes(Directory.GetFiles(directory,"*.bin",SearchOption.AllDirectories).Single()).SequenceEqual(new byte[]{0,1,2,255}),"Export fidelity failure");
        await Put(f.Store,source,"重试");p=await service.Save(p with{Actions=[new(TaskActionKind.ExportEml,Argument:directory,Failure:StepFailure.Retry,Retries:2),new(TaskActionKind.Notify,Argument:"后续")],Approval=null});
        run=await service.Start(p.Id,"retry");Directory.Move(directory,directory+".output");File.WriteAllText(directory,"占用");
        run=await service.Advance(run.Id);MailChecks.Check(run.State=="failed"&&(await service.Steps(run.Id)).Single().Attempts==3&&!messages.Contains("后续"),"Retry bound or stop policy ignored");
        File.Move(directory,directory+".held-again");Directory.Move(directory+".output",directory);await service.Control(run.Id,true);await service.Advance(run.Id);
        p=await service.Save(p with{Actions=[new(TaskActionKind.ExportEml,Argument:directory,Failure:StepFailure.Continue),new(TaskActionKind.Notify,Argument:"继续后续")]});
        run=await service.Start(p.Id,"continue");Directory.Move(directory,directory+".backup");File.WriteAllText(directory,"占用");
        run=await service.Advance(run.Id);
        MailChecks.Check(run.Failed==1&&messages.Contains("继续后续")&&(await service.Steps(run.Id))[0].State=="continued","Continue policy hid failure");
        p=p with{Actions=[new(TaskActionKind.DeletePermanently)]};preview=await service.PreviewActions(p);
        MailChecks.Check(preview.Effects.Single().Contains("无法撤销"),"Permanent removal unclear");
        p=await service.Save(p with{Approval=preview.Approval});run=await service.Start(p.Id,"delete");run=await service.Advance(run.Id);
        MailChecks.Check(run.Done==1&&(await f.Store.List(source,0,5)).Items.Count==0,"Explicitly approved permanent deletion failed");
        await MoveActions();
        await RevokeDuringRun();
        await CheckDestinations();
        Console.WriteLine("PASS ordered copy/marks/labels/EML/attachments/notification, impact-bound delete approval, trash vs permanent, stop/continue/bounded retry and step recovery");
    }

    private static async Task CheckDestinations()
    {
        var f = Fixture();
        var accounts = new AccountService(f.Store);
        var imap = await accounts.Save(new(null, "收发账户", "imap-smtp", "sender@example.invalid"));
        var pop = await accounts.Save(new(null, "下载账户", "pop3", "reader@example.invalid"));
        var sent = Guid.NewGuid();
        using var db = f.Store.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO folders VALUES($sent,$a,'本地发送副本','本地发送副本','local-sent-copy',NULL)";
        cmd.Parameters.AddWithValue("$a", imap.Id.ToString());
        cmd.Parameters.AddWithValue("$sent", sent.ToString());
        cmd.ExecuteNonQuery();
        var plan = new AutomationPlan(Guid.NewGuid(), 0, "检查目录", new(imap.Id, null, "", "count>=0", 0, 0), true)
        {
            Target = new(imap.Id, null, false, "", null, null, 0, 0, false, "", SearchOrder.Oldest, 10, 0, null),
            Actions = [new(TaskActionKind.Copy, sent)]
        };
        await PluginChecks.Reject(() => f.Auto.Save(plan), "其他目录");
        var rules = new ReceiveRuleService(f.Store, f.Search, f.Protocols);
        await PluginChecks.Reject(() => rules.Save(new(Guid.NewGuid(), 0, "错误目录", imap.Id, null, "subject:test", "",
            [new(RuleActionKind.Move, Destination: sent)], 1, true, false, false)), "其他目录");
        var fromPop = plan with { Target = plan.Target! with { Account = pop.Id }, Actions = [new(TaskActionKind.Copy, SqliteMailStore.Inbox)] };
        await f.Auto.PreviewActions(fromPop);
        await PluginChecks.Reject(() => f.Auto.PreviewActions(fromPop with { Actions = [new(TaskActionKind.Move, SqliteMailStore.Inbox)] }), "POP3");
    }

    private static async Task RevokeDuringRun()
    {
        var f = Fixture();
        var account = SqliteMailStore.LocalAccount;
        var source = SqliteMailStore.Inbox;
        var original = await Put(f.Store, source, "保留原件");
        var dest = await f.Protocols.Create(account, null, "临时目标");
        foreach (var last in new[] { new TaskAction(TaskActionKind.Move, dest), new TaskAction(TaskActionKind.DeletePermanently) })
        {
            var plan = ArchiveDefinition(account, source, dest) with
            {
                Archive = null,
                Actions = [new(TaskActionKind.Notify, Argument: "正在处理"), last]
            };
            var preview = await f.Auto.PreviewActions(plan);
            plan = await f.Auto.Save(plan with { Approval = preview.Approval });
            var runner = new MailAutomationService(f.Store, f.Search, f.Protocols, f.Time, message =>
            {
                if (message == "正在处理") f.Auto.Save(plan with { Enabled = false }).GetAwaiter().GetResult();
            });
            var run = await runner.Advance((await runner.Start(plan.Id, "revoke")).Id);
            MailChecks.Check(run.State == "paused" && (await f.Store.List(source, 0, 5)).Items.Single().Id == original,
                "A disabled plan removed the source during a prior step");
            await runner.Cancel(run.Id);
        }

        var other = await new AccountService(f.Store).Save(new(null, "备份邮箱", "local"));
        var cross = await f.Protocols.Create(other.Id, null, "清理前停用");
        var transfer = ArchiveDefinition(account, source, dest) with { Archive = null, Actions = [new(TaskActionKind.Move, cross)] };
        var impact = await f.Auto.PreviewActions(transfer);
        transfer = await f.Auto.Save(transfer with { Approval = impact.Approval });
        var pending = await f.Auto.Start(transfer.Id, "stop-after-write");
        using var db = f.Store.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TRIGGER disable_after_copy AFTER UPDATE OF phase ON transfers WHEN NEW.phase='stored' BEGIN
                UPDATE automation_plan SET definition=json_set(definition,'$.Enabled',json('false'));
            END;
            """;
        cmd.ExecuteNonQuery();
        var stopped = await f.Auto.Advance(pending.Id);
        MailChecks.Check(stopped.State == "paused" && (await f.Store.List(source, 0, 5)).Items.Single().Id == original &&
            (await f.Store.List(cross, 0, 5)).Items.Count == 1, "Withdrawal after writing destination did not protect the original");
        Console.WriteLine("PASS approval withdrawal during prior step and after copy before source cleanup");
    }

    private static async Task MoveActions()
    {
        var f = Fixture();
        var account = SqliteMailStore.LocalAccount;
        var source = SqliteMailStore.Inbox;
        var id = await Put(f.Store, source, "待整理");
        var dest = await f.Protocols.Create(account, null, "指定文件夹");
        var other = await new LocalMailboxService(f.Store, new(f.Store), new MyMailBox.Mail.MimeReader()).Create(new(null, "独立备份", "local"));
        var cross = await f.Protocols.Create(other.Id, null, "跨邮箱目标");
        const TaskActionKind move = TaskActionKind.Move;
        var plan = ArchiveDefinition(account, source, dest) with
        {
            Archive = null,
            Actions = [new(TaskActionKind.Label, Argument: "已核对"), new(move, dest)]
        };
        await PluginChecks.Reject(() => f.Auto.Save(plan), "预览");
        await PluginChecks.Reject(() => f.Auto.PreviewActions(plan with { Actions = [new(move, dest), new(TaskActionKind.Read)] }), "最后");
        await PluginChecks.Reject(() => f.Auto.PreviewActions(plan with { Actions = [new(move, source)] }), "其他目录");
        var preview = await f.Auto.PreviewActions(plan);
        MailChecks.Check(preview.Selected == 1 && preview.Effects.Last().Contains("指定文件夹") && preview.Effects.Last().Contains("移出") &&
            (await f.Store.List(source, 0, 5)).Items.Single().Id == id, "Move preview changed data or hid impact");
        plan = await f.Auto.Save(plan with { Approval = preview.Approval });
        await PluginChecks.Reject(() => f.Auto.Save(plan with { Actions = [new(move, cross)] }), "预览");
        var stale = await f.Auto.Start(plan.Id, "move-stale");
        await f.Protocols.Mark(account, source, [id.ToString()], MailMark.Star, "");
        stale = await f.Auto.Advance(stale.Id);
        MailChecks.Check(stale.Skipped == 1 && (await f.Store.List(source, 0, 5)).Items.Single().Id == id,
            "Moving ignored a newly protected message");
        await f.Protocols.Mark(account, source, [id.ToString()], MailMark.Unstar, "");
        var obsolete = await f.Auto.Start(plan.Id, "old-target");
        var revised = plan with { Actions = [new(move, cross)] };
        plan = await f.Auto.Save(revised with { Approval = (await f.Auto.PreviewActions(revised)).Approval });
        MailChecks.Check((await f.Auto.Advance(obsolete.Id)).State == "paused" && (await f.Store.List(source, 0, 5)).Items.Count == 1,
            "An old run kept unapproved move settings");
        await f.Auto.Cancel(obsolete.Id);
        revised = plan with { Actions = [new(TaskActionKind.Label, Argument: "已核对"), new(move, dest)] };
        plan = await f.Auto.Save(revised with { Approval = (await f.Auto.PreviewActions(revised)).Approval });
        var run = await f.Auto.Advance((await f.Auto.Start(plan.Id, "move")).Id);
        MailChecks.Check(run.Done == 1 && (await f.Store.List(dest, 0, 5)).Items.Single().Id == id &&
            (await f.Protocols.Messages(account, dest, 0, 5)).Items.Single().Labels.Contains("已核对"), "Task move did not keep identity and labels: " + run.Detail);

        var entireAccount = plan with { Target = plan.Target! with { Folder = null } };
        MailChecks.Check((await f.Auto.PreviewActions(entireAccount)).Selected == 0, "Preview counted mail already in the move destination");
        plan = plan with { When = plan.When with { Folder = dest }, Target = plan.Target! with { Folder = dest }, Actions = [new(move, cross)] };
        preview = await f.Auto.PreviewActions(plan);
        plan = await f.Auto.Save(plan with { Approval = preview.Approval });
        run = await f.Auto.Start(plan.Id, "move-across");
        using var db = f.Store.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TRIGGER full_target BEFORE INSERT ON messages BEGIN SELECT RAISE(ABORT,'full disk'); END";
        cmd.ExecuteNonQuery();
        run = await f.Auto.Advance(run.Id);
        MailChecks.Check(run.Failed == 1 && (await f.Store.List(dest, 0, 5)).Items.Single().Id == id, "Target failure lost the source");
        cmd.CommandText = "DROP TRIGGER full_target";
        cmd.ExecuteNonQuery();
        var restart = new MailAutomationService(f.Store, f.Search, f.Protocols, f.Time);
        await restart.Control(run.Id, true);
        run = await restart.Advance(run.Id);
        await restart.Advance(run.Id);
        MailChecks.Check(run.Done == 1 && (await f.Store.List(dest, 0, 5)).Items.Count == 0 &&
            (await f.Store.List(cross, 0, 5)).Items.Single().Subject == "待整理", "Cross-account retry lost or duplicated mail: " + run.Detail);
        Console.WriteLine("PASS task moves: impact approval, ordered labels, direct folder, verified cross-account copy and recovery");
    }
}
