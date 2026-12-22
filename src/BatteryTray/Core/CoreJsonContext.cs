using System.Text.Json.Serialization;

namespace BatteryTray.Core;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(Dictionary<string, CachedReading>))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;
