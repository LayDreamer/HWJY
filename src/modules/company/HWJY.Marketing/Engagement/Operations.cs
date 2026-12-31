using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeSql;
using Hwjy.Messaging.Contracts;
using MySqlConnector;

namespace HWJY.Marketing.Engagement;

public class EngagementService(IFreeSql db, IOutboxWriter writer, IEvidence facts)
{
    private OrderEvidence? Bound=>facts as OrderEvidence;
    private bool Can(Actor a,string op)=>Bound is {} evidence ? evidence.Allows(a,op) : Access.Can(a,op);

    public Reply Execute(Actor actor, Guid key, Command cmd)
    {
        if (!Can(actor,cmd.Op) || key == Guid.Empty) throw new Refusal("Denied");
        if (cmd.Id is not { Length:<=64 } || cmd.Value is not {Length:<=96} || cmd.Name is not {Length:<=64}
            || cmd.Op is "desk" or "mine" || cmd.Id.Any(char.IsControl)) throw new Refusal("Invalid");
        var request = key.ToString("N");
        var digest = Hash(Bound==null?JsonSerializer.Serialize(new { actor,cmd }):
            JsonSerializer.Serialize(new { actor,cmd,Bound.Terms.Binding,Bound.Physical }));
        // Only detached attestations cross the adapter boundary. Never call a provider under a database lock.
        var proof = cmd.Op is "register" or "bind" or "unbind" ? facts.Verify(actor,cmd.Value) : null;
        var scan = cmd.Op=="scan" ? facts.Resolve(actor,cmd.Value) : null;
        var trade = cmd.Op is "credit" or "estimate" or "reverse" ? facts.Trade(cmd.Op=="reverse"?"return-"+cmd.Id:cmd.Id) : null;
        var qualified = cmd.Op=="grade" && facts.Qualified(cmd.Id,cmd.Value);
        var ready = facts.Available;
        var payment = "";
        if(cmd.Op=="query" && Guid.TryParseExact(cmd.Id,"N",out _) &&
            db.Ado.ExecuteScalar("SELECT request_id FROM mkt02_reward WHERE request_id=@id AND state='unknown'",new {id=cmd.Id})?.ToString()==cmd.Id)
            payment=facts.QueryPayment(cmd.Id);
        using var unit=db.CreateUnitOfWork();
        unit.IsolationLevel=IsolationLevel.ReadCommitted;
        var tx=(MySqlTransaction)unit.GetOrBeginTransaction();
        Bound?.Check(tx);
        var store=new Session(tx,actor,Bound?.Terms);
        if(actor.Role=="member" && cmd.Op!="register" && store.MemberInactive()) throw new Refusal("Denied");
        var old=store.Receipt(request,digest);
        if (old!=null) return old;
        store.Sql("SAVEPOINT business");
        Reply reply;
        try
        {
            reply=cmd.Op switch {
                "register" or "bind" or "unbind" => store.Bind(cmd,proof),
                "level" or "rule" => store.Policy(cmd),
                "grade" or "enable" or "disable" => store.Change(cmd,qualified),
                "trial" or "copy" or "create" or "save" or "submit" or "approve" or "reject" or "revise"
                    => store.Design(key,cmd),
                "publish" or "pause" or "resume" or "end" => store.Publish(cmd,ready),
                "scan" => store.Scan(cmd,scan,request),
                "claim" or "redeem" or "void" or "query" => store.Reward(cmd,payment),
                "credit" or "estimate" or "reverse" => store.Credit(cmd,trade),
                "freeze" or "release" or "settle" => store.Exchange(cmd,request),
                _ => throw new Refusal("Unsupported")
            };
        }
        catch(Exception ex) when(ex is Refusal or ZhonTai.Admin.Core.Exceptions.AppException or MySqlException {Number:1062})
        {
            store.Sql("ROLLBACK TO SAVEPOINT business");
            reply=new(ex is Refusal ? ex.Message : ex is MySqlException ? "Duplicate" : "DesignConflict");
        }
        try
        {
            store.Sql("""
                INSERT INTO mkt02_audit(event_id,actor,role_name,op,digest,target,status,result,at_utc)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,UTC_TIMESTAMP(6))
                """,request,actor.Person,actor.Role,cmd.Op,digest,cmd.Id,reply.Code,JsonSerializer.Serialize(reply));
        }
        catch(MySqlException ex) when(ex.Number==1062)
        {
            unit.Rollback();
            using var replay=db.CreateUnitOfWork();
            var retry = (MySqlTransaction)replay.GetOrBeginTransaction();
            Bound?.Check(retry);
            return new Session(retry,actor,Bound?.Terms).Receipt(request,digest)
                ?? throw new Refusal("RetrySameKey");
        }
        writer.Append(unit,new(request,"mkt02.receipt",1,"mkt02:"+actor.Person,request,
            JsonSerializer.Serialize(new {cmd.Op,reply.Code}),request),Projection.KeyName);
        unit.Commit();
        return reply;
    }

