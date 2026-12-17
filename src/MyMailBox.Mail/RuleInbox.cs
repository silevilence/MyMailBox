using Microsoft.Data.Sqlite;
using MyMailBox.Contracts;

namespace MyMailBox.Mail;

internal static class RuleInbox
{
    internal static void Initialize(SqliteCommand cmd)
    {
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS receive_rule(id TEXT PRIMARY KEY,version INTEGER NOT NULL,name TEXT NOT NULL,account TEXT,folder TEXT,
                priority INTEGER NOT NULL,enabled INTEGER NOT NULL,history INTEGER NOT NULL,definition TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS rule_run(id TEXT PRIMARY KEY,event TEXT NOT NULL,rule TEXT NOT NULL,version INTEGER NOT NULL,
                name TEXT NOT NULL,account TEXT NOT NULL,folder TEXT NOT NULL,item TEXT NOT NULL,priority INTEGER NOT NULL,
                definition TEXT NOT NULL,state TEXT NOT NULL,detail TEXT NOT NULL,created INTEGER NOT NULL,UNIQUE(event,rule));
            CREATE TABLE IF NOT EXISTS rule_action_log(op TEXT PRIMARY KEY,run TEXT NOT NULL REFERENCES rule_run(id),ordinal INTEGER NOT NULL,
                kind INTEGER NOT NULL,state TEXT NOT NULL,source TEXT NOT NULL,item TEXT NOT NULL,destination TEXT,target TEXT,undo TEXT,detail TEXT NOT NULL,UNIQUE(run,ordinal));
            CREATE INDEX IF NOT EXISTS rule_run_work ON rule_run(state,created,priority);
            CREATE TABLE IF NOT EXISTS pop_rule_baseline(account TEXT NOT NULL,source TEXT NOT NULL,PRIMARY KEY(account,source));
            """;
        cmd.ExecuteNonQuery();
    }

    internal static void Arrived(SqliteTransaction tx, Guid folder, string key, string eventId, bool historical, string? cloudSubject = null)
    {
        using var cmd = tx.Connection!.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO rule_run
            SELECT lower(hex(randomblob(16))),$event,r.id,r.version,r.name,f.account_id,f.id,$item,r.priority,r.definition,
                $state,$detail,unixepoch()
            FROM receive_rule r JOIN folders f ON f.id=$folder
            WHERE r.enabled AND ($history=0 OR r.history) AND (r.account IS NULL OR r.account=f.account_id) AND (r.folder IS NULL OR r.folder=f.id)
            """;
        cmd.Parameters.AddWithValue("$event", eventId); cmd.Parameters.AddWithValue("$item", key); cmd.Parameters.AddWithValue("$folder", folder.ToString());
        cmd.Parameters.AddWithValue("$state", cloudSubject == null ? "pending" : "waiting");
        cmd.Parameters.AddWithValue("$detail", cloudSubject == null ? "等待判断" : "等待同步下载原文");
        cmd.Parameters.AddWithValue("$history", historical); cmd.ExecuteNonQuery();
        if(!historical)
        {
            cmd.CommandText="SELECT account_id FROM folders WHERE id=$folder";
            if(cmd.ExecuteScalar() is string owner)
            {
                AutomationSignals.Post(tx, "received", owner, eventId, cloudItem: cloudSubject == null ? null : key, downloads: folder);
                if (cloudSubject != null)
                {
                    ActivityCenter.Add(cmd, "mail/" + eventId, "received", owner, "收到邮件：" + cloudSubject,
                        "打开统一收件箱查看。", "account", owner);
                    return;
                }
                cmd.CommandText=uint.TryParse(key,out _)?"SELECT subject FROM imap_summaries WHERE folder=$folder AND uid=$item":"SELECT subject FROM messages WHERE folder_id=$folder AND id=$item";
                var subject=cmd.ExecuteScalar() as string??"新邮件";
                ActivityCenter.Add(cmd,"mail/"+owner+"/"+eventId,"received",owner,"收到邮件："+subject,"新邮件已进入收件记录。","mail",key,folder.ToString());
            }
        }
    }

    internal static bool PopBaseline(SqliteMailStore store, Guid account, string source, bool complete)
    {
        using var db = store.Open(); using var c = db.CreateCommand();
        c.Parameters.AddWithValue("$a", account.ToString()); c.Parameters.AddWithValue("$s", source);
        if (complete) { c.CommandText = "INSERT OR IGNORE INTO pop_rule_baseline VALUES($a,$s)"; c.ExecuteNonQuery(); }
        c.CommandText = "SELECT count(*) FROM pop_rule_baseline WHERE account=$a AND source=$s";
        return (long)c.ExecuteScalar()! != 0;
    }
}
