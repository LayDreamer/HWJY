using System.Text.Json;
using HWJY.Collector.Core;

namespace Nanda.Segments;

// Offline rehearsal contract. No grant, stock or payment operation is exposed.
public record Item(string Table, int Part, int Page, string Body);
public record Archive(Receipt Receipt, Item[] Items);
public record Rehearsal(Plan Plan, Archive History, Archive Final, string[] Proofs);
public record Finding(string Kind, string Table, string Id);
public record Balance(string Table, int Before, int Final, int Added, int Changed, int Missing);
public record Review(string Mode, string Boundary, string Full, string Final, string FinalDigest,
    Balance[] Counts, Finding[] Differences, Finding[] Exceptions, string[] PendingWinnerIds,
    string[] MissingProofs, string? StopReceipt, bool CanIssue = false);

public static class Handover
{
    public static IReadOnlyList<string> Required => [
        "InventoryApproved","OldWriterFrozen","NewEntryClosed","InFlightAssigned","FinalCutConfirmed",
        "SettlementConfirmed","OldEntryBlocked","SchedulesDisabled","SourceDisconnected",
        "OldCodeOnNewClient","FirstOrderWithoutLegacy","ReplaySafe","ThreeWayMatched","NewPlatformRestored"
    ];

    sealed record Row(string Table, string Key, string Hash, JsonElement V)
    {
        public string Get(string name) => V.TryGetProperty(name, out var v) ? v.ToString() : "";
    }

    static Dictionary<(string, string), Row> Verify(Plan plan, Archive archive)
    {
        var receipt = archive.Receipt;
        var parts = plan.Parts().ToArray();
        if (receipt.Rows != archive.Items.Length || receipt.Segments != parts.Length || receipt.Run <= 0 ||
           receipt.Rows > plan.Limits.Rows) throw new InvalidDataException("Archive");
        var groups = archive.Items.ToLookup(x => x.Part);
        Dictionary<(string, string), Row> rows = [];
        List<string> manifest = [];
        int pages = 0;
        foreach (var part in parts)
        {
            var data = groups[part.Number];
            long last = part.Low - 1;
            List<string> hashes = [];
            foreach (var page in data.GroupBy(x => x.Page).OrderBy(g => g.Key))
            {
                if (page.Key != hashes.Count + 1 || page.Count() > plan.Limits.Page) throw new InvalidDataException("Page");
                foreach (var item in page)
                {
                    using var doc = JsonDocument.Parse(item.Body);
                    var v = doc.RootElement.GetProperty("v");
                    var id = v.GetProperty("id").GetInt64();
                    if (item.Table != part.Table.Name || id <= last || id > part.High ||
                       part.Keys != null && !part.Keys.Contains(id)) throw new InvalidDataException("Range");
                    if (part.Table.Scope != "task" && v.GetProperty(part.Table.Scope).GetInt64() != plan.Company)
                        throw new InvalidDataException("Enterprise");
                    last = id;
                    var key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    rows.Add((item.Table, key), new(item.Table, key, Digests.Hash(item.Body), v.Clone()));
                }
                hashes.Add(new Batch(page.Select(x => x.Body).ToArray()).Digest);
                pages++;
            }
            manifest.Add(Journal.Stamp(part.Number, part.Table.Name, part.Low, part.High, data.Count(), hashes.Count, Digests.Combine(hashes)));
        }
        if (pages != receipt.Pages || rows.Count != receipt.Rows || Journal.Seal(plan.Fingerprint, receipt.Run, receipt.Prior, manifest) != receipt.Digest)
            throw new InvalidDataException("ArchiveDigest");
        return rows;
    }

    // Verify the sealed edition before returning a locator. Never return a payment or code payload.
    public static (long Run,string Digest,string Observation) Trace(Plan plan,Archive archive,string table,string key)
    {
        var verified=Verify(plan,archive);
        if(!verified.TryGetValue((table,key),out var row)) throw new InvalidDataException("MissingObservation");
        return (archive.Receipt.Run,archive.Receipt.Digest,row.Hash);
    }

