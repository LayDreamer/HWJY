using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

internal sealed record CaseIdentity(long Id, string CodeId, string Item, string Instance,
    string OriginalStatus, string Reason, DateTimeOffset OccurredAt);

internal sealed record CaseStep(long ActorId, CaseEntry Entry);

internal static class CaseFlow
{
    internal static readonly string[] States =
        ["PendingEvidence", "Investigating", "Reviewing", "AwaitingAdoption", "PendingRecheck", "Closed"];

    internal static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    internal static string Stamp(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    internal static string BusinessKey(string item, string code, string? fingerprint = null)
    {
        if (!string.IsNullOrEmpty(item)) return Hash(new { Item = item });
        if (!string.IsNullOrEmpty(code)) return Hash(new { Code = code });
        if (!string.IsNullOrWhiteSpace(fingerprint)) return Hash(new { Fingerprint = fingerprint });
        throw new TraceFault("CT.Probe", "缺少受控标识，请重新识别");
    }

    internal static long Number(string? value, string field)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            id <= 0 || id.ToString(CultureInfo.InvariantCulture) != value)
            throw new TraceFault("CT.Input", $"{field}必须是有效正整数");
        return id;
    }

    internal static void Validate(CaseCommand input)
    {
        if (input.Action == "open")
        {
            if (string.IsNullOrWhiteSpace(input.ProbeId) || input.ProbeId.Length > 1024 ||
                !string.IsNullOrEmpty(input.CaseId) || !string.IsNullOrEmpty(input.ExpectedVersion))
                throw new TraceFault("CT.Probe", "请从当前识别结果发起核查");
        }
        else
        {
            Number(input.CaseId, "工单编号");
            Number(input.ExpectedVersion, "工单版本");
            if (!string.IsNullOrEmpty(input.ProbeId)) throw new TraceFault("CT.Input", "原单操作不得更换识别凭据");
        }

        if (input.Action == "submit" ? input.Decision is not ("Propose" or "Restrict") : !string.IsNullOrEmpty(input.Decision))
            throw new TraceFault("CT.Decision", "仅核查提交可选择建议修正或维持限制");

        // Only isolated reference identifiers. No inline text, URLs, uploaded content or original codes.
        bool evidenceOk = input.Action switch
        {
            "supplement" or "appeal" => input.EvidenceRef is { Length: <= 21 } evidence &&
                Regex.IsMatch(evidence, @"\ATEST-REF-[A-Z0-9]{2,12}\z", RegexOptions.CultureInvariant),
            "adopt" => input.EvidenceRef == "TEST-ADOPT-01",
            "correct" => input.EvidenceRef == "TEST-CORRECT-01",
            "open" or "submit" or "return" or "review" or "recheck" => string.IsNullOrEmpty(input.EvidenceRef),
            _ => throw new TraceFault("CT.Action", "不支持的工单操作")
        };
        if (!evidenceOk) throw new TraceFault("CT.Evidence", "凭证引用无效，请核对当前操作需要的样本凭证");
    }

    internal static bool Independent(IEnumerable<CaseStep> history, string appealId, long user) =>
        !history.Any(x => x.ActorId == user && x.Entry.AppealId == appealId &&
                          x.Entry.Action is "open" or "supplement" or "submit" or "appeal");

    internal static string[] Actions(CaseEntry entry, bool independent) => entry.State switch
    {
        "PendingEvidence" => ["supplement"],
        "Investigating" => ["supplement", "submit"],
        "Reviewing" when independent => ["return", "review"],
        "AwaitingAdoption" when independent => ["adopt", "return"],
        "AwaitingAdoption" => ["adopt"],
        "PendingRecheck" => ["recheck"],
        "Closed" when entry.Conclusion == "Propose" && entry.RecheckStatus == "Passed"
                   && entry.CorrectionStatus != "Corrected" => ["appeal", "correct"],
        "Closed" => ["appeal"],
        _ => []
    };

    internal static CaseEntry Open(TraceResult probe, DateTimeOffset now) =>
        new("1", "open", "", Stamp(now), probe.EvidenceRef, "", "", "PendingEvidence", "",
            probe.MappingVersion, probe.ProductId, probe.RelationVersion, "Unchanged", "NotStarted", "Unchanged",
            Guid.NewGuid().ToString("D"));

    // A repeated receipt may refer to an earlier version. Reconstruct that exact prefix, never the current head.
    internal static CaseEntry Next(CaseIdentity item, List<CaseStep> history, long user, CaseCommand command,
        DateTimeOffset now, Func<string, DateTimeOffset, TraceResult> adopted)
    {
        var prior = history[^1].Entry;
        if (command.Action is "supplement" or "appeal")
        {
            var seen = history.FirstOrDefault(x => x.Entry.EvidenceRef == command.EvidenceRef);
            if (seen != null)
            {
                if (seen.ActorId == user && seen.Entry.Action == command.Action) return seen.Entry;
                throw new TraceFault("CT.Duplicate", "请提供原单尚未使用过的新证据");
            }
        }
        if (prior.Version != command.ExpectedVersion)
            throw new TraceFault("CT.Stale", "原单版本已变化，请刷新核对");
        bool independent = Independent(history, prior.AppealId, user);
        if (command.Action is "review" or "return" && !independent)
            throw new TraceFault("CT.SelfReview", "本轮提报、补证和核查人员不能参与独立复核");
        if (!Actions(prior, independent).Contains(command.Action))
            throw new TraceFault("CT.State", "当前工单状态不支持此操作，请刷新核对");

        var next = prior with
        {
            Version = (history.Count + 1).ToString(CultureInfo.InvariantCulture), Action = command.Action, At = Stamp(now),
            ReceiptId = Guid.NewGuid().ToString("D"), EvidenceRef = command.EvidenceRef ?? ""
        };
        switch (command.Action)
        {
            case "supplement":
                return next with { State = "Investigating", Decision = "" };
            case "submit":
                return next with { State = "Reviewing", Decision = command.Decision! };
            case "return":
                return next with { State = "PendingEvidence", Decision = "" };
            case "review":
                return prior.Decision == "Restrict"
                    ? next with
                    {
                        State = "Closed", Conclusion = "Restrict", RecheckStatus = "NotStarted",
                        MappingStatus = history.Any(x => x.Entry.Action == "adopt") ? "Adopted" : "Unchanged"
                    }
                    : next with { State = "AwaitingAdoption", Conclusion = "Propose", MappingStatus = "Proposed", RecheckStatus = "NotStarted" };
            case "adopt":
                // This candidate has just one independently confirmed sample correction per organization.
                // Never treat a client-supplied receipt or unconfirmed upstream mapping as applied.
                if (item.OriginalStatus != "MissingMapping" || history.Any(x => x.Entry.Action == "adopt"))
                    throw new TraceFault("CT.Pending", "上游尚无新的采用回执，原限制继续生效");
                var mapping = adopted(item.CodeId, item.OccurredAt);
                if (!Matches(item, mapping) || mapping.MappingVersion != "M2" || mapping.EvidenceRef != "TEST-REF-ADOPT"
                    || mapping.MappingVersion == prior.MappingVersion)
                    throw new TraceFault("CT.Pending", "上游尚未确认采用此修正，原限制继续生效");
                return next with
                {
                    State = "PendingRecheck", ProductId = mapping.ProductId, MappingVersion = mapping.MappingVersion,
                    RelationVersion = mapping.RelationVersion, MappingStatus = "Adopted", RecheckStatus = "Pending"
                };
            case "recheck":
                var fact = adopted(item.CodeId, item.OccurredAt);
                bool passed = Matches(item, fact) && fact.MappingVersion == prior.MappingVersion &&
                              fact.ProductId == prior.ProductId && fact.RelationVersion == prior.RelationVersion;
                return next with
                {
                    State = passed ? "Closed" : "PendingRecheck", RecheckStatus = passed ? "Passed" : "Failed",
                    EvidenceRef = passed ? fact.EvidenceRef : ""
                };
            case "correct":
                // Never apply a sample receipt to a different business, failed recheck or superseded mapping.
                var confirmed = adopted(item.CodeId, item.OccurredAt);
                if (item.OriginalStatus != "MissingMapping" || !Matches(item, confirmed) ||
                    confirmed.MappingVersion != prior.MappingVersion || confirmed.ProductId != prior.ProductId ||
                    confirmed.RelationVersion != prior.RelationVersion || confirmed.EvidenceRef != "TEST-REF-ADOPT")
                    throw new TraceFault("CT.Pending", "缺少对应业务的已确认更正回执");
                return next with { CorrectionStatus = "Corrected" };
            case "appeal":
                return next with { State = "Investigating", Decision = "", AppealId = $"A-{item.Id}-{next.Version}" };
            default: throw new TraceFault("CT.Action", "不支持的工单操作");
        }
    }

    private static bool Matches(CaseIdentity item, TraceResult fact) =>
        fact.Status == "Identified" && !string.IsNullOrWhiteSpace(fact.ProductId) &&
        fact.CodeId == item.CodeId && fact.PhysicalItemId == item.Item && fact.SourceInstance == item.Instance &&
        !string.IsNullOrWhiteSpace(fact.RelationVersion) && !string.IsNullOrWhiteSpace(fact.EvidenceRef);

    internal static CaseRow Row(CaseIdentity identity, CaseEntry entry, bool independent) =>
        new(identity.Id.ToString(CultureInfo.InvariantCulture), entry.Version, identity.CodeId, identity.Item, identity.Instance,
            identity.OriginalStatus, identity.Reason, Stamp(identity.OccurredAt), entry.State, entry.Decision,
            entry.Conclusion, entry.MappingStatus, entry.RecheckStatus, entry.CorrectionStatus, entry.AppealId, entry.At,
            Actions(entry, independent));

    internal static CaseDetail Detail(CaseIdentity identity, List<CaseStep> history, long user)
    {
        var last = history[^1].Entry;
        Dictionary<long, string> labels = [];
        var entries = history.ConvertAll(x =>
        {
            if (!labels.TryGetValue(x.ActorId, out var label))
                labels.Add(x.ActorId, label = $"经办人 {labels.Count + 1:00}");
            return x.Entry with { ActorLabel = label };
        });
        return new(Row(identity, last, Independent(history, last.AppealId, user)), entries, last.ReceiptId);
    }
}
