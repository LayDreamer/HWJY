using System.Globalization;
using System.Text.RegularExpressions;
using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;
using Yitter.IdGenerator;

namespace HWJY.Marketing.CampaignDesign;

internal sealed partial class DesignStore
{
    public DesignReceipt Authorize(Guid key, DesignAuthorization cmd)
    {
        var id = Id(cmd.Id);
        var user = Id(cmd.UserId);
        var rev = Version(cmd.Revision);
        if (cmd.Action is not ("grant" or "revoke") || actor == user) throw Invalid("授权人或操作无效");
        return Once(key,cmd.Action,cmd,id,rev,() =>
        {
            var r = Load(id,true).Row;
            if (actor.ToString() != r.OwnerId) throw Denied();
            if (rev != r.Revision) throw Stale();
            if (cmd.Action == "revoke")
            {
                Write("UPDATE mkt_cd_grant SET Revoked=1 WHERE DesignId=@p0 AND Revision=@p1 AND Recipient=@p2 AND Revoked=0",
                    id,rev,user);
                return;
            }
            if (!r.Enabled || r.RuleVersion != Rules || !TemplateOk(r) || !CanGrant(Actions(actor)) ||
                !CanReceive(Actions(user))) throw Denied();
            if (cmd.Until == null || !Regex.IsMatch(cmd.Until, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$")
                || !DateTimeOffset.TryParse(cmd.Until,CultureInfo.InvariantCulture,DateTimeStyles.None,out var until)
                || until <= DateTimeOffset.UtcNow) throw Invalid("until · 请选择未来的授权截止时刻并包含时区");
            using var upsert = Command("""
                INSERT INTO mkt_cd_grant(DesignId,Revision,Recipient,GrantedBy,ExpiresAt,Revoked)
                VALUES(@p0,@p1,@p2,@p3,@p4,0)
                ON DUPLICATE KEY UPDATE ExpiresAt=@p4,Revoked=0
                """,[id,rev,user,actor,until.UtcDateTime]);
            upsert.ExecuteNonQuery();
        },user);
    }

    static bool CanGrant(string[] rights) =>
        rights.Contains("scope") && rights.Contains("edit") && rights.Contains("authorize");
    static bool CanReceive(string[] rights) =>
        rights.Contains("scope") && rights.Contains("preview") && rights.Contains("inbox");

    // Both views check the same current owner, target version, grant and live permissions.
    // The shared locks are held through the end of this local read-committed transaction.
    bool CanPreview(DesignRow r, string[] permissions, out string? until)
    {
        until = null;
        if (!r.Enabled || r.RuleVersion != Rules || !TemplateOk(r)) return false;
        var owner = Id(r.OwnerId);
        if (owner == actor) return permissions.Contains("edit") && permissions.Contains("preview");
        if (!CanReceive(permissions) || !CanGrant(Actions(owner))) return false;
        until = Read("""
            SELECT ExpiresAt FROM mkt_cd_grant WHERE DesignId=@p0 AND Revision=@p1 AND Recipient=@p2
              AND GrantedBy=@p3 AND Revoked=0 AND ExpiresAt>UTC_TIMESTAMP(6) FOR SHARE
            """,reader => Utc(reader.GetDateTime(0)),Id(r.Id),r.Revision,actor,owner).SingleOrDefault();
        return until != null;
    }

    public DesignInvitation[] Inbox(string[] permissions)
    {
        if (!CanReceive(permissions)) throw Denied();
        var rows = Read(Fields + " " + Current + """
             AND v.Enabled=1 AND EXISTS(SELECT 1 FROM mkt_cd_grant g WHERE g.DesignId=h.Id AND g.Revision=h.Revision
               AND g.Recipient=@p1 AND g.Revoked=0 AND g.GrantedBy=h.OwnerId AND g.ExpiresAt>UTC_TIMESTAMP(6))
             ORDER BY h.UpdatedAt DESC LIMIT 100 FOR SHARE
            """,Row,org,actor);
        var result = new List<DesignInvitation>();
        foreach (var r in rows)
            if (CanPreview(r,permissions,out var until) && until != null)
                result.Add(new(r.Id,r.Name,r.Kind,r.Status,r.Enabled,r.Revision,until));
        return [.. result];
    }

    public PreviewPage Preview(DesignPreview cmd, string[] permissions)
    {
        var id = Id(cmd.Id);
        var item = Load(id);
        var r = item.Row;
        if (r.Revision != cmd.Revision || !CanPreview(r,permissions,out var until)) throw Expired();
        if (cmd.Sample != null && !DesignRules.Samples.Contains(cmd.Sample)) throw Invalid("sample · 仅允许已登记的合成样例");
        var c = item.Config;
        var trial = DesignRules.Evaluate(c,r.Used,true,cmd.Sample);
        Write("""
            INSERT INTO mkt_cd_access(Id,DesignId,Revision,ActorId,ViewedAt,Result)
            VALUES(@p0,@p1,@p2,@p3,UTC_TIMESTAMP(6),@p4)
            """,YitIdHelper.NextId(),id,r.Revision,actor,cmd.Sample == null ? "opened" : trial.Valid ? "simulated" : "blocked");
        var config = new PreviewRules(c.Material,c.Start,c.End,c.Identity,c.Period,c.ParticipationLimit,
            c.WinLimit,c.ClaimLimit,c.ClaimStart,c.ClaimEnd,c.RedeemStart,c.RedeemEnd,c.RedeemStore,
            c.Pools.Select(p => new PreviewPool(p.Key,p.Rounds,
                p.Prizes.Select(a => new PreviewPrize(a.Kind,a.Count,a.PriceCents)).ToArray())).ToArray(),
            c.Groups.Select(g => new PreviewTarget(g.Product,g.Batch,g.Roster,g.RequireSale)).ToArray());
        // Internal validation messages may expose approval, accounting and roster details.
        DesignIssue[] issues = until == null ? trial.Issues : trial.Valid ? [] :
            [new("config","PENDING_REVIEW","本版本有待核条件，请联系授权人")];
        var result = new PreviewTrial(trial.Valid,issues,trial.Groups);
        return new(cmd.Id,r.Name,r.Revision,config,result,"演示成员 · " + (Id(r.OwnerId) % 10000),until);
    }
}
