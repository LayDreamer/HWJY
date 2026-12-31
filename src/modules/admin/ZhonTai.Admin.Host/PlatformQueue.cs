using System;
using System.Collections.Generic;
using FreeSql;
using Hwjy.Messaging;
using HWJY.Marketing.Stocktake;
using HWJY.Marketing.Engagement;
using MySqlConnector;

// Never use a UI user's grant for machine work. Only project durable receipts in
// the pinned database, even when the original operator has since left.
internal sealed class PlatformQueue(LinkPartition link = null) : ILocalQueueScope
{
    public long[] Select(IUnitOfWork unit, int take, long? completing)
    {
        var tx = (MySqlTransaction)unit.GetOrBeginTransaction(false);
        using var cmd = new MySqlCommand { Connection = tx.Connection, Transaction = tx };
        var source = link == null ? """
            JOIN mkt_ch_event e ON e.Doc=q.business_id AND e.TaskId=q.aggregate_key
              AND e.OrgId=JSON_UNQUOTE(JSON_EXTRACT(IF(JSON_VALID(q.payload),q.payload,'{}'),'$.OrgId'))
              AND e.SubjectId=JSON_UNQUOTE(JSON_EXTRACT(IF(JSON_VALID(q.payload),q.payload,'{}'),'$.SubjectId'))
            JOIN mkt_link_mandate m ON m.user_id=m.owner_id AND m.org=e.OrgId AND m.subject_id=e.SubjectId
              AND m.enabled=1 AND m.duty='owner' AND UTC_TIMESTAMP(6)>=m.starts AND UTC_TIMESTAMP(6)<m.expires
            WHERE DATABASE()='admincore_host' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='a05_app'
            """ : """
            JOIN mkt02_audit a ON a.event_id=q.event_id AND q.business_id=a.event_id
              AND q.aggregate_key=CONCAT('mkt02:',a.actor)
            JOIN mkt_link_scope s ON s.singleton=1 AND s.enabled=1 AND s.org=@org
              AND s.subject_id=@subject AND s.binding=@binding
            WHERE DATABASE()='hwjy_i01' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='link_app'
            """;
        // Lock only authorized rows. Both source and authorization are rechecked
        // on completion, including the duplicate-Inbox path.
        var locks = link == null ? " FOR SHARE OF e,m" : " FOR SHARE OF a,s";
        cmd.CommandText = "SELECT q.id FROM pub_outbox q FORCE INDEX(ix_due) " + source +
            " AND @@server_uuid=@uuid AND BINARY q.consumer_key=@consumer" +
            " AND BINARY q.event_type=@event AND q.schema_version=1" +
            (completing.HasValue ? " AND q.id=@id FOR UPDATE OF q" :
                " AND q.due_at<=UTC_TIMESTAMP(6) ORDER BY q.due_at,q.id LIMIT @take FOR UPDATE OF q SKIP LOCKED") + locks;
        cmd.Parameters.AddWithValue("@uuid", link?.Uuid ?? Environment.GetEnvironmentVariable("HWJY_A05_UUID"));
        cmd.Parameters.AddWithValue("@consumer", link == null ? StockProjection.Consumer : Projection.KeyName);
        cmd.Parameters.AddWithValue("@event", link == null ? "ChannelStock" : "mkt02.receipt");
        if (link != null)
        {
            cmd.Parameters.AddWithValue("@org", link.Org);
            cmd.Parameters.AddWithValue("@subject", link.Subject);
            cmd.Parameters.AddWithValue("@binding", link.Binding);
        }
        cmd.Parameters.AddWithValue("@take", take);
        cmd.Parameters.AddWithValue("@id", completing ?? 0);
        using var rows = cmd.ExecuteReader();
        var ids = new List<long>();
        while (rows.Read()) ids.Add(rows.GetInt64(0));
        return ids.ToArray();
    }
}
