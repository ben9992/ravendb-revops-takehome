using System.Text.Json;
using System.Text.Json.Serialization;

namespace Billing.Domain;

/// <summary>Reads a <see cref="Deal"/> from JSON. Enums are written as their names
/// ("Professional", "Upfront"), dates as ISO strings ("2026-01-01"). Comments and
/// trailing commas are tolerated so the sample files can be annotated.</summary>
public static class DealLoader
{
    // One shared, reused options instance — building it caches type metadata, so we do it once.
    private static readonly JsonSerializerOptions Options = new()
    {
        // Required: JSON is camelCase, the C# properties are PascalCase.
        PropertyNameCaseInsensitive = true,
        // Required: read enums by name ("Upfront", "Professional"), not integer ordinals.
        Converters = { new JsonStringEnumConverter() },
        // Convenience for hand-edited files (the committed samples use neither): tolerate
        // comments and a trailing comma instead of throwing.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Load = I/O; Parse = pure. Splitting them lets tests parse a string with no filesystem.
    public static Deal Load(string path)
    {
        return Parse(File.ReadAllText(path));
    }

    public static Deal Parse(string json)
    {
        // Deserialize returns null only if the JSON text is literally `null`; fail loudly here
        // rather than return null and throw a confusing NullReferenceException later.
        return JsonSerializer.Deserialize<Deal>(json, Options)
               ?? throw new InvalidDataException("Deal JSON deserialised to null.");
    }
}
