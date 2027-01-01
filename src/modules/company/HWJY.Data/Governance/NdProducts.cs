using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hwjy.Public.Contracts;

namespace HWJY.Data.Governance;

public sealed record NdBatch(string Job,long Org,string Instance,int Company,long Run,DateTime Started,DateTime Ended,
    DateTime Published,int Expected,int Added,int Changed,string Digest,(ProductSource Source,string Json,string Hash)[] Rows);

public sealed class NdProducts : INdProducts
{
    static string Hash(string x)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(x)));
    static DbCommand Cmd(DbTransaction tx,string sql,params object?[] values)
    {
        var cmd=tx.Connection!.CreateCommand();
        cmd.Transaction=tx;cmd.CommandText=sql;
        for(int i=0;i<values.Length;i++){
            var p=cmd.CreateParameter();p.ParameterName="@p"+i;p.Value=values[i]??DBNull.Value;cmd.Parameters.Add(p);
        }
        return cmd;
    }
    static void Write(DbTransaction tx,string sql,params object?[] values)
    {
        using var cmd=Cmd(tx,sql,values);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Nd.Stale");
    }
    static string[] Read(DbTransaction tx,string sql,params object?[] values)
    {
        using var cmd=Cmd(tx,sql,values);using var r=cmd.ExecuteReader();
        var data=new List<string>();
        while(r.Read())data.Add(r.GetString(0));
        return data.ToArray();
    }
    static string Code(long org,string job,string source)=>"ND_"+Hash($"{org}/{job}/{source}")[..20];
    static void Record(DbTransaction tx,long id,string request,string digest,string action,long actor)
        =>Write(tx,"""
            INSERT INTO mdm_nd_history(request_id,digest,mapping_id,revision,action_name,actor,occurred,snapshot)
            SELECT @p1,@p2,id,rev,@p3,@p4,updated,JSON_OBJECT('state',status,'basis',basis,'item',CAST(item AS CHAR),
            'spec',spec,'unit',unit_name,'candidate',CAST(candidate AS CHAR),'packUnit',pack_unit,'factor',factor,
            'operator',CAST(operator_id AS CHAR),'reviewer',CAST(reviewer_id AS CHAR),'effective',effective)
            FROM mdm_nd_mapping WHERE id=@p0
            """,id,request,digest,action,actor);

    public void Project(DbTransaction tx,NdBatch batch,ICatalogIntake target)
    {
        if(batch.Expected!=batch.Rows.Length || batch.Expected is <1 or >5000 || batch.Instance!="Nanda-Product-Dev" ||
           batch.Rows.Any(r=>!string.Equals(Hash(r.Json),r.Hash,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
        var rules=ProductRules.Evaluate(batch.Rows.Select(r=>r.Source).ToArray(),batch.Company);
        Write(tx,"""
          INSERT INTO mdm_nd_run VALUES(@p0,@p1,@p2,@p3,'Product',@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11)
          """,batch.Job,batch.Org,batch.Instance,batch.Company,batch.Run,batch.Started,batch.Ended,batch.Published,
          batch.Expected,batch.Added,batch.Changed,batch.Digest);
        for(int i=0;i<rules.Length;i++){
            var (source,json,hash)=batch.Rows[i];var v=rules[i];string key=source.id.ToString();
            long? item=null;
            if(v.State=="Adopted")
            {
                try{item=target.Adopt(tx,batch.Org,0,Code(batch.Org,batch.Job,key),v.Name,v.Spec,v.Unit,null);}
                catch(ArgumentException){v=v with {State="Pending",Flags=v.Flags+"、目录冲突"};}
            }
            Write(tx,"""
              INSERT INTO mdm_nd_mapping(job,org,source_id,raw_json,raw_digest,normalized_code,normalized_name,spec,
               unit_name,flags,status,item,basis,operator_id,effective,updated)
              VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,0,IF(@p11 IS NULL,NULL,UTC_TIMESTAMP(6)),UTC_TIMESTAMP(6))
              """,batch.Job,batch.Org,key,json,hash,v.Code,v.Name,v.Spec,v.Unit,v.Flags,v.State,item,item!=null?ProductRules.Basis:v.Flags);
            using var identity=Cmd(tx,"SELECT LAST_INSERT_ID()");
            Record(tx,Convert.ToInt64(identity.ExecuteScalar()),Hash(batch.Job+"/"+key),hash,"project",0);
        }
    }

    public bool Governed(DbTransaction tx,long org,long item)
    {
        using var cmd=Cmd(tx,"""
           SELECT 1 FROM mdm_nd_history h JOIN mdm_nd_mapping m ON m.id=h.mapping_id
           WHERE m.org=@p0 AND h.snapshot->>'$.item'=CAST(@p1 AS CHAR) LIMIT 1
           """,org,item);
        return cmd.ExecuteScalar()!=null;
    }

    public NdResult Page(DbTransaction tx,long org,string? keyword,string? status,string? anomaly,string? id,int page,int size,string? source,string? condition)
    {
        if(page is <1 or >10000 || size is <1 or >100 || keyword?.Length>200 || source is not (null or "" or "Nanda")
           || id!=null && (!long.TryParse(id,out var parsed)||parsed.ToString()!=id))throw new ArgumentException();
        var run=Read(tx,"""
          SELECT JSON_OBJECT('job',r.job,'run',CAST(r.run_id AS CHAR),'instance',r.instance,'company',CAST(r.company AS CHAR),
           'started',r.started,'ended',r.ended,'published',r.published,'expected',r.expected,'added',r.added,'changed',r.changed,
           'governed',COUNT(*),'adopted',SUM(m.status='Adopted'),'pending',SUM(m.status IN ('Pending','Review')),
           'archived',SUM(m.status='Archived'),'rejected',SUM(m.status='Rejected'),'issues',SUM(m.flags<>''))
          FROM mdm_nd_run r JOIN mdm_nd_mapping m ON m.job=r.job AND m.org=r.org WHERE r.org=@p0 GROUP BY r.job
          """,org).SingleOrDefault()??throw new UnauthorizedAccessException();
        const string where="""
            FROM mdm_nd_mapping m WHERE org=@p0 AND (@p1='' OR status=@p1 OR (@p1='Outstanding' AND status IN ('Pending','Review')))
            AND (@p2='' OR LOCATE(@p2,normalized_code)>0 OR LOCATE(@p2,normalized_name)>0)
            AND (@p3='' OR LOCATE(@p3,flags)>0) AND (@p4='' OR id=@p4)
            AND (@p5='' OR CASE WHEN raw_json->>'$.v.delete'='1' THEN 'deleted'
              WHEN raw_json->>'$.v.delete'='0' AND raw_json->>'$.v.is_checked'='1' THEN 'active'
              WHEN raw_json->>'$.v.delete'='0' AND raw_json->>'$.v.is_checked'='0' THEN 'unchecked' ELSE 'unknown' END=@p5)
            """;
        object[] args=[org,status??"",keyword?.Trim()??"",anomaly??"",id??"",condition??""];
        using var count=Cmd(tx,"SELECT COUNT(*) "+where,args);
        int total=Convert.ToInt32(count.ExecuteScalar());
        var rows=Read(tx,"""
          SELECT JSON_OBJECT('id',CAST(id AS CHAR),'job',job,'raw',raw_json->'$.v','digest',raw_digest,'name',normalized_name,
            'code',normalized_code,'spec',spec,'unit',unit_name,'packUnit',pack_unit,'factor',factor,'flags',flags,
            'state',status,'item',CAST(item AS CHAR),'candidate',CAST(candidate AS CHAR),'revision',rev,'basis',basis,
            'operator',CAST(operator_id AS CHAR),'reviewer',CAST(reviewer_id AS CHAR),'effective',effective,'updated',updated)
          """+" "+where+$" ORDER BY FIELD(status,'Review','Adopted','Pending','Rejected','Archived'),id LIMIT {size} OFFSET {(page-1)*size}",args);
        var history=id==null?Array.Empty<string>():Read(tx,"""
          SELECT JSON_OBJECT('revision',revision,'action',action_name,'actor',CAST(actor AS CHAR),'date',occurred,'detail',snapshot)
          FROM mdm_nd_history h JOIN mdm_nd_mapping m ON m.id=h.mapping_id
          WHERE m.org=@p0 AND m.id=@p1 ORDER BY revision DESC
          """,org,id);
        return new(run,rows,total,history);
    }
    public string Decide(DbTransaction tx,long org,long actor,NdDecision input,Guid request,ICatalogIntake target)
    {
        if(!long.TryParse(input.Id,out var id)||id.ToString()!=input.Id || request==Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Basis)||input.Basis.Length>140||input.Basis.Any(char.IsControl))throw new ArgumentException();
        var key=Hash($"{org}/{actor}/{request}");var digest=Hash(JsonSerializer.Serialize(input));
        using(var locked=Cmd(tx,"SELECT id FROM mdm_nd_mapping WHERE org=@p0 AND id=@p1 FOR UPDATE",org,id))
            if(locked.ExecuteScalar()==null)throw new UnauthorizedAccessException();
        var prior=Read(tx,"SELECT digest FROM mdm_nd_history WHERE request_id=@p0",key);
        if(prior.Length!=0)return prior.Single()==digest?input.Id:throw new ArgumentException();
        using var doc=JsonDocument.Parse(Page(tx,org,null,null,null,input.Id,1,1,null,null).Rows.Single());
        var row=doc.RootElement;
        string Value(string k)=>row.GetProperty(k).GetString()??"";
        var raw=row.GetProperty("raw");var state=Value("state");
        if(row.GetProperty("revision").GetInt32()!=input.Revision || state=="Archived")throw new ArgumentException();
        switch(input.Action){
            case "hold" when state=="Adopted":
                var old=long.Parse(Value("item"));
                target.Withdraw(tx,org,actor,old);
                Write(tx,"""
                   UPDATE mdm_nd_mapping SET status='Pending',candidate=item,item=NULL,rev=rev+1,basis=@p1,
                   effective=NULL,operator_id=@p2,reviewer_id=NULL,updated=UTC_TIMESTAMP(6) WHERE id=@p0
                   """,id,input.Basis,actor);
                break;
            case "submit" when state is "Rejected" or "Pending":
                if(new[]{input.Unit,input.Spec}.Any(v=>string.IsNullOrWhiteSpace(v)||v.Trim()!=v||v.Length>60||v.Any(char.IsControl))
                   || input.PackUnit==null||input.PackUnit.Length>30 || input.PackUnit.Any(char.IsControl)
                   || (string.IsNullOrWhiteSpace(input.PackUnit)!=(input.Factor==null)) || input.Factor is <=0 or >9999999999
                   || input.Factor is decimal f && decimal.Round(f,6)!=f || input.PackUnit==input.Unit)throw new ArgumentException();
                long? candidate=string.IsNullOrEmpty(input.Item)?null:long.Parse(input.Item);
                if(candidate!=null && candidate.ToString()!=input.Item)throw new ArgumentException();
                Write(tx,"""
                  UPDATE mdm_nd_mapping SET status='Review',rev=rev+1,operator_id=@p1,basis=@p2,spec=@p3,unit_name=@p4,
                   pack_unit=@p5,factor=@p6,candidate=@p7,reviewer_id=NULL,updated=UTC_TIMESTAMP(6) WHERE id=@p0
                  """,id,actor,input.Basis,input.Spec,input.Unit,input.PackUnit,input.Factor,candidate);
                break;
            case "approve" or "reject" when state=="Review" && Value("operator")!=actor.ToString():
                long? item=null;
                if(input.Action=="approve"){
                    if(raw.GetProperty("delete").ToString()!="0"||raw.GetProperty("is_checked").ToString()!="1"||
                        Value("name")==""||Value("code")==""||Value("flags").Contains("编码重复")||Value("flags").Contains("同码不同名"))
                        throw new ArgumentException();
                    var match=Value("candidate");
                    // Serialize reviews of different rows competing for the same catalog identity.
                    using var gate=Cmd(tx,"SELECT job FROM mdm_nd_run WHERE job=@p0 AND org=@p1 FOR UPDATE",Value("job"),org);
                    if(gate.ExecuteScalar()==null)throw new UnauthorizedAccessException();
                    if(match!="" && Governed(tx,org,long.Parse(match))){
                        using var previous=Cmd(tx,"""
                          SELECT snapshot->>'$.item' FROM mdm_nd_history WHERE mapping_id=@p0
                          AND snapshot->>'$.state'='Adopted' ORDER BY revision DESC LIMIT 1
                          """,id);
                        if((string?)previous.ExecuteScalar()!=match)throw new ArgumentException();
                        target.RestoreHeld(tx,org,actor,long.Parse(match),Value("spec"),Value("unit"));
                        item=long.Parse(match);
                    }else item=target.Adopt(tx,org,actor,Code(org,Value("job"),raw.GetProperty("id").ToString()),
                        Value("name"),Value("spec"),Value("unit"),match==""?null:long.Parse(match));
                }
                Write(tx,"""
                  UPDATE mdm_nd_mapping SET status=@p1,rev=rev+1,item=@p2,basis=@p3,reviewer_id=@p4,
                  effective=IF(@p2 IS NULL,NULL,UTC_TIMESTAMP(6)),updated=UTC_TIMESTAMP(6) WHERE id=@p0
                  """,id,item==null?"Rejected":"Adopted",item,input.Basis,actor);
                break;
            default:throw new ArgumentException();
        }
        Record(tx,id,key,digest,input.Action,actor);
        return input.Id;
    }
}
