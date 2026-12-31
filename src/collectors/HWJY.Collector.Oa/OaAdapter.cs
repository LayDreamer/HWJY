using HWJY.Collector.Offline;

namespace HWJY.Collector.Oa;

public sealed record Candidate(string Person,string Department,string Position,string Role,string Locator);
public sealed class OaAdapter() : Adapter("Oa",
    new("Department","Parent","Active Closed"),
    new("Employee","StaffNo Subject Manager","Active Left"),
    new("Position","Role","Active Closed"),
    new("Assignment","Person Department Position Kind","Active Ended","Employee Department Position"),
    new("Flow","Form Document","Pending Approved Rejected Withdrawn"),
    new("Todo","Flow Person","Pending Done Cancelled","Flow Employee"))
{
    private static Row[] AsOf(Row[] rows,DateOnly on) => rows.Where(r=>r.From<=on)
        .GroupBy(r=>(r.Object,r.Id)).Select(g=>g.MaxBy(x=>x.Version)!)
        .Where(r=>r.Active(on) && r.Status is not ("Closed" or "Ended")).ToArray();
    public static Candidate[] Candidates(Row[] rows,DateOnly on)
    {
        var current=AsOf(rows,on);
        var people=current.Where(x=>x.Object=="Employee").ToArray();
        return (from a in current where a.Object=="Assignment"
            join p in people on a.Get("Person") equals p.Id
            join d in current.Where(r=>r.Object=="Department") on a.Get("Department") equals d.Id
            join j in current.Where(r=>r.Object=="Position") on a.Get("Position") equals j.Id
            where people.Count(x=>x.Get("StaffNo")==p.Get("StaffNo") || x.Get("Subject")==p.Get("Subject"))==1
            select new Candidate(p.Id,d.Id,j.Id,a.Get("Kind"),a.Locator)).ToArray();
    }
    public override void Check(Row[] rows,Plan plan,Review review)
    {
        foreach(var r in rows.Where(x=>x.Object=="Todo"))
            if(!rows.Any(x=>x.Object=="Flow" && x.Id==r.Get("Flow")) ||
               !rows.Any(x=>x.Object=="Employee" && x.Id==r.Get("Person"))) review.Flag(r,"OA.Todo");
        foreach(var day in rows.SelectMany(r=>new[]{r.From,r.Until}).OfType<DateOnly>().Distinct().Order())
        {
            var current=AsOf(rows,day);
            var map=current.ToDictionary(r=>(r.Object,r.Id));
            var people=current.Where(x=>x.Object=="Employee").ToArray();
            review.Duplicates(people,x=>x.Get("StaffNo"),"OA.StaffNo");
            review.Duplicates(people,x=>x.Get("Subject"),"OA.Identity");
            foreach(var (kind,field) in new[]{("Department","Parent"),("Employee","Manager")})
            {
                HashSet<string> done=[];
                foreach(var root in current.Where(x=>x.Object==kind))
                {
                    HashSet<string> seen=[];
                    var node=root;
                    while(!done.Contains(node.Id))
                    {
                        if(!seen.Add(node.Id)) {review.Flag(root,"OA.Cycle"); break;}
                        string next=node.Get(field);
                        if(next=="-") break;
                        if(!map.TryGetValue((kind,next),out node)) {review.Flag(root,"OA.Parent"); break;}
                    }
                    done.UnionWith(seen);
                }
            }
            var jobs=current.Where(x=>x.Object=="Assignment").ToArray();
            review.Duplicates(jobs.Where(x=>x.Get("Kind")=="Primary"),x=>x.Get("Person"),"OA.Primary");
            foreach(var job in jobs)
                if(!map.ContainsKey(("Employee",job.Get("Person"))) ||
                   !map.ContainsKey(("Position",job.Get("Position"))) ||
                   !map.ContainsKey(("Department",job.Get("Department"))) ||
                   job.Get("Kind") is not ("Primary" or "PartTime")) review.Flag(job,"OA.Assignment");
            if(review.Blocked) return;
        }
    }
}
