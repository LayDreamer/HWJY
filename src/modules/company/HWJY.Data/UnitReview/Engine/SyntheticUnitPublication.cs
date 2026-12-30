using HWJY.Data.Contracts;
using System.Globalization;

namespace HWJY.Data.UnitReview;

// Fixed, fictional evidence for the opt-in development lab. No current-time fallback,
// source access, guessed packing relationships or reconstructed R4 rows.
internal static class SyntheticUnitPublication
{
    internal const string SecondCompany = "SYN-CO-02";
    private const string FirstCompany = "SYN-CO-01";
    private const string Source = "SYN-A";
    private const string Name = "样例酒";
    private const string Spec = "500 mL";
    private const string Code = "00017";
    private const string Key = "GOODS-17";
    private const string OtherKey = "GOODS-18";

    internal static UnitPublication Build(string subject, string org, bool second)
    {
        string company = second ? SecondCompany : FirstCompany;
        string id = second ? "42001" : "41001";
        string alternate = second ? "42002" : "41002";
        DateTimeOffset start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var boundary = start.AddMonths(6);
        var end = start.AddYears(1);
        var oldAt = start.AddMonths(4);
        var newAt = boundary.AddMonths(1);
        var seen = start.AddMonths(10);

        UnitFact Line(string number, DateTimeOffset? at, string batch = "OLD-01", decimal quantity = 2m) =>
            new(subject, org, Source, company, "LINE-" + number, Code, Name, Spec, batch,
                at, seen, quantity, "箱", "Sale", "TEST-REF-" + number, "SYN-PUB-01", Key);

        UnitFact[] facts =
        [
            Line("01", oldAt),
            Line("02", newAt, "NEW-01"),
            Line("03", newAt, "GAP-01"),
            Line("04", oldAt) with { ProductCode = "00018", ProductKey = OtherKey, Spec = "250 mL" },
            Line("05", oldAt.AddDays(1), quantity: -2m) with { DocumentType = "Reversal", OriginalLine = "LINE-01" },
            Line("06", newAt.AddDays(1), "NEW-01", -1m) with { DocumentType = "Return", OriginalLine = "LINE-02" },
            Line("07", null),
            Line("08", oldAt) with { Spec = null },
            Line("09", oldAt) with { Unit = null },
            Line("10", oldAt, quantity: 0m),
            Line("11", oldAt, quantity: -1m),
            Line("12", oldAt) with { ProductKey = "GOODS-AMB" },
            Line("13", oldAt, "OVERLAP-01"),
            Line("14", oldAt, quantity: 0.0001m),
            // Same line key and product code, but the second instance has no effective mapping.
            Line("01", oldAt) with { SourceInstance = "SYN-B", EvidenceRef = "TEST-REF-B01" }
        ];

        UnitMapping Map(string key, string target, string revision, string code = Code, string spec = Spec) =>
            new(subject, org, Source, company, code, Name, spec,
                new MappingRow("product", key, target, revision, Stamp(start), Stamp(end),
                    "SYN-REVIEW", "SYN-MAP-" + revision, "1", "SYN-OBS-" + revision));

        UnitMapping[] mappings =
        [
            Map(Key, id, "101"),
            Map(OtherKey, alternate, "102", "00018", "250 mL"),
            Map("GOODS-AMB", id, "103"),
            Map("GOODS-AMB", alternate, "104")
        ];

        UnitRule Rule(string batch, decimal factor, DateTimeOffset from, DateTimeOffset until, string version) =>
            new(subject, org, id, batch, Spec, "箱", "瓶", factor, from, until, version, "SYN-BASIS-" + version, true);

        UnitRule[] rules =
        [
            Rule("OLD-01", 6m, start, boundary, "SYN-U01"),
            Rule("NEW-01", 12m, boundary, end, "SYN-U02"),
            Rule("OVERLAP-01", 6m, start, boundary, "SYN-U03"),
            Rule("OVERLAP-01", 12m, oldAt, end, "SYN-U04")
        ];
        if (!second && Environment.GetEnvironmentVariable("HWJY_I01") == "A04" &&
            Environment.GetEnvironmentVariable("HWJY_I01_SAMPLE") == "split-v1")
        {
            // A dedicated publication, imported once on a separate test instance.
            // The old synthetic six-pack rule remains expired. Only LINE-61 has a new local rule.
            var cutoff = new DateTimeOffset(2026, 10, 31, 15, 59, 59, TimeSpan.Zero);
            UnitFact Joint(string number, string batch) => Line(number, cutoff, batch, 2.0000m) with
            {
                EvidenceRef = "TEST-REF-01", SourceVersion = "I01-PUB-01"
            };
            facts = [.. facts, Joint("61", "OLD-01"), Joint("62", "NEW-01"),
                Joint("63", "NO-RULE"), Joint("64", "OLD-01")];
            rules = [.. rules, Rule("OLD-01", 6m, start.AddMonths(9), start.AddMonths(10), "A04-OLD-6") with
            {
                SourceInstance = Source, SourceKey = "LINE-61"
            }];
        }
        return new(facts, mappings, rules);
    }

    private static string Stamp(DateTimeOffset at) =>
        at.UtcDateTime.ToString(UnitEngine.MappingTimeFormat, CultureInfo.InvariantCulture);
}
