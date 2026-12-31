namespace HWJY.Data.Contracts.Data01;

public sealed record Scope(string Tenant, string Org, string Actor, string[] Grants);
public sealed record Rule(string Kind, string ObjectType, string Target, string From, string Until,
    string Source = "", string Instance = "", string Key = "", string Code = "", string Method = "Manual",
    string Spec = "", string Unit = "", decimal Numerator = 1, decimal Denominator = 1,
    string Field = "", string Conversion = "", Dictionary<string,string>? Dictionary = null,
    string Basis = "", string Name = "");
public sealed record Change(string Action, string Id, string Evidence, Rule[]? Rules = null, string? At = null);
public sealed record Filter(string View, string Search = "", int Page = 1, int Size = 25,
    string Id = "", string Batch = "", string Source = "", string Instance = "", string ObjectType = "",
    string State = "", string Key = "", string At = "", string Target = "", string From = "", string Until = "",
    string Revision = "", string Version = "", string Document = "", string Issue = "", string UnitVersion = "",
    string MapVersion = "", string Published = "", string Original = "", string Code = "", string Spec = "", string Unit = "");
public sealed record Page(int Total, object[] Items, string AsOf);
public interface IData01
{
    Page Query(Scope scope, Filter input, bool export = false);
    object Change(Scope scope, Change input, Guid request);
}
