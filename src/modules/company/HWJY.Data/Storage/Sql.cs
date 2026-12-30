using HWJY.Collector.Core;
using System.Data;
using FreeSql;
using HWJY.Collector.Local;
using MySqlConnector;

namespace HWJY.Data;

internal sealed class Sql(MySqlConnection db, MySqlTransaction? transaction = null) : IDisposable
{
    private MySqlCommand Command(string text, object?[] values)
    {
        var command = new MySqlCommand(text, db, transaction);
        for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return command;
    }
    public List<T> Read<T>(string text, Func<MySqlDataReader, T> map, params object?[] values)
    {
        using var command = Command(text, values);
        using var reader = command.ExecuteReader();
        List<T> results = [];
        while (reader.Read()) results.Add(map(reader));
        return results;
    }
    public IEnumerable<T> Stream<T>(string text, Func<MySqlDataReader,T> map, params object?[] values)
    {
        using var command=Command(text,values);
        using var reader=command.ExecuteReader(System.Data.CommandBehavior.SequentialAccess);
        while(reader.Read()) yield return map(reader);
    }
    public int Write(string text, params object?[] values)
    {
        using var command = Command(text, values);
        return command.ExecuteNonQuery();
    }
    public long Number(string text, params object?[] values)
    {
        using var command = Command(text, values);
        return Convert.ToInt64(command.ExecuteScalar());
    }
    // A pooled session can outlive Dispose. Release before returning it.
    internal IDisposable Lock(string key)
    {
        if(Number("SELECT GET_LOCK(@p0,0)",key)!=1) throw new InvalidOperationException("G1.Busy");
        return new NamedLock(this,key);
    }
    private sealed class NamedLock(Sql owner,string key) : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if(Interlocked.Exchange(ref released,1)!=0) return;
            try {owner.Number("SELECT COALESCE(RELEASE_LOCK(@p0),0)",key);}
            catch(MySqlException) {MySqlConnection.ClearPool(owner.Connection);}
            catch(InvalidOperationException) {MySqlConnection.ClearPool(owner.Connection);}
        }
    }
    private MySqlConnection Connection=>db;
    public void Dispose() { if (transaction == null) db.Dispose(); }
    public static string? Optional(MySqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
    public static string? Utc(MySqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i).ToString("yyyy-MM-dd HH:mm:ss.ffffff");
}

public sealed class LocalData(ICollectionRuntime target) : IDisposable
{
    internal bool Managed(string alias) => Extended && Settings.Sources.Any(p=>p.Alias==alias && p.Objects.All(o=>o.Columns!=null));
    internal ICollectionRuntime Runtime=>target;
    internal bool Extended => target.Extended;
    internal readonly RuntimeSettings Settings = target.Settings;
    private readonly Lazy<IFreeSql> writer = new(() => new FreeSqlBuilder()
        .UseConnectionString(DataType.MySql, target.Connection(target.Settings.Main, "g1_govern"))
        .UseAutoSyncStructure(false).Build());
    internal Sql Ods(bool work = false) => new(target.Open(Settings.Ods, work ? "g1_work" : "g1_ods_query"));
    internal Sql Main() => new(target.Open(Settings.Main, "g1_query"));

    internal T Transact<T>(Func<Sql, T> action)
    {
        using var uow = writer.Value.CreateUnitOfWork();
        uow.IsolationLevel = IsolationLevel.ReadCommitted;
        var tx = (MySqlTransaction)uow.GetOrBeginTransaction();
        try
        {
            var sql = new Sql(tx.Connection!, tx);
            target.Verify(tx.Connection!, Settings.Main, "g1_govern", tx);
            var result = action(sql);
            uow.Commit();
            return result;
        }
        catch { uow.Rollback(); throw; }
    }
    public void Dispose() { if (writer.IsValueCreated) writer.Value.Dispose(); }
}
