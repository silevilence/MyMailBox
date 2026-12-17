using Microsoft.Data.Sqlite;
using MyMailBox.Contracts;

namespace MyMailBox.Mail;

public sealed class MailboxReceiveProvider : IReceiveProvider
{
    private readonly SqliteMailStore _store;
    private readonly Func<IReadOnlyList<IMailboxProvider>> _providers;
    public MailboxReceiveProvider(SqliteMailStore store, Func<IReadOnlyList<IMailboxProvider>> providers)
    {
        _store = store;
        _providers = providers;
        using var db = store.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS provider_inbox_sync(
                account TEXT PRIMARY KEY, provider TEXT NOT NULL, folder TEXT NOT NULL, cursor TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS provider_inbox(
                account TEXT NOT NULL, provider TEXT NOT NULL, folder TEXT NOT NULL, item TEXT NOT NULL,
                key TEXT NOT NULL UNIQUE, stamp INTEGER NOT NULL, subject TEXT NOT NULL, sender TEXT NOT NULL, raw BLOB,
                PRIMARY KEY(account,provider,folder,item));
            CREATE INDEX IF NOT EXISTS provider_inbox_order ON provider_inbox(account,provider,stamp DESC,key DESC);
            """;
        command.ExecuteNonQuery();
        using var tx = db.BeginTransaction();
        command.Transaction = tx;
        command.CommandText = "SELECT count(*) FROM pragma_table_info('provider_inbox') WHERE name='local_id'";
        if ((long)command.ExecuteScalar()! == 0)
        {
            command.CommandText = """
                ALTER TABLE provider_inbox ADD COLUMN local_id TEXT REFERENCES messages(id) ON DELETE SET NULL;
                ALTER TABLE provider_inbox ADD COLUMN seen INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE provider_inbox_sync ADD COLUMN ready INTEGER NOT NULL DEFAULT 0;
                """;
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }
    private IMailboxProvider? Find(MailAccount account) => (account.Provider.Contains('/') || account.Provider=="exchange-eas") ?
        _providers().SingleOrDefault(p => p.Type.Id == account.Provider && p.Type.Features.HasFlag(MailboxFeatures.Delta)) : null;
    public bool Supports(MailAccount account) => Find(account) != null;
    public bool CanReadCache(MailAccount account) => account.Provider.Contains('/') || account.Provider == "exchange-eas";
    private static MailboxIdentity Identity(MailAccount a) => new(a.Id,a.Address);
    private static SqliteCommand Command(SqliteConnection db,MailAccount a,string sql)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$a",a.Id.ToString()); cmd.Parameters.AddWithValue("$p",a.Provider);
        return cmd;
    }
    public async Task Receive(MailAccount account,int range,CancellationToken token)
    {
        var p = Find(account) ?? throw new InvalidDataException("需要启用接收插件。");
        var identity = Identity(account);
        var folder = (await p.Folders(identity,token)).SingleOrDefault(f => f.Role == "inbox") ?? throw new InvalidDataException("提供者缺少收件箱。");
        using var db = _store.Open();
        using var state = Command(db,account,"SELECT cursor FROM provider_inbox_sync WHERE account=$a AND provider=$p AND folder=$folder");
        state.Parameters.AddWithValue("$folder",folder.Id);
        var cursor = state.ExecuteScalar() as string;
        state.CommandText = "SELECT ready FROM provider_inbox_sync WHERE account=$a AND provider=$p AND folder=$folder";
        bool historical = !Convert.ToBoolean(state.ExecuteScalar());
        var inbox = new CloudInbox(account.Id, account.Provider + "/" + folder.Id);
        // Save each page with its continuation. A stopped plugin can resume at the last committed page.
        for (var remaining = range; remaining > 0;)
        {
            var count = Math.Min(remaining,100);
            var page = await p.Delta(identity,folder.Id,cursor,count,token);
            if (page.More && page.Cursor == cursor) throw new InvalidDataException("接收插件返回了重复游标。");
            using var tx = db.BeginTransaction();
            using var cmd = Command(db,account,"");
            cmd.Transaction = tx; cmd.Parameters.AddWithValue("$folder",folder.Id);
            cmd.CommandText = "DELETE FROM provider_inbox WHERE account=$a AND (provider<>$p OR folder<>$folder)";
            cmd.ExecuteNonQuery();
            var item = cmd.Parameters.Add("$item",SqliteType.Text);
            cmd.CommandText = "DELETE FROM provider_inbox WHERE account=$a AND provider=$p AND folder=$folder AND item=$item";
            foreach (var removed in page.Removed) { item.Value = removed; cmd.ExecuteNonQuery(); }
            var stamp = cmd.Parameters.Add("$stamp",SqliteType.Integer);
            var subject = cmd.Parameters.Add("$subject",SqliteType.Text);
            var sender = cmd.Parameters.Add("$sender",SqliteType.Text);
            var key = cmd.Parameters.Add("$key",SqliteType.Text);
            var preserve = cmd.Parameters.Add("$preserve", SqliteType.Integer);
            var seen = cmd.Parameters.Add("$seen", SqliteType.Integer);
            var downloads = CloudInbox.Downloads(tx, account.Id);
            cmd.CommandText = """
                INSERT INTO provider_inbox(account,provider,folder,item,key,stamp,subject,sender,seen)
                VALUES($a,$p,$folder,$item,$key,$stamp,$subject,$sender,$seen)
                ON CONFLICT(account,provider,folder,item) DO UPDATE SET stamp=excluded.stamp,subject=excluded.subject,sender=excluded.sender,
                    seen=excluded.seen, raw=CASE WHEN $preserve THEN provider_inbox.raw END,
                    local_id=CASE WHEN $preserve THEN provider_inbox.local_id END
                RETURNING key
                """;
            foreach (var changed in page.Changed)
            {
                token.ThrowIfCancellationRequested(); item.Value = changed.Id;
                stamp.Value = changed.Date?.ToUnixTimeMilliseconds() ?? 0; subject.Value = changed.Subject; sender.Value = changed.Sender;
                preserve.Value = changed.OriginalUnchanged;
                seen.Value = changed.Read;
                var candidate = Guid.NewGuid().ToString("N");
                key.Value = candidate;
                if (cmd.ExecuteScalar() as string == candidate)
                    inbox.Arrived(tx, downloads, changed.Id, candidate, changed.Subject, historical || changed.Historical);
            }
            cmd.CommandText = """
                INSERT INTO provider_inbox_sync(account,provider,folder,cursor,ready) VALUES($a,$p,$folder,$cursor,$ready)
                ON CONFLICT(account) DO UPDATE SET provider=$p,folder=$folder,cursor=$cursor,ready=$ready
                """;
            cmd.Parameters.AddWithValue("$ready", !historical || !page.More);
            cmd.Parameters.AddWithValue("$cursor",page.Cursor);
            cmd.ExecuteNonQuery(); tx.Commit();
            if (!page.More) break;
            cursor = page.Cursor; remaining -= count;
        }
        await inbox.DownloadWaiting(_store, range, (key, t) => Download(account, key, t), token);
    }
    public Task<IReadOnlyList<InboxMessage>> Inbox(MailAccount a,InboxPosition? before,int limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var db = _store.Open();
        using var cmd = Command(db,a,"""
            SELECT stamp,key,subject,sender,raw IS NOT NULL OR local_id IS NOT NULL FROM provider_inbox WHERE account=$a AND provider=$p
            AND (stamp,key)<($time,$key) ORDER BY stamp DESC,key DESC LIMIT $limit
            """);
        return Task.FromResult(ProtocolReceiveProvider.ReadInbox(cmd,a,before,limit));
    }
    public async Task<string> Open(MailAccount a,string key,CancellationToken token)
    {
        var id = await Download(a, key, token) ?? throw new InvalidDataException("邮件已不在此收件箱。");
        var parsed = await new MimeReader().Parse(await _store.Read(id, token), token);
        return parsed.Text.Length > 0 ? parsed.Text : "请在本地邮箱打开已下载的 HTML 正文或附件。";
    }

    private async Task<Guid?> Download(MailAccount a, string key, CancellationToken token)
    {
        using var db = _store.Open();
        const string where = " WHERE account=$a AND provider=$p AND key=$key";
        using var cmd = Command(db, a, "SELECT folder,item,raw,local_id,seen FROM provider_inbox" + where);
        cmd.Parameters.AddWithValue("$key", key);
        string folder, item;
        bool read;
        byte[]? raw;
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) return null;
            if (!row.IsDBNull(3)) return Guid.Parse(row.GetString(3));
            folder = row.GetString(0);
            item = row.GetString(1);
            raw = row.IsDBNull(2) ? null : (byte[])row[2];
            read = row.GetBoolean(4);
        }
        if (raw == null)
        {
            var provider = Find(a) ?? throw new InvalidDataException("需要启用此邮箱插件。");
            raw = await BuiltinMailboxAdapters.ReadOriginal(provider, Identity(a), folder, item, token);
        }
        var parsed = await new MimeReader().Parse(raw, token);
        using var tx = db.BeginTransaction();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT local_id FROM provider_inbox" + where;
        var existing = cmd.ExecuteScalar();
        if (existing == null) return null;
        if (existing is string cached) return Guid.Parse(cached);
        using var insert = db.CreateCommand();
        insert.Transaction = tx;
        var id = SqliteMailStore.InsertMessage(insert, CloudInbox.Downloads(tx, a.Id), raw, parsed, isRead: read);
        cmd.CommandText = "UPDATE provider_inbox SET local_id=$id,raw=NULL" + where;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        cmd.ExecuteNonQuery();
        token.ThrowIfCancellationRequested();
        tx.Commit();
        return id;
    }
}
