namespace HWJY.Data.Contracts;

public record ScopeFilter(string Source, string? Table = null, string? Round = null, string? Keyword = null,
    int Page = 1, int Size = 20, string? Field = null, bool Exceptions = false, bool Historical = false);
public record ScopeSetting(string Source, int Version, bool Enabled, int Page, int Timeout, int Retries,PolicyEdit? Policy=null);
public record PolicyEdit(int Revision,bool Enabled,string Basis,string? Table=null,string? Key=null,bool Allow=false);
public record PolicyInfo(int Revision,bool Enabled,string Duty,int ExportLimit,List<string> Roster,List<string> Audit,List<string> Plans);
public record TaskCommand(string Source, string Action, string? Id = null, int Seconds = 0, Selection? Range=null);
public record MapCommand(string Source, string Table, string Id, string Basis, string? Target, string Round,string? Application=null,string? Decision=null);
public record TaskState(string Id,string Action,string State,string? Round,int Period,int Cycle,string? Heartbeat,string? Error,string Due);
public record ObjectInfo(string Table,string Scope,string Fields,string Schema,int Rows,int Staged,int Changed,string? Round,string? Published);
public record Fact(string Id,string Observation,string Fields,string Note,string? Mapping,string? Issue,string? State,string Seen,string Change,string? Rebuilt=null,string? Effective=null,string? RebuiltTarget=null);
public record EvidencePage(string Round,int Total,List<Fact> Items,string? Summary,string Stamp);
public record LinkInfo(string Id,string ObjectName,string Row,string? Target,string Basis,string? Start,string? End,string Creator,string? Reviewer,string Round,string? Disposition,string? Effective);
public record Center(string Instance,string Company, ScopeSetting Setting,List<ObjectInfo> Objects,Page<TaskState> Tasks,Page<RunInfo> Runs,
    Page<LinkInfo> Mappings,int Pending,int Backlog,int Failures,int Governed,int Issues,string? Pulse,PolicyInfo Policy)
{
    public string Collector { get; init; } = "Unknown";
    public string? LeaseUntil { get; init; }
    public string? NextDue { get; init; }
    public string? AgentHeartbeat { get; init; }
    public string AgentState { get; init; } = "Unknown";
    public string Preflight { get; init; } = "Unavailable";
    public string? CheckedAt { get; init; }
    public string? LastActivity { get; init; }
}

public record Selection(string Table,string First,string Last);
public record Dataset(string Source,string Company,string Instance,string Group,string Round,string TargetPrefix,string Family);
public record RebuildInput(string Source,string Table,string Round,string? Mapping=null,string? First=null,string? Last=null,string? Preview=null);
public record PreviewResult(string Mapping,string Digest,int Added,int Changed,int Retired,int Same,List<string> Differences);
public record PathInput(string Source,string Table,string Key,Dictionary<string,string>? Versions=null,int Page=1,int Size=50);
public record EvidenceNode(string Instance,string Company,string Table,string Id,string Round,string Published,string Seen,string Mapping,string Basis,string Confidence);
public record PathResult(Dictionary<string,string> Versions,int Total,List<EvidenceNode> Items);
