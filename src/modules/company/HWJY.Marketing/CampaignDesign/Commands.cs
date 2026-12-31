using HWJY.Marketing.CampaignDesign.Rules;
using HWJY.Marketing.Contracts;
using MySqlConnector;
using System.Text.Json;
using System.Text.RegularExpressions;
using Yitter.IdGenerator;
using ZhonTai.Admin.Core.Dto;

namespace HWJY.Marketing.CampaignDesign;

internal sealed partial class DesignStore
{
    // A receipt is inserted first, then committed only together with the immutable revision or grant.
    // An INSERT on the unique key waits for the original transaction to commit or roll back.
    DesignReceipt Once(Guid key, string op, object request, long id, int revision, Action execute, long? recipient = null)
    {
        var hash = Digest(new { subject = 0, org, actor, op, key });
        var digest = Digest(request);
        try
        {
            Write("""
                INSERT INTO mkt_cd_receipt(RequestId,Digest,SubjectId,OrgId,ActorId,Operation,DesignId,Revision,Recipient,CreatedAt)
                VALUES(@p0,@p1,0,@p2,@p3,@p4,@p5,@p6,@p7,UTC_TIMESTAMP(6))
                """,hash,digest,org,actor,op,id,revision,recipient);
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            var prior = Read("""
                SELECT Digest,DesignId,Revision FROM mkt_cd_receipt
                WHERE RequestId=@p0 AND SubjectId=0 AND OrgId=@p1 AND ActorId=@p2
                """, r => (Hash:r.GetString(0), Id:r.GetInt64(1), Rev:r.GetInt32(2)),hash,org,actor).Single();
            if (prior.Hash != digest) throw ResultOutput.Exception("同一操作标识已用于不同内容", "M02.Conflict");
            return new(prior.Id.ToString(),prior.Rev);
        }
        execute();
        return new(id.ToString(),revision);
    }

