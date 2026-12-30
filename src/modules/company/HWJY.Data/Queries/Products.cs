using HWJY.Data.Contracts;

namespace HWJY.Data;

internal sealed partial class Queries(LocalData data, Actor actor) : IProductTrace
{
    private readonly PublishedReader reader = new(data);

    private Sql Authorized(string action, params string[] sources)
    {
        var db = data.Main();
        try { actor.Require(db, data.Settings.Org, action, sources); return db; }
        catch { db.Dispose(); throw; }
    }
    private static Page<T> Slice<T>(List<T> rows, int page, int size)
    {
        Guard.Page(page, size);
        return new(rows.Count, rows.Skip((page - 1) * size).Take(size).ToList());
    }

    private long ObjectId(string source) => data.Settings.Sources.Single(p => p.Alias == source).Objects.Single(o => o.Name == "Product").Id;
    private string Instance(string source) => data.Settings.Sources.Single(p => p.Alias == source).Instance;

    private List<MappingRow> Mappings(Sql main, string source, string? productId = null, long? asOfRound = null)
    {
        using var ods = asOfRound == null ? null : data.Ods();
        var revision = ods?.Number("SELECT mapping_version FROM int_run WHERE id=@p0 AND state='Published'", asOfRound);
        return main.Read("""
            SELECT m.source_key,m.product_id,m.mapping_version,m.valid_from,m.valid_to,m.approved_by,m.evidence_ref,
              m.scope_version_id,m.observation_id FROM mdm_product_mapping m JOIN mdm_product p ON p.id=m.product_id
            WHERE m.source_object_id=@p0 AND p.org_id=@p1 AND p.subject_id=@p2 AND (@p3 IS NULL OR p.id=@p3)
              AND (@p4 IS NULL OR (m.mapping_version<=@p4 AND (m.valid_to IS NULL OR m.valid_to >
                  (SELECT effective_at FROM mdm_mapping_revision WHERE id=@p4))))
            ORDER BY m.mapping_version DESC
            """, r => new MappingRow(source, r.GetString(0), r.GetInt64(1).ToString(), r.GetInt64(2).ToString(), Sql.Utc(r, 3)!, Sql.Utc(r, 4),
                r.GetInt64(5).ToString(), r.GetString(6), r.GetInt64(7).ToString(), r.GetInt64(8).ToString()),
                ObjectId(source), actor.Org, actor.Subject, Guard.OptionalId(productId), revision);
    }

    private List<ProductRow> ProductRows(Sql main, string source, long? round)
    {
        var pub = reader.Current(source, round);
        if (pub == null) return [];
        var rows = pub.Rows("Product");
        var quality = Quality.Labels(rows);
        var maps = Mappings(main, source, asOfRound: round).Where(m => round != null || m.Until == null).ToDictionary(m => m.SourceKey);
        var omitted = data.Settings.UnsampledProductFields.GetValueOrDefault(source) ?? [];
        return rows.Select(r =>
        {
            var mapped = maps.GetValueOrDefault(r.Key)?.UnifiedId;
            string[] labels = mapped == null ? [.. quality[r.Id], "未确认映射"] : quality[r.Id];
            return new ProductRow(source, Instance(source), r.ObjectId.ToString(), r.SourceId, r.Key, r.Version.ToString(), r.Origin.ToString(),
                r.Id.ToString(), r.Field("company_id")!, r.Field("pcode"), r.Field("name"), r.Field("catgory_id"), r.Field("spec"),
                r.Field("pack_level"), r.Field("pack_rate"), r.Field("pure"), r.Field("delete"), r.Field("is_checked"), r.Field("time"),
                r.ObservedAt, mapped, labels, omitted.Except(r.Fields).ToArray());
        }).ToList();
    }

    public Page<ProductRow> Products(string source, string? keyword, string? category, bool? mapped, string? round, int page, int size)
    {
        Guard.Page(page, size); Guard.Text(keyword, 100); Guard.Text(category, 32);
        using var main = Authorized("products", source);
        var asOf=Guard.OptionalId(round);
        if(Indexed(main,source,asOf) is { } index) return IndexedProducts(main,source,index.Round,asOf,keyword,category,mapped,page,size);
        var rows = ProductRows(main, source, asOf).Where(p =>
            (string.IsNullOrEmpty(keyword) || p.Name?.Contains(keyword, StringComparison.Ordinal) == true ||
                p.Code?.Contains(keyword, StringComparison.Ordinal) == true || p.SourceId == keyword) &&
            (string.IsNullOrEmpty(category) || category == p.Category) && (!mapped.HasValue || mapped.Value == (p.UnifiedId != null))).ToList();
        return Slice(rows, page, size);
    }
    public ProductDetails Product(string source, string id, string? round)
    {
        using var main = Authorized("product", source);
        var row = ProductRows(main, source, Guard.OptionalId(round)).SingleOrDefault(p => p.SourceId == id) ?? throw new InvalidOperationException("G1.Missing");
        var history = Mappings(main, source).Where(m => m.SourceKey == row.SourceKey).ToList();
        actor.Require(main, data.Settings.Org, "issues", source);
        return new(row, history, FindIssues(main, source, null, Guard.Id(row.Version), Guard.Id(row.Observation)));
    }

