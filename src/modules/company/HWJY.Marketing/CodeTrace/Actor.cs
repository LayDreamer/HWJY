namespace HWJY.Marketing.CodeTrace;

public sealed record Actor(long UserId, string SubjectId, string OrgId);
public sealed class TraceFault(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
