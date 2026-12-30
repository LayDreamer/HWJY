namespace HWJY.Marketing.Contracts;

public sealed record TraceInput(string ExpectedOrgId, [property: System.Text.Json.Serialization.JsonConverter(typeof(PrivateCode))] string RawCode, string OccurredAt) { public override string ToString() => nameof(TraceInput); }
public sealed record TraceScope(string OrgId, string SubjectId, string[] Actions);
public sealed record DetailInput(string ExpectedOrgId, string CaseId);
public sealed record SceneInput(string ExpectedOrgId, [property: System.Text.Json.Serialization.JsonConverter(typeof(PrivateCode))] string RawCode, string OccurredAt, string Scene) { public override string ToString() => nameof(SceneInput); }
public sealed record Identification(string CodeId, string PhysicalItemId, string RootCodeId, string ProductId,
    string BatchId, string RelationVersion, string ObservedAt, string Status, string Reason, string EvidenceRef,
    string SourceInstance, string OccurredAt, string CodeType, string MappingVersion);

/// <summary>只识别身份和包装。由当前请求授权，拒绝匿名或不明范围；不提供活动资格或交易授权。</summary>
public interface ICodeTrace
{
    Task<Identification> IdentifyAsync(SceneInput input);
}

// Even an accidentally enabled platform argument logger must never serialize the submitted code.
public sealed class PrivateCode : System.Text.Json.Serialization.JsonConverter<string>
{
    public override string? Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options)
        => reader.TokenType==System.Text.Json.JsonTokenType.String ? reader.GetString() : throw new System.Text.Json.JsonException();
    public override void Write(System.Text.Json.Utf8JsonWriter writer, string value, System.Text.Json.JsonSerializerOptions options)
        => writer.WriteStringValue("[redacted]");
}