    public object Read(Actor actor,string member="",int page=1)
    {
        if(page is <1 or >1000 || member is not {Length:<=40}) throw new Refusal("Invalid");
        if(!Can(actor,"mine") && !Can(actor,"desk")) throw new Refusal("Denied");
        using var unit=db.CreateUnitOfWork();
        var connection=(MySqlTransaction)unit.GetOrBeginTransaction();
        Bound?.Check(connection);
        var result=new Session(connection,actor,Bound?.Terms).Desk(member,(page-1)*50);
        unit.Commit();
        return result;
    }
    internal static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

internal sealed partial class Session(MySqlTransaction tx,Actor actor,OrderTerms? terms=null)
{
    MySqlCommand Prepare(string sql,object?[] args)
    {
        var cmd=new MySqlCommand(sql,tx.Connection,tx);
        for(var i=0;i<args.Length;i++) cmd.Parameters.AddWithValue("@p"+i,args[i]??DBNull.Value);
        return cmd;
    }
    internal int Sql(string sql,params object?[] args)
    {
        using var cmd=Prepare(sql,args);
        return cmd.ExecuteNonQuery();
    }
    T[] Rows<T>(string sql,Func<MySqlDataReader,T> map,params object?[] args)
    {
        using var cmd=Prepare(sql,args);
        using var reader=cmd.ExecuteReader();
        var rows=new List<T>();
        while(reader.Read()) rows.Add(map(reader));
        return rows.ToArray();
    }
    string Scalar(string sql,params object?[] args)
    {
        using var cmd=Prepare(sql,args);
        return cmd.ExecuteScalar()?.ToString()??"";
    }
    internal Reply? Receipt(string key,string digest) =>
        Rows("SELECT digest,result FROM mkt02_audit WHERE event_id=@p0",
            r=>r.GetString(0)==digest ? JsonSerializer.Deserialize<Reply>(r.GetString(1)) : throw new Refusal("KeyConflict"),key).SingleOrDefault();
    static void Require(bool valid,string reason)
    {
        if(!valid) throw new Refusal(reason);
    }
    static string NewId()=>Guid.NewGuid().ToString("N");
    internal bool MemberInactive()=>Scalar("SELECT 1 FROM mkt02_member WHERE person=@p0 AND active=0 FOR SHARE",actor.Person)=="1";
    string Self()=>Scalar("SELECT id FROM mkt02_member WHERE person=@p0 AND active=1 FOR SHARE",actor.Person);
    static DateTimeOffset Now=>DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
}

public sealed class Projection : ILocalConsumer
{
    public const string KeyName="mkt02.projection";
    public string Key=>KeyName;
    public bool Supports(string eventType,int version)=>eventType=="mkt02.receipt" && version==1;
    public Task ApplyAsync(IUnitOfWork unit, Message message,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var doc=JsonDocument.Parse(message.Payload);
        var tx=(MySqlTransaction)unit.GetOrBeginTransaction(false);
        using var cmd=new MySqlCommand("INSERT INTO mkt02_projection VALUES(@id,@op,@code,UTC_TIMESTAMP(6))",tx.Connection,tx);
        cmd.Parameters.AddWithValue("@id",message.EventId);
        cmd.Parameters.AddWithValue("@op",doc.RootElement.GetProperty("Op").GetString());
        cmd.Parameters.AddWithValue("@code",doc.RootElement.GetProperty("Code").GetString());
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }
}
