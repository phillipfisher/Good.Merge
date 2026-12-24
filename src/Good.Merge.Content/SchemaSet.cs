using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Good.Merge.Content;

/// <summary>
/// Runs the JSON Schemas of this repository, which are embedded unchanged, so the published contract and the app cannot
/// disagree. It implements the keywords those schemas use and refuses a schema with any other keyword.
/// </summary>
public static class SchemaSet
{
    private static readonly ConcurrentDictionary<string, JsonElement> Schemas = new();
    private static readonly ConcurrentDictionary<string, Regex> Patterns = new();
    private static readonly HashSet<string> Known =
    [
        "$schema", "$id", "title", "description", "type", "const", "enum", "properties", "required", "additionalProperties", "propertyNames",
        "items", "minItems", "maxItems", "uniqueItems", "minLength", "maxLength", "pattern", "minimum", "maximum", "oneOf", "anyOf", "allOf",
    ];

    /// <summary>The newest schema for a document that is not newer than the package's format version.</summary>
    /// <param name="document">For example "zone/items" or "save/progress".</param>
    /// <param name="formatVersion">Version 2 only lists the documents it changed; the rest stay on version 1.</param>
    public static void Validate(string document, int formatVersion, JsonElement value)
    {
        for (var v = formatVersion; v >= 1; v--)
        {
            if (Find($"schemas/v{v}/{document}.schema.json") is { } schema)
            {
                if (Check(schema, value, string.Empty) is { } problem)
                {
                    throw new PackageException(PackageError.Invalid, $"{document}.json{problem}");
                }

                return;
            }
        }

        throw new ArgumentException($"There is no schema for '{document}'.", nameof(document));
    }

