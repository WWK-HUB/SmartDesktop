namespace SmartDesktop.Contracts;

public enum ModelProtocol { OpenAi, Anthropic }
public enum ModelOutput { JsonObject, PlainJson, JsonSchema }
public enum AiAnchor { Any, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

public sealed record ModelProfile(Uri BaseUri, ModelProtocol Protocol, string Model, ModelOutput Output);
public sealed record ModelConsent(string Endpoint, ModelProtocol Protocol, int NoticeVersion, DateTimeOffset GrantedAt);
public sealed record AiMetadata(string ItemId, string? Path, string? ShortcutTarget);
public interface IAiDesktopMetadata
{
    Task<Result<AiMetadata[]>> ReadAsync(DesktopSnapshot source, string[] selectedIds, CancellationToken ct);
}

public sealed record AiGroup(string Key, string Label, AiAnchor Anchor);
public sealed record AiIcon(string Ref, string Name, string Kind, string? Path, string? ShortcutTarget,
    string? Extension, string? Application, string? Category, Cell? Cell, bool Locked);
public sealed record AiRequest(string Intent, int Columns, int Rows, AiIcon[] Icons, AiGroup[] Groups);
public sealed record AiAssignment(string Ref, string Group, string Reason, double? Confidence = null);
public sealed record AiDraft(AiGroup[] Groups, AiAssignment[] Assignments, string[] Unresolved);
public interface IAiOrganizer
{
    Task<Result<AiDraft>> AnalyzeAsync(ModelProfile profile, string? key, ModelConsent? consent,
        AiRequest request, CancellationToken ct);
}