    private List<UnifiedRow> Goods(Sql main, string? id = null)
    {
        string revision = Projector.Revision(main).ToString();
        return main.Read("""
            SELECT p.id,p.product_code,p.product_name,c.Name,u.Name,p.status,
              (SELECT COUNT(*) FROM mdm_product_mapping m WHERE m.product_id=p.id AND valid_to IS NULL)
            FROM mdm_product p JOIN base_dict c ON p.category_id=c.Id JOIN base_dict u ON p.base_uom_id=u.Id
            WHERE p.org_id=@p0 AND p.subject_id=@p1 AND (@p2 IS NULL OR p.id=@p2) ORDER BY p.id
            """, r => new UnifiedRow(r.GetInt64(0).ToString(), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetInt32(6), revision), actor.Org, actor.Subject, Guard.OptionalId(id));
    }
    public Page<UnifiedRow> Unified(int page, int size)
    {
        using var main = Authorized("unified", "product", "activity");
        return Slice(Goods(main), page, size);
    }
    public UnifiedDetails Detail(string id, int page = 1, int size = 20)
    {
        Guard.Id(id);
        using var main = Authorized("detail", "product", "activity");
        actor.Require(main, data.Settings.Org, "product", "product", "activity");
        actor.Require(main, data.Settings.Org, "trace", "activity");
        var product = Goods(main, id).SingleOrDefault() ?? throw new InvalidOperationException("G1.Missing");
        var history = Mappings(main, "product", id).Concat(Mappings(main, "activity", id)).OrderByDescending(m => m.From).ToList();
        var sources = history.Where(m => m.Until == null).GroupBy(m=>m.Source).SelectMany(group =>
        {
            var selected=group.Select(m=>m.SourceKey).ToHashSet();
            return ProductRows(main,group.Key,null).Where(r=>selected.Contains(r.SourceKey) && r.UnifiedId==id);
        }).ToList();
        Guard.Page(page, size);
        if (Indexed(main,"activity",null) is { } index)
        {
            var trace=IndexedTrace(main,index.Round,index.Sequence,new(Page:page,Size:size),id);
            if (product.Revision != Projector.Revision(main).ToString()) throw new InvalidOperationException("G1.Stale");
            return new(product,sources,history,trace.Items,trace.Total,trace.Summary);
        }
        var keys = sources.Where(s => s.Source == "activity").Select(x => x.SourceId).ToHashSet();
        var current = keys.Count == 0 ? null : reader.Current("activity");
        var lines = current == null ? [] : Relationships.Build(current, data.Settings.Sources.Single(x => x.Alias == "activity").Company.ToString())
            .Lines.Where(x => keys.Contains(x.Line.Product)).Select(x => x.Line with { UnifiedId = id }).ToList();
        if (product.Revision != Projector.Revision(main).ToString()) throw new InvalidOperationException("G1.Stale");
        return new(product, sources, history, Slice(lines, page, size).Items, lines.Count, Relationships.Summarize(lines));
    }

    public TracePage Trace(TraceFilter query)
    {
        Guard.Page(query.Page, query.Size); Guard.Text(query.Code, 200); Guard.Text(query.Product, 100);
        Guard.OptionalId(query.Activity); Guard.OptionalId(query.Sheet);
        using var main = Authorized("trace", "activity");
        if (Indexed(main,"activity",Guard.OptionalId(query.Round)) is { } index)
            return IndexedTrace(main,index.Round,index.Sequence,query);
        var pub = reader.Current("activity", Guard.OptionalId(query.Round));
        if (pub == null) return new(0, [], Relationships.Summarize([]), []);
        var graph = Relationships.Build(pub, data.Settings.Sources.Single(x => x.Alias == "activity").Company.ToString());
        var maps = Mappings(main, "activity", asOfRound: Guard.OptionalId(query.Round)).Where(m => !string.IsNullOrEmpty(query.Round) || m.Until == null).ToDictionary(m => m.SourceKey);
        var matches = graph.Lines.Where(item =>
            (string.IsNullOrEmpty(query.Activity) || item.Line.Activity == query.Activity) &&
            (string.IsNullOrEmpty(query.Sheet) || item.Line.Sheet == query.Sheet) &&
            (string.IsNullOrEmpty(query.Product) || item.Line.Product == query.Product || item.Line.ProductName.Contains(query.Product, StringComparison.Ordinal)) &&
            (string.IsNullOrEmpty(query.Code) || item.Codes.Contains(query.Code)))
            .Select(item => item.Line with { UnifiedId = maps.GetValueOrDefault(item.ProductKey)?.UnifiedId }).ToList();
        var alerts = main.Read("""
            SELECT result_ref FROM std_projection_applied WHERE projector_id='activity' AND publish_seq>@p0
              AND result_ref='Quarantined' ORDER BY publish_seq DESC LIMIT 1
            """, _ => "新一轮关联异常，当前保留上次完整结果", pub.Sequence);
        return new(matches.Count, Slice(matches, query.Page, query.Size).Items, Relationships.Summarize(matches), alerts.ToArray());
    }
}
