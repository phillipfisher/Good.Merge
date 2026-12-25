using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Good.Merge.Engine;

namespace Good.Merge.Content;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(ZoneManifest))]
[JsonSerializable(typeof(ThemeManifest))]
[JsonSerializable(typeof(SaveManifest))]
[JsonSerializable(typeof(BackupManifest))]
[JsonSerializable(typeof(ZoneDef))]
[JsonSerializable(typeof(BoardDef))]
[JsonSerializable(typeof(LayoutDef))]
[JsonSerializable(typeof(List<ItemDef>))]
[JsonSerializable(typeof(List<GeneratorDef>))]
[JsonSerializable(typeof(List<RecipeDef>))]
[JsonSerializable(typeof(List<ProjectDef>))]
[JsonSerializable(typeof(List<DecorationDef>))]
[JsonSerializable(typeof(List<OrderDef>))]
[JsonSerializable(typeof(List<ChallengeDef>))]
[JsonSerializable(typeof(List<RewardDef>))]
[JsonSerializable(typeof(Dictionary<string, AssetDef>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(ZoneState))]
[JsonSerializable(typeof(CatalogDocument))]
[JsonSerializable(typeof(InstalledContent))]
public sealed partial class PackageJson : JsonSerializerContext;

/// <summary>Reads untrusted JSON: UTF-8 without BOM, no comments, no duplicate keys, bounded size, schema first.</summary>
public static class StrictJson
{
    public const int MaxBytes = 4 * 1024 * 1024;

    public static JsonElement Parse(ReadOnlyMemory<byte> utf8, string name)
    {
        if (utf8.Length > MaxBytes)
        {
            throw new PackageException(PackageError.Invalid, $"{name} is too large");
        }

        if (utf8.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            throw new PackageException(PackageError.Invalid, $"{name} starts with a byte order mark");
        }

        try
        {
            using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32 });
            return document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new PackageException(PackageError.Invalid, $"{name} is not valid JSON", ex);
        }
    }

    public static T Read<T>(ReadOnlyMemory<byte> utf8, string document, int formatVersion, JsonTypeInfo<T> type)
        where T : class
    {
        var element = Parse(utf8, document + ".json");
        SchemaSet.Validate(document, formatVersion, element);
        return Bind(element, document, type);
    }

    public static T Bind<T>(JsonElement element, string document, JsonTypeInfo<T> type)
        where T : class
    {
        try
        {
            return element.Deserialize(type) ?? throw new PackageException(PackageError.Invalid, $"{document}.json is empty");
        }
        catch (JsonException ex)
        {
            throw new PackageException(PackageError.Invalid, $"{document}.json could not be read", ex);
        }
    }

    /// <summary>Reads type and formatVersion before the matching manifest schema is known.</summary>
    public static int FormatVersion(JsonElement manifest, string expectedType)
    {
        if (manifest.ValueKind != JsonValueKind.Object
            || !manifest.TryGetProperty("formatVersion", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version < 1)
        {
            throw new PackageException(PackageError.Invalid, "the format version is missing");
        }

        if (expectedType.Length > 0 && (!manifest.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != expectedType))
        {
            throw new PackageException(PackageError.Invalid, $"this is not a {expectedType} file");
        }

        return version <= EngineInfo.LatestFormat ? version : throw new PackageException(PackageError.NeedsNewerApp, $"format version {version} is newer than this app");
    }
}
