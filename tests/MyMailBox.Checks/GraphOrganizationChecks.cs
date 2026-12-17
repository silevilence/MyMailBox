using Microsoft.Identity.Client;
using MyMailBox.Contracts;
using MyMailBox.Mail;

internal static partial class GraphChecks
{
    public static async Task Organization()
    {
        var store = new SqliteMailStore(Path.Combine(Environment.GetEnvironmentVariable("MYMAILBOX_HOME")!, "graph-organization"));
        var accounts = new AccountService(store);
        Check(GraphAuthorization.Authority("microsoft-365").EndsWith("/organizations") &&
            GraphAuthorization.Authority("outlook-com").EndsWith("/consumers"), "Wrong Microsoft sign-in audience");
        var work = await accounts.Save(new(null, "工作邮箱", "microsoft-365", "worker@example.invalid"));
        var personal = await accounts.Save(new(null, "个人邮箱", "outlook-com", work.Address));
        var auth = new Authorization(new(store)) { Username = work.Address };
        using var http = new HttpClient(new Handler());
        using var graph = new GraphMailService(store, auth, http, Guid.NewGuid().ToString());
        await graph.SignIn(work.Id);
        Check((await graph.Settings(work.Id)) is { SignedIn: true, CanWrite: false }, "Organization should start read only");
        Check(!(await graph.Settings(personal.Id)).SignedIn, "Personal and work grants crossed");
        var receiver = new GraphReceiveProvider(store, graph);
        Check(receiver.Supports(work), "Organization missing from unified receive");
        var protocols = new ProtocolMailService(store) { Graph = graph };
        Check(BuiltinMailboxAdapters.Create(store, graph, protocols).Any(p => p.Type.Id == work.Provider), "Organization folders unavailable");
        foreach (var (code, hint) in new[] { ("AADSTS53003", "条件访问"), ("AADSTS65001", "管理员"), ("AADSTS50020", "租户") })
        {
            auth.Failure = new MsalServiceException("access_denied", code + ": sensitive");
            await Reject(() => graph.Enable(work.Id, default), hint);
            Check((await graph.Settings(work.Id)) is { SignedIn: true, CanWrite: false }, "Consent denial lost reading or granted writes");
        }
        auth.Failure = null;
        await graph.Enable(work.Id, default);
        await graph.SignIn(personal.Id);
        await graph.Disconnect(personal.Id);
        Check((await graph.Settings(work.Id)).CanWrite, "Disconnect affected another account");
        await Writes("microsoft-365");
        await Delta("microsoft-365");
        Console.WriteLine("PASS Microsoft 365 organization fixture: separate grants, tenant policy, inbox and folder adapter");
    }
}