    public static Review Evaluate(Rehearsal input)
    {
        var full = input.History.Receipt;
        var final = input.Final.Receipt;
        if (input.Proofs.Distinct(StringComparer.Ordinal).Count()!=input.Proofs.Length ||
            input.Proofs.Except(Required,StringComparer.Ordinal).Any()) throw new InvalidDataException("ProofSet");
        if (final.Prior != full.Run || full.Run == final.Run) throw new InvalidDataException("Lineage");
        var old = Verify(input.Plan, input.History);
        var now = Verify(input.Plan, input.Final);
        List<Finding> diff = [], issues = [];
        List<string> pending = [];
        foreach (var (k, r) in old)
            if (!now.TryGetValue(k, out var row))
            {
                diff.Add(new("MissingReview", r.Table, r.Key));
                issues.Add(diff[^1]);
            }
            else if (row.Hash != r.Hash) diff.Add(new("Changed", r.Table, r.Key));
        foreach (var (k, r) in now)
        {
            if (!old.ContainsKey(k)) diff.Add(new("New", r.Table, r.Key));
            foreach (string flag in new[] { "delete", "del_flag", "unpack" })
                if (r.Get(flag) is not ("" or "0")) issues.Add(new("FlagReview." + flag, r.Table, r.Key));
        }
        var byTable = now.Values.ToLookup(x => x.Table);
        var counts = Plan.Catalog().Select(t => new Balance(t.Name, old.Keys.Count(k => k.Item1 == t.Name), byTable[t.Name].Count(),
            diff.Count(x => x.Table == t.Name && x.Kind == "New"), diff.Count(x => x.Table == t.Name && x.Kind == "Changed"),
            diff.Count(x => x.Table == t.Name && x.Kind == "MissingReview"))).ToArray();
        void Check(bool ok, string type, Row row) { if (!ok) issues.Add(new(type, row.Table, row.Key)); }
        bool Has(string table, string key) => now.ContainsKey((table, key));
        var codes = byTable["CodeRelation"];
        var byCode = codes.ToLookup(x => x.Get("code"));
        var children = codes.ToLookup(x => x.Get("parent_id"));
        var awards = codes.ToLookup(x => x.Get("acode"));
        foreach (var c in codes)
        {
            Check(Has("PTask", c.Get("ptask_id")), "UnknownTask", c);
            var parent = c.Get("parent_id");
            if (parent is "" or "0") continue;
            Check(now.TryGetValue(("CodeRelation", parent), out var top) && top.Key != c.Key &&
                top.Get("ptask_id") == c.Get("ptask_id") && top.Get("parent_id") is "" or "0", "BrokenOrDeepParent", c);
        }
        foreach (var d in byTable["SheetDetail"])
        {
            var parents = byCode[d.Get("code")].ToArray();
            Check(d.Get("code") != "" && parents.Length == 1 && children[parents[0].Key].Any(), "CodeLink", d);
        }
        var winners = byTable["Winner"].ToLookup(x => x.Get("code"));
        var scans = byTable["SailsScanLog"].ToLookup(x => x.Get("code"));
        var exchanges = byTable["t_activity_exchange_record"].ToLookup(x => x.Get("winner_id"));
        var writeoffs = byTable["WriteOffDetail"].ToLookup(x => x.Get("winner_id"));
        var payments = byTable["wx_mch_pay_log"].ToLookup(x => x.Get("code"));
        var attempts = byTable["wx_mch_pay_log"].ToLookup(x => (x.Get("mch_id"), x.Get("trade_no")));
        foreach (var w in byTable["Winner"])
        {
            string code = w.Get("code");
            var events = scans[code].ToArray();
            Check(code != "" && awards[code].Count() == 1 && winners[code].Count() == 1, "CodeOwnership", w);
            Check(events.Length == 1 && Has("Sails", events[0].Get("awardSailsID")) && Has("Prize", w.Get("prize_id")), "ActivityPrize", w);
            // Neither status nor a source payment attempt is an authoritative settlement receipt.
            pending.Add(w.Key);
            if (new[] { payments[code].Any(), exchanges[w.Key].Any(), writeoffs[w.Key].Any() }.Count(x => x) > 1)
                issues.Add(new("CrossChannelReview", "Winner", w.Key));
            if (!payments[code].Any() && !exchanges[w.Key].Any() && !writeoffs[w.Key].Any())
                issues.Add(new("NoFulfilmentEvidence", "Winner", w.Key));
            if (payments[code].Count() > 1 || exchanges[w.Key].Count() > 1 || writeoffs[w.Key].Count() > 1)
                issues.Add(new("MultipleAttempts", "Winner", w.Key));
        }
        foreach (var pay in byTable["wx_mch_pay_log"])
            Check(pay.Get("trade_no") != "" && pay.Get("mch_id") != "" && attempts[(pay.Get("mch_id"), pay.Get("trade_no"))].Count() == 1 &&
                winners[pay.Get("code")].Count() == 1, "PaymentOwnership", pay);
        foreach (var d in byTable["WriteOffDetail"])
            Check(now.TryGetValue(("Winner", d.Get("winner_id")), out var w) &&
                now.TryGetValue(("WriteOffItem", d.Get("write_off_id")), out var h) &&
                h.Get("prize_id") == w.Get("prize_id") && Has("Point", h.Get("point_id")), "WriteOff", d);
        var items = byTable["t_activity_order_item"].ToLookup(x => (x.Get("code"), x.Get("prize_id")));
        foreach (var x in byTable["t_activity_exchange_record"])
        {
            var lines = items[(x.Get("code"), x.Get("prize_id"))].ToArray();
            Check(now.TryGetValue(("Winner", x.Get("winner_id")), out var w) && w.Get("code") == x.Get("code") &&
                w.Get("prize_id") == x.Get("prize_id") && lines.Length == 1 &&
                now.TryGetValue(("t_activity_order", lines[0].Get("order_id")), out var h) &&
                h.Get("shop_id") == x.Get("shop_id") && x.Get("shop_id") != "", "ExchangeOrder", x);
        }
        foreach (var line in byTable["t_activity_order_item"])
            Check(Has("t_activity_order", line.Get("order_id")) && winners[line.Get("code")].Count() == 1, "OrderItem", line);

        foreach (var c in codes.Where(x => x.Get("parent_id") is not ("" or "0")))
            Check(c.Get("acode") != "" && awards[c.Get("acode")].Count() == 1, "ChildCode", c);
        foreach (var s in byTable["SailsScanLog"])
            Check(Has("Sails", s.Get("awardSailsID")) && awards[s.Get("code")].Count() == 1, "ScanActivity", s);
        foreach (var h in byTable["t_activity_order"])
            Check(byTable["t_activity_order_item"].Any(x => x.Get("order_id") == h.Key), "MissingOrderLine", h);
        foreach (var h in byTable["WriteOffItem"])
            Check(byTable["WriteOffDetail"].Any(x => x.Get("write_off_id") == h.Key), "MissingWriteOffLine", h);
        var missing = Required.Except(input.Proofs).ToArray();
        string? stop = null;
        if (issues.Count == 0 && missing.Length == 0 && Has("Company", input.Plan.Company.ToString()) && old.Count > 0)
            stop = "SIM-" + Digests.Hash(JsonSerializer.Serialize(new { input.Plan.Boundary, full, final, Required, counts, pending }));
        return new("SyntheticOnly", input.Plan.Boundary, full.Run.ToString(), final.Run.ToString(), final.Digest,
            counts, diff.ToArray(), issues.ToArray(), pending.ToArray(), missing, stop);
    }
}
