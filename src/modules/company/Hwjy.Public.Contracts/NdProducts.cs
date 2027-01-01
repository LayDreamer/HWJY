using System.Data.Common;

namespace Hwjy.Public.Contracts;

public record NdDecision(string Id, int Revision, string Action, string Basis, string Spec = "",
    string Unit = "", string? Item = null, string PackUnit = "", decimal? Factor = null);
public record NdResult(string Run, string[] Rows, int Total, string[] History);
public interface INdProducts
{
    bool Governed(DbTransaction tx,long org,long item);
    NdResult Page(DbTransaction tx, long org, string? keyword, string? status, string? anomaly, string? id,
        int page, int size, string? source, string? condition);
    string Decide(DbTransaction tx, long org, long actor, NdDecision input, Guid request, ICatalogIntake target);
}
public interface ICatalogIntake
{
    long Adopt(DbTransaction tx, long org, long actor, string code, string name, string spec, string unit, long? match);
    void RestoreHeld(DbTransaction tx,long org,long actor,long item,string spec,string unit);
    void Withdraw(DbTransaction tx, long org, long actor, long item);
}
