using FreeSql;
using Hwjy.Messaging;
using Hwjy.Messaging.Contracts;
using HWJY.Marketing.Engagement;

static class Reliability
{
    sealed class Abort(IOutboxWriter inner):IOutboxWriter
    {
        public void Append(IUnitOfWork unit,Message message,params string[] consumers)
        {
            inner.Append(unit,message,consumers);
            throw new OperationCanceledException();
        }
    }
    static void Check(bool result,string assertion)
    {
        if(!result)throw new InvalidOperationException(assertion);
        Console.WriteLine(assertion+" PASS");
    }
    public static async Task Run(IFreeSql db)
    {
        var store=new MessageStore(db,new MessagingOptions{LeaseMs=500,BackoffMs=20});
        var actor=new Actor("probe",99,"member",602,"0");
        var service=new EngagementService(db,store,new Fixtures());
        int Count(string table)=>Convert.ToInt32(db.Ado.ExecuteScalar("SELECT COUNT(*) FROM "+table));
        Check(Count("mkt02_audit")==0,"empty");
        var key=Guid.NewGuid();
        var register=new Command("register",Value:"mini");
        try {new EngagementService(db,new Abort(store),new Fixtures()).Execute(actor,key,register);}
        catch(OperationCanceledException){Console.WriteLine("injected after append");}
        Check(Count("mkt02_member")==0 && Count("mkt02_audit")==0 && Count("pub_outbox")==0,"rollback");
        service.Execute(actor,key,register);
        Check(Count("mkt02_member")==1 && Count("mkt02_audit")==1 && Count("pub_outbox")==1,"commit");
        var stale=store.Claim("old",1).Single();
        await Task.Delay(650);
        var fresh=store.Claim("retry",1).Single();
        var handler=new Projection();
        bool fenced=false;
        try {await store.CompleteAsync(stale,handler,default);}catch(LeaseLostException){fenced=true;}
        Check(fenced && Count("pub_inbox")==0 && Count("mkt02_projection")==0,"expired token fenced");
        Check(store.Fail(fresh,Failure.Transient)==1,"consumer transient retry");
        await Task.Delay(100);
        var retry=store.Claim("next",1).Single();
        Check(await store.CompleteAsync(retry,handler,default) && !await store.CompleteAsync(retry,handler,default)
            && Count("pub_inbox")==1 && Count("mkt02_projection")==1,"duplicate delivery suppressed");
        var manager=Fixtures.Users["manager"];
        var channel=Fixtures.Users["channel"];
        service.Execute(manager,Guid.NewGuid(),new("rule","receipt","A-1",Units:10,Rate:50,Start:"2025-01-01 00:00:00"));
        var credit=new Command("credit","R0",Version:1);
        var outCount=Count("pub_outbox");
        var id=Guid.NewGuid();
        try {new EngagementService(db,new Abort(store),new Fixtures()).Execute(channel,id,credit);}
        catch(OperationCanceledException){Console.WriteLine("injected after credit append");}
        Check(Count("mkt02_wallet")==0 && Count("mkt02_ledger")==0 && Count("pub_outbox")==outCount,"points rollback");
        Check(service.Execute(channel,id,credit).Code=="Credited" && Count("mkt02_wallet")==1 &&
            Count("mkt02_ledger")==1 && Count("pub_outbox")==outCount+1,"points commit");
        service.Execute(manager,Guid.NewGuid(),new("reverse","R0"));
        service.Execute(actor,Guid.NewGuid(),new("bind",Value:"official"));
        Check(store.Claim("interrupted",1).Count==1,"leave processing lease for restarted worker");
    }
}
