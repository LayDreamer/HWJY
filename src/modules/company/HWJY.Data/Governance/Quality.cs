using System.Text.RegularExpressions;

namespace HWJY.Data;

internal static class Quality
{
    public static string Category(string? value, string company, IReadOnlySet<(string Company, string Id)>? catalog)
        => !int.TryParse(value, out int n) || n <= 0 ? "无有效分类" :
            catalog == null ? "分类待核" : catalog.Contains((company, value!)) ? "分类匹配" : "分类失配";

    public static Dictionary<long, string[]> Labels(List<Observation> rows, IReadOnlySet<(string Company, string Id)>? catalog = null)
    {
        var names = rows.GroupBy(x => x.Field("name") ?? "", StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Rates: g.Select(x => x.Field("pack_rate")).Distinct().Count()));
        return rows.ToDictionary(r => r.Id, r =>
        {
            List<string> labels = [];
            if (r.Fields.Contains("catgory_id")) labels.Add(Category(r.Field("catgory_id"), r.Field("company_id")!, catalog));
            var name = names[r.Field("name") ?? ""];
            if (name.Count > 1) labels.Add("名称重复");
            if (name.Rates > 1) labels.Add("同名包装比例不同");
            var capacity = r.Field("pure");
            if (capacity?.Contains('*') == true) labels.Add("复合包装");
            if (capacity != null && Regex.IsMatch(capacity, @"^\d+(\.\d+)?$")) labels.Add("容量缺少单位");
            if (r.Field("delete") == "1") labels.Add("来源标删");
            if (r.Field("is_checked") == "1") labels.Add("来源审核含义待核");
            return labels.ToArray();
        });
    }
    public static List<Finding> Inspect(Publication pub)
    {
        var rows = pub.Rows("Product");
        var flags = Labels(rows);
        // Common informational flags stay on the row. One actionable ticket, not a ticket per flag.
        return rows.Select(row => new Finding(row, "ProductReview", string.Join("、", flags[row.Id]
            .Where(label => label is "复合包装" or "容量缺少单位" or "来源标删" or "分类失配"))))
            .Where(f => f.Details.Length != 0).ToList();
    }
}