    static string Name(string? value) => value?.Trim() is { Length: >= 1 and <= 64 } name &&
        Regex.IsMatch(name, @"\A[\p{L}\p{Nd} _·（）()、—-]+\z") ? name : throw Invalid("名称须为 1–64 个文字、数字或常用分隔符");
    static DesignConfig Safe(DesignConfig? config) => DesignRules.Safe(config) ? config! : throw Invalid("config 字段格式不受支持");
    static int Version(int? value) => value is > 0 and < int.MaxValue ? value.Value : throw Invalid("请核对原版本");
    void Validate(DesignConfig config, DesignRow row)
    {
        var trial = DesignRules.Evaluate(config,row.Used,TemplateOk(row),terms:terms);
        if (!trial.Valid) throw Invalid($"{trial.Issues[0].Field} · {trial.Issues[0].Reason}");
    }
    void Append(long id, int rev, string op, string name, DesignConfig config, string status, bool enabled,
        long template, int templateVersion, long source, int from)
    {
        var digest = Digest(new { id, template, templateVersion, rules = Rules, config = DesignRules.Responsibility(config) });
        var basis = op == "approve" ? rev : Read("""
            SELECT Revision FROM mkt_cd_revision WHERE DesignId=@p0 AND Responsibility=@p1 AND Operation='approve'
            ORDER BY Revision DESC LIMIT 1
            """,r => r.GetInt32(0),id,digest).SingleOrDefault();
        Write("""
            INSERT INTO mkt_cd_revision(DesignId,Revision,Name,Status,Enabled,Config,RuleVersion,Responsibility,
                BasisRevision,SourceId,SourceRevision,ActorId,Operation,CreatedAt)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,UTC_TIMESTAMP(6))
            """,id,rev,name,status,enabled,JsonSerializer.Serialize(config),Rules,digest,basis,source,from,actor,op);
        if (rev > 1)
            Write("""
                UPDATE mkt_cd_head SET Revision=@p0,UpdatedAt=UTC_TIMESTAMP(6)
                WHERE Id=@p1 AND SubjectId=0 AND OrgId=@p2 AND Revision=@p3
                """,rev,id,org,rev-1);
    }
    public DesignReceipt Edit(Guid key, DesignEdit cmd)
    {
        if (cmd.Action is not ("create" or "copy" or "save" or "revise" or "submit" or "withdraw" or "enable" or "disable"))
            throw Invalid("操作不在配置清单");
        var create = cmd.Action == "create";
        var copy = cmd.Action == "copy";
        if (create && (!string.IsNullOrEmpty(cmd.Id) || cmd.Revision != null)) throw Invalid("新模板不接受旧编号或版本");
        var original = create ? 0 : Id(cmd.Id);
        var id = create || copy ? YitIdHelper.NextId() : original;
        var rev = create || copy ? 1 : Version(cmd.Revision)+1;
        return Once(key,cmd.Action,cmd,id,rev,() =>
        {
            if (create || copy)
            {
                long template = 0;
                int templateVersion = 0;
                var kind = cmd.Kind ?? "template";
                DesignConfig config;
                if (copy)
                {
                    var prior = Load(original);
                    var r = prior.Row;
                    if (r.Revision != Version(cmd.Revision)) throw Stale();
                    if (!r.Enabled || !TemplateOk(r)) throw Invalid("template · 停用模板不允许复制");
                    if (kind != r.Kind && !(r.Kind == "template" && kind is "plan" or "campaign")
                        && !(r.Kind == "plan" && kind == "campaign")) throw Invalid("不能逆向转换活动类型");
                    if (r.Status != "approved" && !(r.Status == "draft" && r.OwnerId == actor.ToString() && r.Kind == kind))
                        throw Invalid("跨类型新建须引用已审核版本");
                    if (kind != "template")
                    {
                        template = r.Kind == "template" ? original : Id(r.TemplateId);
                        templateVersion = r.Kind == "template" ? r.Revision : r.TemplateVersion;
                    }
                    config = DesignRules.Copy(prior.Config);
                }
                else
                {
                    if (kind != "template") throw Invalid("方案和活动应从已审核版本新建");
                    config = Safe(cmd.Config);
                }
                Write("""
                    INSERT INTO mkt_cd_head(Id,SubjectId,OrgId,Kind,OwnerId,Revision,TemplateId,TemplateVersion,UpdatedAt)
                    VALUES(@p0,0,@p1,@p2,@p3,1,@p4,@p5,UTC_TIMESTAMP(6))
                    """,id,org,kind,actor,template,templateVersion);
                Append(id,rev,cmd.Action,Name(cmd.Name),config,"draft",true,template,templateVersion,original,cmd.Revision ?? 0);
            }
            else
            {
                var prior = Load(id,true);
                var r = prior.Row;
                if (r.OwnerId != actor.ToString()) throw Denied();
                if (r.Revision != cmd.Revision) throw Stale();
                var (status,active) = (r.Status,r.Enabled);
                var (name,config) = (r.Name,prior.Config);
                switch (cmd.Action)
                {
                    case "disable" when r.Kind == "template" && active && status != "pending": active = false; break;
                    case "enable" when r.Kind == "template" && !active: active = true; break;
                    case "withdraw" when status == "pending": status = "draft"; break;
                    case "revise" when status == "approved" && TemplateOk(r): status = "draft"; break;
                    case "save" when status == "draft" && TemplateOk(r):
                        config = Safe(cmd.Config);
                        name = Name(cmd.Name);
                        break;
                    case "submit" when status == "draft":
                        Validate(config,r);
                        status = "pending";
                        break;
                    default: throw Invalid("当前状态或模板不允许该操作，请查看历史");
                }
                Append(id,rev,cmd.Action,name,config,status,active,long.Parse(r.TemplateId),r.TemplateVersion,id,r.Revision);
            }
        });
    }
    public DesignReceipt Review(Guid key, DesignReview cmd)
    {
        if (cmd.Action is not ("approve" or "reject")) throw Invalid("请选择通过或退回");
        var id = Id(cmd.Id);
        var rev = Version(cmd.Revision)+1;
        return Once(key,cmd.Action,cmd,id,rev,() =>
        {
            var item = Load(id,true);
            var r = item.Row;
            if (r.OwnerId == actor.ToString()) throw Denied();
            if (r.Revision != cmd.Revision || r.Status != "pending") throw Stale();
            if (cmd.Action == "approve") Validate(item.Config,r);
            Append(id,rev,cmd.Action,r.Name,item.Config,cmd.Action == "approve" ? "approved" : "draft",
                r.Enabled,long.Parse(r.TemplateId),r.TemplateVersion,id,r.Revision);
        });
    }
}
