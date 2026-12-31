using System;
using HWJY.Collector.Core;
using MySqlConnector;

// The web process can only access the isolated projection/receipt database.
// Never supply credentials to a source database, collector or scheduler here.
internal sealed class TrialFeedRuntime : ICollectionRuntime
{
    private readonly Guid uuid;
    private readonly string connection;
    public TrialFeedRuntime()
    {
        string Read(string key)=>Environment.GetEnvironmentVariable("HWJY_I02_"+key);
        if(!Guid.TryParse(Read("UUID"),out uuid) || uuid==Guid.Empty ||
           !uint.TryParse(Read("PORT"),out var port) || port is <46000 or >47000 ||
           string.IsNullOrWhiteSpace(Read("DB"))) throw Deny();
        foreach(var name in new[]{"HWJY_A05_UUID","HWJY_LINK_UUID","HWJY_LINK2_UUID"})
            if(Guid.TryParse(Environment.GetEnvironmentVariable(name),out var other) && other==uuid) throw Deny();
        connection=new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=port,Database="collect02_main",
            UserID="i02_feed",Password=Read("DB"),SslMode=MySqlSslMode.Required,ConnectionTimeout=3}.ConnectionString;
        using var c=new MySqlConnection(connection);
        c.Open();
        Verify(c,Settings.Main,"g1_govern");
    }
    static InvalidOperationException Deny()=>new("I02.FeedScope");
    public RuntimeSettings Settings {get;}=new(0,0,0,"collect02_main","","",[],new());
    public int ApiPort=>0;
    public bool Local=>true;
    public bool Extended=>false;
    public string TargetPrefix=>"collect02";
    public string Connection(string db,string account)=>db==Settings.Main && account=="g1_govern"?connection:throw Deny();
    public void Verify(MySqlConnection c,string db,string account,MySqlTransaction tx=null)
    {
        _=Connection(db,account);
        using var cmd=new MySqlCommand("SELECT @@server_uuid=@id AND DATABASE()='collect02_main' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='i02_feed'",c,tx);
        cmd.Parameters.AddWithValue("@id",uuid.ToString());
        if(Convert.ToInt32(cmd.ExecuteScalar())!=1) throw Deny();
    }
    public IReadRoster Roster=>throw Deny();
    public Guid Server(SourceProfile p)=>throw Deny();
    public string Family(SourceProfile p)=>throw Deny();
    public string Group(SourceProfile p)=>throw Deny();
    public void Probe(string phase)=>throw Deny();
    public SourceProfile Source(string alias)=>throw Deny();
    public SourceProfile Legacy(SourceProfile profile,string hash)=>throw Deny();
    public MySqlConnection Reader(SourceProfile source)=>throw Deny();
    public MySqlConnection Agent(SourceProfile source)=>throw Deny();
    public MySqlConnection Open(string db,string account)=>throw Deny();
}
