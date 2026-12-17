using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using MyMailBox.Contracts;

namespace MyMailBox.Desktop;

internal static class AccountProviderChoices
{
    private static readonly Choice ImapSmtp = new("imap-smtp", "IMAP + SMTP");
    private static readonly Choice Imap = new("imap", "IMAP（仅收）");
    private static readonly Choice Smtp = new("smtp", "SMTP（仅发）");
    private static readonly Choice Pop = new("pop3", "POP3（仅收）");
    private static readonly Choice Personal = new(GraphProvider.Personal, "Outlook.com（个人账户）");
    private static readonly Choice Organization = new(GraphProvider.Organization, "Microsoft 365（工作或学校账户）");
    private static readonly Choice Exchange = new("exchange-eas", "公司 Exchange（ActiveSync）");

    internal static readonly Choice[] BuiltIn = [new("local", "本地邮箱"), ImapSmtp, Imap, Smtp, Pop, Personal, Exchange, Organization];
    internal static readonly Choice[] OutlookImport = [Personal, Organization, Exchange, ImapSmtp, Imap, Pop, Smtp];

    internal static ComboBox Picker(Choice[] choices, int selected = -1) => new()
    {
        ItemsSource = choices,
        ItemTemplate = new FuncDataTemplate<Choice>((choice, _) => new TextBlock { Text = choice?.Label }),
        SelectedIndex = selected,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
}
