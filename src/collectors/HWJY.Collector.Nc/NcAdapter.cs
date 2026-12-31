using HWJY.Collector.Offline;

namespace HWJY.Collector.Nc;

public sealed class NcAdapter() : Adapter("Nc",Finance.Header,Finance.Line)
{
    public override void Check(Row[] rows,Plan plan,Review review) => Finance.Check(rows,plan,review);
}
