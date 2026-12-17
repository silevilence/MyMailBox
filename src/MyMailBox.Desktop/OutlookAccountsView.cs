using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using MyMailBox.Contracts;

namespace MyMailBox.Desktop;

internal sealed class OutlookAccountsView : UserControl, IDisposable
{
    private readonly CancellationTokenSource _life = new();
    private readonly StackPanel _form = new() { Spacing = 8, MaxWidth = 800 };
    private readonly ComboBox _profiles = new(), _accounts = new(), _matches = new();
    private readonly TextBox _name = new(), _email = new(), _tags = new();
    private readonly TextBlock _source = new() { TextWrapping = TextWrapping.Wrap }, _result = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _fields = new() { Spacing = 8, IsVisible = false };
    private readonly EndpointFields _incoming = new("收件"), _outgoing = new("发件");
    private readonly ComboBox _provider = new()
    {
        ItemsSource = new Choice[]
        {
            new(GraphProvider.Personal, "Outlook.com（个人账户）"),
            new(GraphProvider.Organization, "Microsoft 365（工作或学校账户）"),
            new("exchange-eas", "公司 Exchange（ActiveSync）"),
            new("imap-smtp", "IMAP + SMTP"), new("imap", "IMAP（仅收）"),
            new("pop3", "POP3（仅收）"), new("smtp", "SMTP（仅发）")
        },
        ItemTemplate = new FuncDataTemplate<Choice>((c, _) => new TextBlock { Text = c?.Label })
    };
    private readonly Button _commit, _connect = new() { IsVisible = false };
    private (string Provider, Guid Id)? _last;
    private string SelectedProvider => (_provider.SelectedItem as Choice)?.Id ?? throw new InvalidDataException("请选择邮箱类型。");
    private bool _busy;

    public OutlookAccountsView(IOutlookAccountImport service, Action<string, Guid> connect)
    {
        _form.Children.Add(new TextBlock { Text = "导入经典 Outlook 账户", FontSize = 26 });
        _form.Children.Add(new TextBlock { Text = "选择本机 Outlook 配置，查看可导入的邮箱设置。确认后重新授权。不会读取 Outlook 的密码或登录令牌。", TextWrapping = TextWrapping.Wrap });
        Button(_form, "查找经典 Outlook 配置", "outlook-discover", async () =>
        {
            var profiles = await service.Profiles(_life.Token);
            _profiles.ItemsSource = profiles;
            _profiles.SelectedIndex = profiles.Count > 0 ? 0 : -1;
            _result.Text = profiles.Count == 0 ? "未发现经典 Outlook 16 配置。新 Outlook 可在“账户管理”中重新添加。" : "请选择要读取的配置。";
        });
        Field(_form, "来源配置", _profiles, "outlook-profile");
        _profiles.SelectionChanged += (_, _) => { _accounts.ItemsSource = null; _fields.IsVisible = _connect.IsVisible = false; };
        Button(_form, "查看此配置中的账户", "outlook-preview", async () =>
        {
            if (_profiles.SelectedItem is not string profile) throw new InvalidDataException("请先选择来源配置。");
            var entries = await service.Preview(profile, _life.Token);
            _accounts.ItemsSource = entries;
            _accounts.SelectedIndex = Array.FindIndex(entries.ToArray(), e => e.ImportedAccount == null);
            _result.Text = entries.Count == 0 ? "这份配置中没有可导入的邮箱账户。" : $"共 {entries.Count} 个来源账户，已确认 {entries.Count(e => e.ImportedAccount != null)} 个。";
        });
        _accounts.ItemTemplate = new FuncDataTemplate<OutlookAccountPreview>((a, _) => new TextBlock { Text = a == null ? "" : $"{a.Name}  {a.Address}{(a.ImportedAccount != null ? " · 已确认" : a.SourceChanged ? " · 来源已变化" : "")}" });
        Field(_form, "来源账户", _accounts, "outlook-source");
        _form.Children.Add(_source);
        _form.Children.Add(_fields);
        Field(_fields, "邮箱类型", _provider, "outlook-provider");
        _provider.SelectionChanged += (_, _) => ShowEndpoints();
        Field(_fields, "显示名", _name, "outlook-name");
        Field(_fields, "邮箱地址", _email, "outlook-address");
        Field(_fields, "本地标签（逗号分隔）", _tags, "outlook-tags");
        _fields.Children.Add(_incoming.Panel);
        _fields.Children.Add(_outgoing.Panel);
        _matches.ItemTemplate = new FuncDataTemplate<MailAccount>((a, _) => new TextBlock { Text = a == null ? "" : $"{a.Name} · {a.Address} · {a.Alias}" });
        Button(_fields, "查找同类型、同地址的已有账户", "outlook-find-match", async () =>
        {
            var matches = await service.Matches(SelectedProvider, _email.Text ?? "", _life.Token);
            _matches.ItemsSource = matches;
            _matches.SelectedIndex = -1;
            _result.Text = matches.Count == 0 ? "没有匹配项，可以创建新账户。" : "请选择要沿用的账户。将沿用该账户的收发设置。";
        });
        Field(_fields, "使用已有账户（可选）", _matches, "outlook-match");
        _commit = Button(_fields, "确认并创建账户", "outlook-confirm", async () =>
        {
            var source = Selection();
            var matched = (_matches.SelectedItem as MailAccount)?.Id;
            var edit = new AccountEdit(null, _name.Text ?? "", SelectedProvider, _email.Text ?? "", Tags: (_tags.Text ?? "").Split([',','，'], StringSplitOptions.RemoveEmptyEntries));
            var settings = matched == null ? new ProtocolSettings(_incoming.Read(), _outgoing.Read()) : new();
            var profile = (string)_profiles.SelectedItem!;
            var result = await service.ImportSource(profile, source, edit, settings, matched, _life.Token);
            var entries = await service.Preview(profile, _life.Token);
            _accounts.ItemsSource = entries;
            _result.Text = matched != null ? $"已映射到 {result.Name}，沿用原有连接配置。" : $"已创建 {result.Name}。请继续设置收发或登录。";
            _accounts.SelectedIndex = Array.FindIndex(entries.ToArray(), e => e.ImportedAccount == null);
            OfferConnection(result.Provider, result.Id, result.Name);
        });
        _matches.SelectionChanged += (_, _) => _commit.Content = _matches.SelectedItem == null ? "确认并创建账户" : "使用选中的账户";
        _accounts.SelectionChanged += (_, _) => ShowSelection();
        _email.TextChanged += (_, _) => _matches.ItemsSource = null;
        Button(_fields, "取消本次导入", "outlook-cancel", () =>
        {
            _accounts.SelectedIndex = -1;
            _result.Text = "已取消本次导入。";
            return Task.CompletedTask;
        });
        AutomationProperties.SetAutomationId(_result, "outlook-status");
        _form.Children.Add(_result);
        AutomationProperties.SetAutomationId(_connect, "outlook-connect");
        _connect.Click += (_, _) => { if (_last is { } target) connect(target.Provider, target.Id); };
        _form.Children.Add(_connect);
        Content = new ScrollViewer { Content = _form };
    }

