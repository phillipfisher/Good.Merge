using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Good.Merge.Content;

namespace Good.Merge.Client;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PlayerSettings))]
[JsonSerializable(typeof(DeviceSettings))]
[JsonSerializable(typeof(ViewState))]
internal sealed partial class ClientJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(SaveHeader))]
internal sealed partial class CompactJson : JsonSerializerContext;

/// <summary>
/// A small preference file. Unlike progress it may fall back to defaults when it is damaged, but the damaged file is kept.
/// </summary>
public sealed class JsonFile<T>
    where T : class, new()
{
    private readonly string _path;
    private readonly JsonTypeInfo<T> _type;
    private readonly Lock _gate = new();

    internal JsonFile(string path, JsonTypeInfo<T> type)
    {
        _path = path;
        _type = type;
        Current = Read();
    }

    /// <summary>Raised after every change, on the thread that made it.</summary>
    public event EventHandler? Changed;

    public T Current { get; private set; }

    /// <summary>False when the change could not be written. It still applies until the app closes.</summary>
    public bool Update(Func<T, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var saved = true;
        lock (_gate)
        {
            var next = change(Current);
            if (next.Equals(Current))
            {
                return true;
            }

            Current = next;
            try
            {
                AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(next, _type));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                saved = false;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    private T Read()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize(File.ReadAllBytes(_path), _type) is { } value ? value : new T();
        }
        catch (JsonException)
        {
            File.Move(_path, _path + ".damaged", overwrite: true);
            return new T();
        }
    }
}

public static class DeviceFiles
{
    /// <summary>The settings shared by all players on this device.</summary>
    public static JsonFile<DeviceSettings> Settings(string folder) => new(Path.Combine(folder, "device.json"), ClientJson.Default.DeviceSettings);
}
