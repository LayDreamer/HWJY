using System.Globalization;
using FluentValidation;
using HWJY.Data.Contracts;

namespace HWJY.Data.UnitReview;

internal sealed class ReviewFault(string code) : Exception(code);
internal sealed class ReviewValidator : AbstractValidator<ReviewCommand>
{
    public ReviewValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
        RuleFor(x => x.Id).NotEmpty().Matches(@"\A[1-9][0-9]{0,18}\z");
        RuleFor(x => x.EvidenceRef).Matches(@"\ATEST-[A-Z0-9][A-Z0-9-]{2,42}\z");
        RuleFor(x => x.Factor).Matches(@"\A[1-9][0-9]{0,3}\z");
        RuleFor(x => x.Decision).MaximumLength(12);
    }
}

// Original values live in the immutable source snapshot. Only the result pointer changes.
internal sealed record ReviewState(int Version, string Status, UnitResult Result,
    long? Maker = null, string? ProposalRef = null, string? ProposedFactor = null, bool Disposal = false,
    string? AdoptionRef = null, string? Adoption = null)
{
    internal static ReviewState Initial(UnitFact fact)
    {
        var result = UnitEngine.Evaluate(fact);
        return new(1, result.StandardQuantity.HasValue ? "Awaiting" : "Pending", result);
    }

    internal ReviewState Advance(UnitFact fact, string action, ReviewCommand input, long actor)
    {
        if (input.ExpectedVersion != Version) throw new ReviewFault("Stale");
        var next = checked(Version + 1);
        var evidence = input.EvidenceRef;
        bool noOptions = input.Decision == null && input.Factor == null && evidence == null;
        switch (action, Status)
        {
            case ("propose", "Pending") when evidence != null:
                bool dispose = input.Decision == "dispose";
                if (dispose ? input.Factor != null :
                    !Result.CanSupplement || input.Factor == null || input.Decision is not (null or "convert"))
                    throw new ReviewFault("Input");
                return new(next, "Submitted", Result, actor, evidence, input.Factor, dispose);
            case ("review", "Submitted") when evidence != null && input.Factor == null:
                if (Maker == actor || Maker == null) throw new ReviewFault("Self");
                return input.Decision switch
                {
                    "approve" => this with { Version = next, Status = "Reviewed" },
                    "reject" => new(next, "Pending", Result),
                    _ => throw new ReviewFault("Input")
                };
            case ("queue", "Reviewed") when noOptions:
                return this with { Version = next, Status = "Queued" };
            case ("replay", "Queued") when noOptions:
                var result = Result;
                if (!Disposal)
                {
                    var rule = UnitEngine.Supplement(fact, decimal.Parse(ProposedFactor!, CultureInfo.InvariantCulture),
                        $"TRIAL-{fact.SourceVersion}-{fact.SourceKey}-{next}", ProposalRef!);
                    result = UnitEngine.Evaluate(fact, rule);
                    if (result.StandardQuantity == null) throw new ReviewFault("Conflict");
                }
                return this with { Version = next, Status = "Awaiting", Result = result };
            case ("adopt", "Awaiting") when evidence != null && input.Factor == null:
                if (input.Decision != (Disposal ? "dispose" : "simulate") ||
                    Disposal == Result.StandardQuantity.HasValue) throw new ReviewFault("Input");
                return this with { Version = next, Status = "Closed", AdoptionRef = evidence, Adoption = input.Decision };
            default:
                throw new ReviewFault("Stale");
        }
    }

    internal static string? Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);
    internal static string? Stamp(DateTimeOffset? time) => time?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
    internal ReviewRow View(long id, UnitFact f, long actor)
    {
        var r = Result;
        return new(id.ToString(), f.SubjectId, f.OrgId, f.SourceInstance, f.Company, f.SourceKey, f.ProductCode,
            f.ProductName, f.Spec, f.BatchId, Stamp(f.OccurredAt), Stamp(f.ObservedAt)!, Number(f.Quantity), f.Unit,
            f.DocumentType, f.EvidenceRef, f.SourceVersion, f.ProductKey, f.OriginalLine, r.ProductId, r.MappingVersion,
            r.UnitRuleVersion, Number(r.StandardQuantity), r.StandardUnit, r.Reason, Number(r.Rule?.Factor),
            Stamp(r.Rule?.ValidFrom), Stamp(r.Rule?.ValidUntil), r.Rule?.Basis, Status, Version, Status == "Pending" && r.CanSupplement,
            ProposalRef, ProposedFactor, Disposal, Maker == actor, AdoptionRef, Adoption);
    }
}
