using System.Text.Json.Serialization;

namespace TradingHelper.Core;

/// <summary>Lectura i escriptura dels fitxers sense reflexió: a Android el compilador retalla el que no veu fer servir.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<Idea>))]
[JsonSerializable(typeof(Dictionary<string, InvestingNote>))]
[JsonSerializable(typeof(Dictionary<Guid, long>))]
[JsonSerializable(typeof(Dictionary<Guid, string>))]
internal partial class StoreJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SyncRequest))]
[JsonSerializable(typeof(SyncResponse))]
[JsonSerializable(typeof(AndroidRelease))]
internal partial class SyncJson : JsonSerializerContext;

[JsonSerializable(typeof(StoredPrices))]
internal partial class CacheJson : JsonSerializerContext;
