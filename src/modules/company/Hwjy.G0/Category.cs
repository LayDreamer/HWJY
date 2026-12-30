using FluentValidation;
using FreeSql.DataAnnotations;
using ZhonTai.Admin.Core.Entities;

namespace Hwjy.G0;

[Table(Name = "pub_g0_category")]
[Index("ux_g0_category", "SubjectId,OrgId,Code", true)]
public class Category : EntityBase
{
    public long SubjectId { get; set; }
    public long OrgId { get; set; }
    [Column(StringLength = 32)] public string Code { get; set; } = "";
    [Column(StringLength = 60)] public string Name { get; set; } = "";
    public bool Enabled { get; set; }
    public int Revision { get; set; }
}

[Table(Name = "pub_g0_command")]
public class CategoryCommand
{
    [Column(IsPrimary = true)] public string RequestId { get; set; } = "";
    public string Digest { get; set; } = "";
    public long CategoryId { get; set; }
}

public record CategoryRow(string Id, string Code, string Name, bool Enabled, int Revision);
public record CategoryPage(long Total, List<CategoryRow> Items);
public class CategoryEdit
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
public class CategoryEditValidator : AbstractValidator<CategoryEdit>
{
    public CategoryEditValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches(@"\A[A-Z0-9_-]{1,32}\z").WithMessage("编码仅支持大写字母、数字、下划线和短横线");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
    }
}
