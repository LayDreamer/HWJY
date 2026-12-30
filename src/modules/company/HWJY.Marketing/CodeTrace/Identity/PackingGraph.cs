using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

/// <summary>Build immutable components per interval, never traverse an arbitrary live graph on a scan.</summary>
internal sealed class PackingGraph
{
    private sealed record Component(TraceGraph Graph, DateTimeOffset? Expires);
    private readonly PackingPeriod _period;
    private readonly Dictionary<string, Component> _components = new(StringComparer.Ordinal);

    public PackingGraph(CodeSnapshot snapshot, PackingPeriod period)
    {
        _period = period;
        var all = snapshot.Feed.Links;
        var byId = snapshot.ById;
        var active = all.Where(e => !e.Revoked && e.From <= period.From && period.From < e.Until).ToArray();
        var incident = active.SelectMany(e => new[] { (e.Child, Edge: e), (e.Parent, Edge: e) })
            .ToLookup(x => x.Item1, x => x.Edge);

        foreach (var start in byId.Values)
        {
            if (_components.ContainsKey(start.Id)) continue;
            HashSet<string> seen = [start.Id];
            Queue<string> pending = new([start.Id]);
            var missing = false;
            var foreign = false;
            while (pending.TryDequeue(out var id))
            {
                foreach (var edge in incident[id])
                {
                    var adjacent = id == edge.Child ? edge.Parent : edge.Child;
                    if (!byId.TryGetValue(adjacent, out var next)) missing = true;
                    else if (next.Domain != start.Domain) foreign = true;
                    else if (seen.Add(adjacent)) pending.Enqueue(adjacent);
                }
            }

            var facts = seen.Select(id => byId[id]).OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
            var edges = active.Where(e => seen.Contains(e.Parent) && seen.Contains(e.Child)).ToArray();
            var nodes = facts.Select(c => new TraceNode(c.Id, c.Item, c.Kind, c.Evidence)).ToArray();
            // A removed or revoked edge is evidence only. Do not disclose even an opaque foreign id.
            var history = all.Where(e => (seen.Contains(e.Child) || seen.Contains(e.Parent)) &&
                    byId.GetValueOrDefault(e.Parent)?.Domain == start.Domain &&
                    byId.GetValueOrDefault(e.Child)?.Domain == start.Domain)
                .Select(e => new TraceEdge(e.Parent, e.Child, e.Type, e.From.UtcDateTime.ToString("O"),
                    e.Until.UtcDateTime.ToString("O"), e.Evidence, e.Revoked ? "Revoked" :
                    e.From > period.From ? "Future" : e.Until <= period.From ? "Removed" : "Active"))
                .ToArray();
            var (status, reason, root) = Check(facts, edges, byId, missing, foreign);
            var graph = new TraceGraph("", period.Version, root, status, reason, nodes, history);
            var component = new Component(graph, facts.Min(c => c.Expires));
            foreach (var id in seen) _components.Add(id, component);
        }
    }

    public bool Contains(DateTimeOffset at) => _period.From <= at && at < _period.Until;

    public TraceGraph Read(CodeFact fact, DateTimeOffset at)
    {
        var component = _components[fact.Id];
        var graph = component.Graph;
        // Arrays belong to the response. Callers cannot mutate a later read.
        graph = graph with { At = at.UtcDateTime.ToString("O"), Nodes = [.. graph.Nodes], Edges = [.. graph.Edges] };
        return component.Expires <= at
            ? graph with { RootCodeId = "", Status = "Stale", Reason = "来源版本已过期，待重新核验。" }
            : graph;
    }

    private static (string Status, string Reason, string Root) Check(CodeFact[] facts, PackingLink[] links,
        IReadOnlyDictionary<string, CodeFact> byId, bool missing, bool foreign)
    {
        if (foreign) return ("CrossSubject", "关联跨主体或码域，已隔离越界记录。", "");
        if (missing) return ("Broken", "包装关系断链，请补充缺失节点凭据。", "");
        var groups = links.ToLookup(e => e.Child);
        if (groups.Any(g => g.Count() > 1))
            return ("Overlap", "同一时段存在多个父节点或重复有效关系。", "");

        var roots = facts.Where(c => !groups.Contains(c.Id)).ToArray();
        // Connected, at most one parent per node: a cycle leaves no root.
        if (roots.Length == 0) return ("Cycle", "有效包装关系存在循环，已暂停识别。", "");
        if (roots.Length != 1 || roots[0].Kind != "箱" || links.Any(e =>
                !Allowed(byId[e.Parent], byId[e.Child], e.Type)))
            return ("Broken", "层级、批次、实物或关系类型不一致，请复核包装凭据。", "");
        if (facts.Any(c => c.Restricted)) return ("Restricted", "对象仍受其他冻结限制。", "");
        return ("Identified", "已定位实物与包装，仅供追溯。", roots[0].Id);
    }

    private static bool Allowed(CodeFact parent, CodeFact child, string type) =>
        parent.Batch == child.Batch && parent.Product == child.Product &&
        (parent.Kind, child.Kind, type) switch
        {
            ("瓶", "盖", "盖瓶关联") => parent.Item == child.Item,
            ("盒", "瓶", "瓶入盒") or ("箱", "盒", "盒入箱") or ("盒", "历史活动码", "活动码关联") => true,
            _ => false
        };
}
