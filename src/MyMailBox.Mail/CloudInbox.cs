using Microsoft.Data.Sqlite;
using MyMailBox.Contracts;
using System.Security.Cryptography;
using System.Text;

namespace MyMailBox.Mail;

/// <summary>Rules and arrival tasks share one download per event, queued with the remote cursor.
/// A failed download stays waiting until the next sync.</summary>
internal sealed class CloudInbox(Guid account, string scope)
{
    private readonly string _prefix = "cloud/" + Digest(account + "/" + scope) + "/";
    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static Guid Downloads(SqliteTransaction tx, Guid account)
    {
        using var cmd = tx.Connection!.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$a", account.ToString());
        cmd.CommandText = "SELECT provider FROM accounts WHERE id=$a AND enabled AND NOT removed";
        var provider = cmd.ExecuteScalar() as string ?? throw new InvalidDataException("账户已停用或移除。");
        var graph = GraphProvider.Supports(provider);
        cmd.Parameters.AddWithValue("$role", graph ? "graph-downloads" : "provider-downloads");
        cmd.CommandText = "SELECT id FROM folders WHERE account_id=$a AND role=$role";
        if (cmd.ExecuteScalar() is string id) return Guid.Parse(id);
        var folder = Guid.NewGuid();
        var label = graph ? GraphProvider.Label(provider) : provider == "exchange-eas" ? "Exchange" : "插件邮箱";
        cmd.CommandText = "INSERT INTO folders VALUES($id,$a,$name,$path,$role,NULL)";
        cmd.Parameters.AddWithValue("$id", folder.ToString());
        cmd.Parameters.AddWithValue("$name", label + " 已下载");
        cmd.Parameters.AddWithValue("$path", label + " / 已下载");
        cmd.ExecuteNonQuery();
        return folder;
    }

    internal void Arrived(SqliteTransaction tx, Guid folder, string remote, string key, string subject, bool historical)
    {
        RuleInbox.Arrived(tx, folder, key, _prefix + Digest(remote), historical, subject);
    }

    internal async Task DownloadWaiting(SqliteMailStore store, int limit,
        Func<string, CancellationToken, Task<Guid?>> download, CancellationToken token)
    {
        using var db = store.Open();
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$account", account.ToString());
        cmd.Parameters.AddWithValue("$pattern", _prefix + "*");
        cmd.Parameters.AddWithValue("$limit", limit);
        cmd.CommandText = """
            WITH work(event,item,active,created,seq) AS (
                SELECT w.event,w.item,r.id IS NOT NULL,w.created,w.rowid FROM rule_run w
                LEFT JOIN receive_rule r ON r.id=w.rule AND r.version=w.version AND r.enabled
                WHERE w.state='waiting' AND w.account=$account AND w.event GLOB $pattern
                UNION ALL
                SELECT event,pending_item,1,COALESCE(retry_order,at),rowid FROM automation_signal
                WHERE origin=$account AND kind='received' AND event GLOB $pattern AND handled=0 AND pending_item IS NOT NULL
            )
            SELECT event,item,MAX(active) FROM work GROUP BY event,item ORDER BY min(created),min(seq) LIMIT $limit
            """;
        var pending = new List<(string Event, string Key, bool Active)>();
        using (var rows = cmd.ExecuteReader())
            while (rows.Read()) pending.Add((rows.GetString(0), rows.GetString(1), rows.GetBoolean(2)));
        foreach (var request in pending)
        {
            token.ThrowIfCancellationRequested();
            Guid? local;
            try { local = request.Active ? await download(request.Key, token) : null; }
            catch (InvalidDataException error) when (MailboxFailure.Kind(error) == null)
            {
                // One malformed/oversized message must not block newer deliveries behind it.
                using var defer = db.CreateCommand();
                defer.CommandText = """
                    UPDATE rule_run SET detail='无法读取完整原文，请检查邮件大小和格式。下次同步将重试。',
                        created=unixepoch()+1 WHERE event=$event AND state='waiting';
                    UPDATE automation_signal SET retry_order=unixepoch()+1 WHERE event=$event AND handled=0 AND pending_item IS NOT NULL
                    """;
                defer.Parameters.AddWithValue("$event", request.Event);
                defer.ExecuteNonQuery();
                continue;
            }
            using var tx = db.BeginTransaction();
            using var update = db.CreateCommand();
            update.Transaction = tx;
            update.CommandText = """
                UPDATE rule_run SET state=CASE WHEN $id IS NULL THEN 'skipped' ELSE 'pending' END,
                    item=COALESCE($id,item), detail=CASE WHEN $id IS NULL THEN '邮件已移出或规则已变更。' ELSE '已下载，等待判断' END
                WHERE event=$event AND state='waiting';
                UPDATE automation_signal SET pending_item=NULL,handled=($id IS NULL)
                WHERE event=$event AND handled=0 AND pending_item IS NOT NULL
                """;
            update.Parameters.AddWithValue("$event", request.Event);
            update.Parameters.AddWithValue("$id", (object?)local?.ToString() ?? DBNull.Value);
            update.ExecuteNonQuery();
            tx.Commit();
        }
    }
}