    internal static string? Check(JsonElement schema, JsonElement value, string path)
    {
        foreach (var keyword in schema.EnumerateObject())
        {
            if (!Known.Contains(keyword.Name))
            {
                throw new NotSupportedException($"The schema keyword '{keyword.Name}' is not implemented.");
            }

            var problem = Keyword(keyword.Name, keyword.Value, schema, value, path);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? Keyword(string name, JsonElement rule, JsonElement schema, JsonElement value, string path)
    {
        var kind = value.ValueKind;
        switch (name)
        {
            case "type":
                var type = rule.GetString();
                var ok = type switch
                {
                    "object" => kind == JsonValueKind.Object,
                    "array" => kind == JsonValueKind.Array,
                    "string" => kind == JsonValueKind.String,
                    "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
                    "null" => kind == JsonValueKind.Null,
                    "number" => kind == JsonValueKind.Number,
                    "integer" => kind == JsonValueKind.Number && value.TryGetInt64(out _),
                    _ => throw new NotSupportedException($"The schema type '{type}' is not implemented."),
                };
                return ok ? null : $"{path}: expected {type}";
            case "const":
                return JsonElement.DeepEquals(rule, value) ? null : $"{path}: expected {rule.GetRawText()}";
            case "enum":
                return rule.EnumerateArray().Any(e => JsonElement.DeepEquals(e, value)) ? null : $"{path}: not an allowed value";
            case "allOf":
                return rule.EnumerateArray().Select(s => Check(s, value, path)).FirstOrDefault(p => p is not null);
            case "anyOf":
            case "oneOf":
                var problems = rule.EnumerateArray().Select(s => Check(s, value, path)).ToList();
                var matches = problems.Count(p => p is null);
                // The branch that got furthest usually is the one the author meant.
                return matches == 1 || (matches > 1 && name == "anyOf") ? null
                    : matches > 1 ? $"{path}: matches more than one alternative"
                    : problems.MaxBy(p => p!.IndexOf(':', StringComparison.Ordinal));
        }

        return kind switch
        {
            JsonValueKind.Object => Object(name, rule, schema, value, path),
            JsonValueKind.Array => Array(name, rule, value, path),
            JsonValueKind.String => Text(name, rule, value.GetString()!, path),
            JsonValueKind.Number => Number(name, rule, value.GetDouble(), path),
            _ => null,
        };
    }

    private static string? Object(string name, JsonElement rule, JsonElement schema, JsonElement value, string path)
    {
        switch (name)
        {
            case "required":
                return rule.EnumerateArray().Select(r => r.GetString()!).FirstOrDefault(r => !value.TryGetProperty(r, out _)) is { } missing
                    ? $"{path}: '{missing}' is missing"
                    : null;
            case "properties":
                foreach (var property in rule.EnumerateObject())
                {
                    if (value.TryGetProperty(property.Name, out var child) && Check(property.Value, child, $"{path}/{property.Name}") is { } problem)
                    {
                        return problem;
                    }
                }

                return null;
            case "additionalProperties":
                foreach (var property in value.EnumerateObject())
                {
                    if (schema.TryGetProperty("properties", out var known) && known.TryGetProperty(property.Name, out _))
                    {
                        continue;
                    }

                    if (rule.ValueKind == JsonValueKind.False)
                    {
                        return $"{path}: '{property.Name}' is not allowed";
                    }

                    if (rule.ValueKind == JsonValueKind.Object && Check(rule, property.Value, $"{path}/{property.Name}") is { } problem)
                    {
                        return problem;
                    }
                }

                return null;
            case "propertyNames":
                foreach (var property in value.EnumerateObject())
                {
                    foreach (var constraint in rule.EnumerateObject())
                    {
                        if (Text(constraint.Name, constraint.Value, property.Name, $"{path}/{property.Name}") is { } problem)
                        {
                            return problem;
                        }
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static string? Array(string name, JsonElement rule, JsonElement value, string path)
    {
        switch (name)
        {
            case "items":
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (Check(rule, item, $"{path}/{index++}") is { } problem)
                    {
                        return problem;
                    }
                }

                return null;
            case "minItems":
                return value.GetArrayLength() >= rule.GetInt64() ? null : $"{path}: too few entries";
            case "maxItems":
                return value.GetArrayLength() <= rule.GetInt64() ? null : $"{path}: too many entries";
            case "uniqueItems" when rule.GetBoolean():
                // Serialized forms compare in linear time; property order is the only blind spot and semantic checks cover it.
                var seen = new HashSet<string>(StringComparer.Ordinal);
                return value.EnumerateArray().All(e => seen.Add(JsonSerializer.Serialize(e, PackageJson.Default.JsonElement))) ? null : $"{path}: an entry is listed twice";
            default:
                return null;
        }
    }

    private static string? Text(string name, JsonElement rule, string value, string path) => name switch
    {
        "minLength" => value.EnumerateRunes().Count() >= rule.GetInt64() ? null : $"{path}: too short",
        "maxLength" => value.EnumerateRunes().Count() <= rule.GetInt64() ? null : $"{path}: too long",
        "pattern" => Pattern(rule.GetString()!).IsMatch(value) ? null : $"{path}: has an invalid format",
        _ => null,
    };

    private static string? Number(string name, JsonElement rule, double value, string path) => name switch
    {
        "minimum" => value >= rule.GetDouble() ? null : string.Create(CultureInfo.InvariantCulture, $"{path}: below {rule}"),
        "maximum" => value <= rule.GetDouble() ? null : string.Create(CultureInfo.InvariantCulture, $"{path}: above {rule}"),
        _ => null,
    };

    private static Regex Pattern(string pattern) => Patterns.GetOrAdd(pattern, static p =>
    {
        // In .NET '$' also matches before a final newline, which JSON Schema does not allow.
        var exact = p.EndsWith('$') ? p[..^1] + "(?![\\s\\S])" : p;
        return new Regex(exact, RegexOptions.ECMAScript, TimeSpan.FromSeconds(1));
    });

    private static JsonElement? Find(string resource)
    {
        if (Schemas.TryGetValue(resource, out var cached))
        {
            return cached;
        }

        // Resource names keep the separator of the machine that built them.
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(resource) ?? assembly.GetManifestResourceStream(Path.Combine(Path.GetDirectoryName(resource)!.Replace('/', '\\') + "\\", Path.GetFileName(resource)).Replace("schemas\\", "schemas/", StringComparison.Ordinal));
        if (stream is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(stream);
        return Schemas.GetOrAdd(resource, document.RootElement.Clone());
    }
}
