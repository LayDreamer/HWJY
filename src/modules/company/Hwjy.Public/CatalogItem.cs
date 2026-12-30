using FluentValidation;
using FreeSql.DataAnnotations;
using Hwjy.Public.Contracts;
using ZhonTai.Admin.Core.Entities;

namespace Hwjy.Public;

// Local organization assortment only. No source identities or global mapping writes.
[Table(Name = "pub_catalog_item")]
public class CatalogItem : EntityBase
{
    public long SubjectId { get; set; }
    public long OrgId { get; set; }
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Spec { get; set; } = "";
    public long? UnitId { get; set; }
    public bool Enabled { get; set; }
    public int Revision { get; set; }
}

// One immutable receipt per accepted command. No request bodies or credentials.
[Table(Name = "pub_catalog_audit")]
public class CatalogAudit
{
    [Column(IsPrimary = true)] public string RequestId { get; set; } = "";
    public string Digest { get; set; } = "";
    public long SubjectId { get; set; }
    public long OrgId { get; set; }
    public long ActorId { get; set; }
    public long ItemId { get; set; }
    public string Kind { get; set; } = "";
    public string Operation { get; set; } = "";
    public int Revision { get; set; }
    public DateTime OccurredUtc { get; set; }
}

public class CatalogEditValidator : AbstractValidator<CatalogEdit>
{
    public CatalogEditValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches(@"\A[A-Z0-9_-]{1,32}\z");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60).Must(Printable);
        RuleFor(x => x.Spec).NotNull().MaximumLength(60).Must(Printable);
    }

    private static bool Printable(string? value) => value != null && !value.Any(char.IsControl);
}
