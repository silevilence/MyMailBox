using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.UIA3;
using MyMailBox.Mail;
using MyMailBox.Builtins;
using MyMailBox.Runtime;
using Application = FlaUI.Core.Application;

internal static class GraphUiChecks
{
    public static void Run(bool localSamples = false)
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var output = Path.Combine(repo, "artifacts/graph-acceptance/ui-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var workspace = Path.Combine(output, "workspace"); var store = new SqliteMailStore(Path.Combine(workspace, "mail"));
        var account = new AccountService(store).Save(new(null, "个人测试账户", "outlook-com", "synthetic@example.invalid")).GetAwaiter().GetResult();
        if (localSamples)
        {
            var profile = Path.Combine(workspace, "profiles/default");
            DefaultProfile.Ensure(profile);
            var packages = new PluginPackages(Path.Combine(workspace, "plugins"), DefaultProfile.Catalog(workspace));
            packages.Install(Path.Combine(repo, "artifacts/packages/example-importer-1.0.0.zip"));
            packages.Install(Path.Combine(repo, "artifacts/packages/example-mailbox-1.0.0.zip"));
            packages.Install(Path.Combine(repo, "artifacts/packages/example-feed-1.0.0.zip"));
            var config = DefaultProfile.Ordinary;
            var importer = new PluginInstance("reader", "example-importer", "1.0.0", Grants: ["files.read", "mail.write:" + SqliteMailStore.LocalAccount]);
            var mailbox = new PluginInstance("mailbox","example-mailbox","1.0.0",Grants:["mail.read","mail.write","mail.send"]);
            ConfigurationFiles.Save(Path.Combine(profile, "plugins.json"), config with { Instances = [.. config.Instances, importer, mailbox, new("offline-feed", "example-feed", "1.0.0", Grants: ["updates.check"])] });
        }
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("MYMAILBOX_UI_EXE") ?? Path.Combine(repo, "artifacts/publish/MyMailBox.Desktop.exe")) { UseShellExecute = false };
        start.Environment["MYMAILBOX_HOME"] = workspace;
        using var automation = new UIA3Automation(); using var app = Application.Launch(start);
        var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(15)) ?? throw new Exception("No desktop window"); var ui = new Ui(window);
        try
        {
            ui.Find("nav-diagnostics"); // Last startup registration; earlier navigation buttons are replaced while loading.
            ui.Click("nav-accounts/graph"); ui.Status("graph-status", "登录微软账户");
            if (window.FindFirstDescendant(cf => cf.ByAutomationId("graph-client")) is not null || window.FindFirstDescendant(cf => cf.ByAutomationId("graph-save")) is not null) throw new Exception("User login still requires application registration configuration");
            if (!ui.Find("graph-login").IsEnabled) throw new Exception("Direct login is unavailable");
            // The enabled action opens the real Microsoft browser; local UI checks do not trigger personal authorization.
            ui.Click("nav-accounts/manage"); ui.Click("nav-accounts/graph"); ui.Status("graph-status", "登录微软账户");
            ui.Click("graph-root"); ui.Status("graph-status", "尚未连接");
            ui.Click("graph-read"); ui.Status("graph-status", "请选择目录");
            ui.Click("graph-download"); ui.Status("graph-status", "请选择邮件");
            ui.Click("graph-sync"); ui.Status("graph-status", "请先选择云端目录");
            ui.Click("graph-offline"); ui.Status("graph-cache-status", "请先同步一个云端目录");
            ui.Click("graph-disconnect"); ui.Status("graph-status", "已清除");
            window.Focus(); Capture.Element(window).ToFile(Path.Combine(output, "graph-settings.png"));
            ui.Click("nav-accounts/protocols"); ui.Status("protocol-status", "账户");
            window.Focus(); Capture.Element(window).ToFile(Path.Combine(output, "protocol-isolation.png"));
            if (localSamples)
            {
                LocalSampleUiChecks.Run(ui, store, account, output);
                window.Focus(); Capture.Element(window).ToFile(Path.Combine(output, "external-import.png"));
            }
            ui.Click("nav-accounts/manage"); ui.Click("account-new");
            ui.Select("account-provider", 7);
            ui.Text("account-name", "组织样本"); ui.Text("account-address", "worker@example.invalid");
            ui.Click("account-save"); ui.Status("account-status", "账户已保存");
            ui.Click("account-connect"); ui.Status("graph-status", "工作或学校账户");
            ui.Click("graph-root"); ui.Status("graph-status", "尚未连接");
            // The isolated Windows test image contains just this synthetic, server-less account.
            if (Environment.GetEnvironmentVariable("MYMAILBOX_UI_OUTLOOK_FIXTURE") == "1")
            {
                ui.Click("nav-accounts/outlook-import"); ui.Click("outlook-discover");
                ui.Status("outlook-status", "请选择要读取的配置");
                var profiles = ui.Find("outlook-profile").AsComboBox();
                profiles.Expand(); profiles.Items.Single(p => p.Text == "MyMailBoxFixture").Select(); profiles.Collapse();
                ui.Click("outlook-preview"); ui.Status("outlook-status", "已确认 0 个");
                ui.Click("outlook-confirm"); ui.Status("outlook-status", "请选择邮箱类型");
                ui.Select("outlook-provider", 1); ui.Click("outlook-confirm"); ui.Status("outlook-status", "已创建");
                ui.Click("outlook-connect"); ui.Status("graph-status", "工作或学校账户");
                ui.Click("nav-accounts/outlook-import"); ui.Click("outlook-discover"); ui.Status("outlook-status", "请选择要读取的配置");
                ui.Click("outlook-preview"); ui.Status("outlook-status", "已确认 1 个");
                ui.Select("outlook-source", 0); ui.Click("outlook-connect"); ui.Status("graph-status", "工作或学校账户");
            }
            var process = Process.GetProcessById(app.ProcessId); window.Close();
            if (!process.WaitForExit(15000)) throw new Exception("Graph UI did not exit cleanly");
            File.WriteAllText(Path.Combine(output, "result.txt"), "PASS direct-login UI/no Client ID input/reopen/unsigned recovery/disconnect/provider isolation; real Graph login and cloud browser remain untested");
            Console.WriteLine("PASS Graph desktop configuration UI: " + output);
        }
        catch { Capture.Element(window).ToFile(Path.Combine(output, "failure.png")); try { window.Close(); } catch { } throw; }
        finally { if (!app.HasExited) app.Kill(); }
    }
}
