using HWJY.Collector.Core;

namespace HWJY.Collector.Local;

// Synthetic authorizations keyed by the exact instance, company and object. No operator SQL.
public sealed class LocalRoster : IReadRoster
{
    private static readonly Dictionary<string,long[]> Keys = new()
    {
        ["User"]=[1], ["wx_mch_pay_log"]=[3100000001,3100000002,3100000003,3100000004],
        ["t_activity_user"]=[1,2], ["t_activity_channel"]=[1], ["t_activity_region"]=[1],
        ["t_activity_writeoff_channel"]=[1,2], ["t_activity_exchange_record"]=[1,2],
        ["t_activity_order"]=[1,2], ["t_activity_order_item"]=[1,2,3]
    };
    public bool PhysicalScope(SourceProfile source) => source.Database=="hwjy_nd_sandbox";
    public long[] Allowed(SourceProfile source,ObjectProfile table)
    {
        if (!LocalTarget.Profiles().Any(p=>p.Instance==source.Instance && p.Company==source.Company &&
            p.Database==source.Database && p.Alias==source.Alias &&
            p.Objects.Any(t=>t.Id==table.Id && t.Name==table.Name && t.Scope==table.Scope))
            || !Keys.TryGetValue(table.Name,out var ids)) throw new InvalidDataException("G1.Scope");
        return ids;
    }
}
