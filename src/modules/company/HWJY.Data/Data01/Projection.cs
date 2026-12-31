using System.Globalization;
using System.Text.Json;
using HWJY.Data.Contracts.Data01;
using HWJY.Data.UnitReview;
using HWJY.Data.Contracts;
using Scope = HWJY.Data.Contracts.Data01.Scope;

namespace HWJY.Data.Data01;

public sealed partial class Governance
{
    internal sealed record Line(string Key,string Code,string Row,string Doc,string Spec,string Unit,
        decimal? Quantity,DateTimeOffset? At,string Org,string Status="Sale",string? Original=null,
        Dictionary<string,string>? Fields=null,string? Previous=null,string? Expected=null);
    private sealed record Batch(long Id,string Source,string Instance,string Type,string Version,
        DateTime Published,string Digest,Line[] Lines);
    private Batch Published(Scope s,long id)
    {
        if(capture!=null) return FromCapture(s,id,capture);
        using var ods=data.Ods();
        return ods.Read("""
            SELECT source,instance,object_type,source_version,published_at,declared,digest,payload FROM lab_publication
            WHERE tenant=@p0 AND org=@p1 AND id=@p2 AND state='Published' AND published_at<=UTC_TIMESTAMP(6)
            """,r=>{
                var payload=r.GetString(7);
                Need(r.GetString(0) is "Nanda" or "ETS" or "NC" or "EAS" or "OA" &&
                    Valid(r.GetString(1)) && Valid(r.GetString(2)) && Valid(r.GetString(3)),"Source");
                Need(Hash(payload)==r.GetString(6),"Digest");
                var lines=JsonSerializer.Deserialize<Line[]>(payload,Json)!;
                Need(lines.Length==r.GetInt32(5) && lines.Length<=10000,"Incomplete");
                Need(lines.All(x=>x!=null && x.Row?.Length<=96 && x.Doc?.Length<=96),"InvalidLine");
                return new Batch(id,r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),
                    DateTime.SpecifyKind(r.GetDateTime(4),DateTimeKind.Utc),r.GetString(6),lines);
            },s.Tenant,s.Org,id).SingleOrDefault()??throw new Reject("Unpublished");
    }
    private sealed record Ticket(string Tenant,string Org,string Digest,string Actor,string Version,int Declared);
    public object Queue(Scope s,long id)
    {
        Permit(s,"run");
        Need(data.Runtime.TargetPrefix=="data01_lab" && data.Settings.Ods=="data01_ods","Isolation");
        var b=Published(s,id);
        using var main=data.Main();
        var rev=main.Read("SELECT revision FROM mdm_d01_scope WHERE tenant=@p0 AND org=@p1",r=>r.GetInt64(0),s.Tenant,s.Org).SingleOrDefault(-1);
        Need(rev>=0,"Forbidden");
        using var ods=data.Ods(true);
        var inputs=Encode(new Ticket(s.Tenant,s.Org,b.Digest,s.Actor,b.Version,b.Lines.Length));
        ods.Write("""
            INSERT INTO int_projection_work(projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs)
            VALUES('D01',@p0,1,@p1,'FULL',@p2) ON DUPLICATE KEY UPDATE id=id
            """,id,rev,inputs);
        return new {batch=id.ToString(),revision=rev.ToString()};
    }

    public bool Step(string tenant,string org,string instance,params string[] sources)
    {
        Need(data.Runtime.TargetPrefix=="data01_lab" && data.Settings.Ods=="data01_ods","Isolation");
        var projector=new Projector(data);
        var work=capture==null ? projector.ClaimGovernance(tenant,org,instance,sources) :
            projector.ClaimPublication(capture);
        if(work==null) return false;
        Need(work.Alias=="D01","Projector");
        var ticket=JsonSerializer.Deserialize<Ticket>(work.Inputs,Json)!;
        var s=new Scope(ticket.Tenant,ticket.Org,ticket.Actor,[]);
        try
        {
            var b=Published(s,work.Round);
            Need(ticket.Digest==b.Digest && ticket.Version==b.Version,"PublicationDrift");
            projector.VerifyWork(work);
            var lease=projector.Acquire();
            try
            {
                data.Transact(db=>{
                    Projector.Fence(db,lease);
                    if(db.Number("""
                        SELECT COUNT(*) FROM std_projection_applied WHERE projector_id='D01' AND scope_version_id=@p0
                        AND projector_version=1 AND mapping_version=@p1 AND subject_key='FULL'
                        """,b.Id,work.Mapping)>0) return false;
                    Need(Lock(db,s)==work.Mapping,"RevisionDrift");
                    Apply(db,s,b,work.Mapping);
                    db.Write("""
                        INSERT INTO std_projection_applied(projector_id,scope_version_id,projector_version,mapping_version,
                            subject_key,applied_at,result_ref,inputs,publish_seq,visible)
                        VALUES('D01',@p0,1,@p1,'FULL',UTC_TIMESTAMP(6),@p2,@p3,@p0,1)
                        """,b.Id,work.Mapping,b.Digest,work.Inputs);
                    db.Write("""
                        UPDATE std_projection_applied SET visible=0 WHERE projector_id='D01' AND scope_version_id=@p0 AND mapping_version<@p1
                        """,b.Id,work.Mapping);
                    Projector.Fence(db,lease);
                    return true;
                });
            }
            finally {projector.Release(lease);}
        }
        catch(Reject error) {projector.Confirm(work,error.Message switch {"RevisionDrift"=>"Stale",_=>"Quarantined"}); return true;}
        data.Runtime.Probe("after-main");
        projector.Confirm(work);
        return true;
    }

    internal static string ConvertField(Rule rule,string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw)) throw new Reject("MissingField");
        var inv=CultureInfo.InvariantCulture;
        switch(rule.Conversion)
        {
            case "Code": case "Enum":
                return rule.Dictionary!.GetValueOrDefault(raw)??throw new Reject("InvalidCode");
            case "Date":
                Need(DateOnly.TryParseExact(raw,"yyyy-MM-dd",inv,DateTimeStyles.None,out _),"InvalidDate");
                return raw;
            case "Instant":return Time(raw).ToString("O",inv);
            case "Text":Need(Valid(raw),"InvalidText");return raw;
            default:
                Need(decimal.TryParse(raw,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,inv,out var n)
                    && n is > -100000000000000m and <100000000000000m,"InvalidNumber");
                var scale=rule.Conversion switch {"Money"=>2,"Quantity"=>4,"Integer"=>0,_=>throw new Reject("Conversion")};
                Need(decimal.Round(n,scale)==n,"Precision");
                return n.ToString(inv);
        }
    }
    private static void Apply(Sql db,Scope s,Batch b,long rev)
    {
        var all=Entries(db,s).Where(x=>x.State=="Approved" && x.Rule.ObjectType==b.Type).ToArray();
        var local=all.Where(x=>x.Rule.Instance==b.Instance && x.Rule.Source==b.Source).ToArray();
        var dup=b.Lines.GroupBy(x=>x.Row).Where(x=>x.Count()>1).Select(x=>x.Key).ToHashSet();
        var facts=b.Lines.Select(l=>new UnitFact(s.Tenant,l.Org,b.Instance,s.Tenant,l.Row,l.Code,l.Code,l.Spec,
            b.Id.ToString(),l.At,b.Published,l.Quantity,l.Unit,l.Status,b.Digest,b.Version,l.Key,l.Original)).ToArray();
        var n=0;
        foreach(var line in b.Lines)
        {
            var fact=facts[n++];
            string? reason=null;
            Entry? map=null,unit=null;
            decimal? quantity=null;
            Dictionary<string,string> fields=new();
            List<string> versions=[];
            try
            {
                Need(Valid(line.Key)&&Valid(line.Row)&&Valid(line.Doc)&&Valid(line.Code),"MissingKey");
                Need(!dup.Contains(line.Row!),"Duplicate");
                Need(line.Org==s.Org,"WrongOrg");
                Need(line.Status is not ("Deleted" or "Cancelled" or "Missing"),"DeletionReview");
                Need(line.Status is "Sale" or "Return" or "Reversal","Status");
                Need(line.At.HasValue && line.At<=b.Published && line.At.Value.Year>1000,"BusinessTime");
                var at=line.At!.Value.UtcDateTime;
                if(line.Previous!=null)
                {
                    Need(db.Number("""
                        SELECT COUNT(*) FROM std_d01_fact WHERE tenant=@p0 AND org=@p1 AND source=@p2 AND instance=@p3
                        AND object_type=@p4 AND row_key=@p5 AND original_version=@p6 AND published_at<@p7
                        """,s.Tenant,s.Org,b.Source,b.Instance,b.Type,line.Row,line.Previous,b.Published)>0,"CorrectionMissing");
                }
                var matches=local.Where(x=>x.Rule.Kind=="Mapping" && x.Rule.Key==line.Key && x.Active(at)).ToArray();
                Need(matches.Length==1,matches.Length==0?"MissingMapping":"MappingConflict");
                map=matches[0];
                var m=map.Rule;
                Need(m.Code==line.Code && (string.IsNullOrEmpty(m.Spec)||m.Spec==line.Spec),"CodeDrift");
                Need(all.Any(x=>x.Rule.Kind=="Object" && x.Rule.Target==m.Target && x.Active(at)),"InactiveObject");
                Need(line.Expected==null || line.Expected==m.Target,"ResultMismatch");
                foreach(var f in local.Where(x=>x.Rule.Kind=="Field" && x.Active(at)))
                {
                    versions.Add(f.Revision!);
                    Need(fields.TryAdd(f.Rule.Target,ConvertField(f.Rule,line.Fields?.GetValueOrDefault(f.Rule.Field))),"FieldConflict");
                }
                if(b.Type=="Product" && (line.Quantity!=null || !string.IsNullOrEmpty(line.Unit) || line.Status!="Sale"))
                {
                    Need(!string.IsNullOrWhiteSpace(line.Unit) && line.Quantity!=null,"QuantityUnit");
                    var basis=at;
                    if(line.Status!="Sale")
                    {
                        var original=facts.Where(x=>x.SourceKey==line.Original && x.DocumentType=="Sale").ToArray();
                        Need(original.Length==1 && original[0].OccurredAt!=null && original[0].OccurredAt<=line.At,"InvalidAdjustment");
                        // A reversal undoes the original booking. A return has its own business instant.
                        if(line.Status=="Reversal") basis=original[0].OccurredAt!.Value.UtcDateTime;
                        Need(map.Active(basis),"AdjustmentMapping");
                    }
                    var rules=all.Where(x=>x.Rule.Kind=="Unit" && x.Rule.Target==m.Target && x.Rule.Spec==line.Spec
                        && x.Rule.Unit==line.Unit && x.Active(basis)).ToArray();
                    Need(rules.Length==1,rules.Length==0?"MissingUnit":"UnitConflict");
                    unit=rules[0];
                    string Format(string time)=>Time(time).ToString(UnitEngine.MappingTimeFormat,CultureInfo.InvariantCulture);
                    var mappings=local.Where(x=>x.Rule.Kind=="Mapping" && x.Rule.Key==line.Key)
                        .Select(x=>new UnitMapping(s.Tenant,s.Org,b.Instance,s.Tenant,x.Rule.Code,x.Rule.Code,
                            string.IsNullOrEmpty(x.Rule.Spec)?line.Spec:x.Rule.Spec,
                            new MappingRow(b.Source,line.Key,x.Rule.Target,x.Revision!,Format(x.Rule.From),Format(x.Rule.Until),
                                x.Reviewer!,x.Rule.Basis,b.Version,line.Row))).ToArray();
                    var history=all.Where(x=>x.Rule.Kind=="Unit" && x.Rule.Target==m.Target &&
                        x.Rule.Spec==line.Spec && x.Rule.Unit==line.Unit)
                        .Select(x=>new UnitRule(s.Tenant,s.Org,m.Target,fact.BatchId,x.Rule.Spec,x.Rule.Unit,x.Rule.Code,
                            x.Rule.Numerator/x.Rule.Denominator,Time(x.Rule.From),Time(x.Rule.Until),
                            x.Revision!,x.Rule.Basis,true,b.Instance)).ToArray();
                    var effective=fact with {OccurredAt=basis};
                    var rows=line.Status=="Sale"?new[]{effective}:facts.Select(x=>x==fact?effective:x).ToArray();
                    var result=UnitEngine.Compare(effective,new(rows,mappings,history));
                    if(result.Reason!=null) throw new Reject(result.Reason);
                    quantity=result.StandardQuantity;
                }
            }
            catch(Reject ex){reason=ex.Message;}
            var output=new {quantity=reason==null?quantity:null,standardUnit=unit?.Rule.Code,mapBasis=map?.Rule.Basis,
                unitBasis=unit?.Rule.Basis,versions,fields,correction=line.Previous,adoption="PendingIntegration",posting="Unknown"};
            db.Write("""
                INSERT INTO std_d01_fact(tenant,org,batch,revision,observation_no,source,instance,object_type,row_key,doc,
                    original_version,occurred_at,published_at,standard_id,map_version,unit_version,reason,input_line,output_line)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18)
                """,s.Tenant,s.Org,b.Id,rev,n,b.Source,b.Instance,b.Type,line.Row,line.Doc,b.Version,
                    line.At is {Year:>1000}?line.At.Value.UtcDateTime:null,b.Published,reason==null?map?.Rule.Target:null,map?.Revision,unit?.Revision,reason,Encode(line),Encode(output));
            long id=db.Number("SELECT LAST_INSERT_ID()");
            Observe(db,s,b,line,id,n,reason);
        }
    }
}

