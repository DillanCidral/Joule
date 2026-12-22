using System.Text.Json.Serialization;

namespace BatteryTray.Core;

/// <summary>A resposta da pessoa a "e' o mesmo aparelho nas duas conexoes?". So no settings.json deste PC.</summary>
public sealed class DeviceLink
{
    [JsonPropertyName("dongle")] public string Dongle { get; set; } = "";
    [JsonPropertyName("bluetooth")] public string Bluetooth { get; set; } = "";
    /// <summary>Nome na hora da resposta, para as Configuracoes mostrarem o par com o aparelho desligado.</summary>
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("joined")] public bool Joined { get; set; }

    internal bool Has(string key) => Dongle.Equals(key, StringComparison.OrdinalIgnoreCase) || Bluetooth.Equals(key, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// O que a pessoa disse dos aparelhos dela (2026-12-18): o nome que deu e quais conexoes sao o mesmo aparelho.
/// Entra so na hora de mostrar: a leitura, o cache e o "Enviar um aparelho" seguem com o original.
/// </summary>
public static class MyDevices
{
    /// <summary>Junta os pares declarados numa linha (a conexao em uso, sempre com a chave do dongle) e troca os nomes.</summary>
    public static List<DeviceEntry> Apply(IEnumerable<DeviceEntry> devices, Settings settings)
    {
        var list = devices.ToList();
        foreach (var link in settings.DeviceLinks.Where(l => l.Joined))
        {
            var pair = list.Where(d => link.Has(d.Key)).ToList();
            if (pair.Count == 0) continue;
            var inUse = pair.OrderByDescending(d => d.ShowsBattery).ThenByDescending(d => d.IsConnected).ThenByDescending(LastSpoke).First();
            string name = pair.FirstOrDefault(d => d.Key.Equals(link.Dongle, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? link.Name;
            list.RemoveAll(d => link.Has(d.Key));
            list.Add(inUse with { Key = link.Dongle, DisplayName = name });
        }
        return list.Select(d => settings.DeviceNames.TryGetValue(d.Key, out var own) ? d with { DisplayName = own, OriginalName = d.DisplayName } : d).ToList();
    }

    /// <summary>O dongle fica plugado com o mouse no Bluetooth: a conexao em uso e' a que deu valor por ultimo.</summary>
    private static DateTime LastSpoke(DeviceEntry d) =>
        d.Reading.Status is ReadingStatus.Ok or ReadingStatus.Charging ? d.Reading.EffectiveObservedUtc : d.Cache?.TimestampUtc ?? DateTime.MinValue;

    /// <summary>O proximo par a perguntar: um no dongle e outro do mesmo tipo no Bluetooth, os dois com bateria, sem resposta ainda. Nunca junta sozinho.</summary>
    public static (DeviceLink Link, DeviceKind Kind, string DongleName, string BluetoothName)? Question(IEnumerable<DeviceEntry> devices, Settings settings)
    {
        var free = devices.Where(d => d.ShowsBattery && d.Kind != DeviceKind.Generic && !settings.DeviceLinks.Any(l => l.Joined && l.Has(d.Key))).ToList();
        foreach (var d in free.Where(d => d.Origin == "Dongle"))
            foreach (var b in free.Where(b => b.Kind == d.Kind && b.Key.StartsWith("bt:", StringComparison.OrdinalIgnoreCase)))
                if (!settings.DeviceLinks.Any(l => l.Has(d.Key) && l.Has(b.Key)))
                    return (new DeviceLink { Dongle = d.Key, Bluetooth = b.Key, Name = d.OriginalName ?? d.DisplayName }, d.Kind, d.DisplayName, b.DisplayName);
        return null;
    }

    /// <summary>Guarda a resposta; um aparelho so pode estar junto com um outro.</summary>
    public static void Answer(Settings settings, DeviceLink link, bool joined)
    {
        if (!settings.DeviceLinks.Contains(link)) settings.DeviceLinks.Add(link);
        if (joined)
        {
            foreach (var other in settings.DeviceLinks.Where(l => l.Has(link.Dongle) || l.Has(link.Bluetooth))) other.Joined = false;
            // So o Bluetooth tinha nome dado: a linha unica fica com ele.
            if (settings.DeviceNames.TryGetValue(link.Bluetooth, out var own)) settings.DeviceNames.TryAdd(link.Dongle, own);
        }
        // Separou: o nome copiado ao juntar sai, senao as duas linhas ficariam iguais.
        else if (link.Joined && settings.DeviceNames.TryGetValue(link.Bluetooth, out var own) && settings.DeviceNames.GetValueOrDefault(link.Dongle) == own)
            settings.DeviceNames.Remove(link.Dongle);
        link.Joined = joined;
    }

    /// <summary>Em branco, ou igual ao original, volta ao nome original.</summary>
    public static void Rename(Settings settings, string key, string original, string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0 || typed == original) settings.DeviceNames.Remove(key);
        else settings.DeviceNames[key] = typed;
    }
}