    private OutlookAccountPreview Selection() => _accounts.SelectedItem as OutlookAccountPreview ?? throw new InvalidDataException("请选择来源账户。");

    private void OfferConnection(string provider, Guid id, string name)
    {
        _last = (provider, id);
        _connect.Content = GraphProvider.Supports(provider) ? $"登录「{name}」" : $"设置「{name}」的收发";
        _connect.IsVisible = true;
    }

    private void ShowEndpoints()
    {
        _matches.ItemsSource = null;
        if (_accounts.SelectedItem is not OutlookAccountPreview a) return;
        var provider = (_provider.SelectedItem as Choice)?.Id;
        _incoming.Fill(a.Incoming, provider is "imap" or "imap-smtp" or "pop3");
        _outgoing.Fill(a.Outgoing, provider is "smtp" or "imap-smtp");
    }

    private void ShowSelection()
    {
        _connect.IsVisible = false;
        _matches.ItemsSource = null;
        if (_accounts.SelectedItem is not OutlookAccountPreview a) { _fields.IsVisible = false; _source.Text = ""; return; }
        _source.Text = MyMailBox.Mail.OutlookAccountImport.DescribeFields(a);
        if (a.ImportedAccount is { } id)
        {
            _fields.IsVisible = false;
            _source.Text += " 已确认此项。可继续选择其他来源账户。";
            OfferConnection(a.ImportedProvider ?? a.Provider, id, a.Name);
            return;
        }
        if (a.SourceChanged) _source.Text += " 来源配置已变化，请重新核对字段并确认映射。";
        _fields.IsVisible = true;
        _provider.SelectedItem = _provider.Items.OfType<Choice>().FirstOrDefault(c => c.Id == a.Provider);
        _provider.IsEnabled = a.Provider == "";
        _name.Text = a.Name; _email.Text = a.Address; _tags.Text = "";
        ShowEndpoints();
    }

    private Button Button(StackPanel panel, string label, string id, Func<Task> action)
    {
        var button = new Button { Content = label };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) =>
        {
            if (_busy) return;
            _busy = true; _form.IsEnabled = false;
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { _result.Text = e.Message; }
            finally { _busy = false; _form.IsEnabled = true; }
        };
        panel.Children.Add(button); return button;
    }
    private static void Field(StackPanel panel, string label, Control control, string id)
    {
        panel.Children.Add(new TextBlock { Text = label });
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(control, label); AutomationProperties.SetAutomationId(control, id);
        panel.Children.Add(control);
    }
    private sealed class EndpointFields
    {
        public StackPanel Panel { get; } = new() { Spacing = 4 };
        private readonly TextBox _host = new(), _port = new(), _user = new();
        private readonly ComboBox _tls = new() { ItemsSource = new[] { "隐式 TLS", "STARTTLS" } };
        public EndpointFields(string title)
        {
            var prefix = title == "收件" ? "outlook-in-" : "outlook-out-";
            Field(Panel, title + "服务器", _host, prefix + "host"); Field(Panel, title + "端口", _port, prefix + "port");
            Field(Panel, title + "登录名", _user, prefix + "user"); Field(Panel, title + "加密方式", _tls, prefix + "tls");
        }
        public void Fill(OutlookEndpoint? e, bool visible)
        {
            Panel.IsVisible = visible; _host.Text = e?.Host; _port.Text = e?.Port?.ToString(); _user.Text = e?.User; _tls.SelectedIndex = -1;
        }
        public MailEndpoint? Read()
        {
            if (!Panel.IsVisible) return null;
            if (!int.TryParse(_port.Text, out var number) || _tls.SelectedIndex < 0) throw new InvalidDataException("请核对端口并选择加密方式。");
            return new(_host.Text?.Trim() ?? "", number, _user.Text?.Trim() ?? "", _tls.SelectedIndex == 0 ? MailTls.Implicit : MailTls.StartTls);
        }
    }
    public void Dispose() { _life.Cancel(); _life.Dispose(); }
}
