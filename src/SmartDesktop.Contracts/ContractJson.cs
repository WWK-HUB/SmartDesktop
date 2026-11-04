using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartDesktop.Contracts;

public static class ContractJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter<LayoutMode>(allowIntegerValues: false));
        options.Converters.Add(new JsonStringEnumConverter<VisualState>(allowIntegerValues: false));
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    // Object keys sorted ordinally, integer numbers, UTF-8, compact JSON, LF independent.
    public static byte[] CanonicalBytes<T>(T value)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(value, Options));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) { WriteElement(writer, json.RootElement); }
        return stream.ToArray();
    }

    private static void WriteElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var p in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(p.Name);
                    WriteElement(writer, p.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var e in element.EnumerateArray()) { WriteElement(writer, e); }
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    public static string Checksum<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(CanonicalBytes(value)));
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;
    public static string ComputePlanDigest(LayoutPlan plan) => Checksum(new
    {
        plan.SourceSnapshotId,
        plan.SourceFingerprint,
        plan.Mode,
        TargetCells = plan.TargetCells.OrderBy(t => t.ItemId, StringComparer.Ordinal).ToArray(),
        Zones = plan.Zones.OrderBy(z => z.ZoneId, StringComparer.Ordinal).ToArray(),
        LockedPersistentKeys = plan.LockedPersistentKeys.Order(StringComparer.Ordinal).ToArray()
    });

    public static string ComputeFingerprint(DesktopSnapshot snapshot) => Checksum(new
    {
        snapshot.SchemaVersion,
        snapshot.Grid,
        Items = snapshot.Items.OrderBy(i => i.ItemId, StringComparer.Ordinal).ToArray(),
        snapshot.CanWrite
    });

    public static LayoutPlan Seal(LayoutPlan plan) => plan with { Digest = ComputePlanDigest(plan) };
}
