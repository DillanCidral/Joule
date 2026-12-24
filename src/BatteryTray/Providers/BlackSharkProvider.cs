using BatteryTray.Core;
using BatteryTray.Interop;

namespace BatteryTray.Providers;

/// <summary>
/// Razer BlackShark V3 (dongle 2.4 GHz, 1532:057A). SOMENTE LEITURA.
///
/// Formato (relatorio 0x02 de 64 bytes, colecao 0xFF14), conferido numa captura
/// passiva real com o fone em 35%:
///   02 02 60 00 00 00 05 00 00 80 21 01 01 &lt;bat&gt; ...
///   [10] classe 0x21 (bateria)  [11] 01 resposta  [12] 01 argumento  [13] percentual direto
/// O fone manda este relatorio sozinho ao ligar/desligar; entre uma leitura e outra o
/// Joule so escuta. Em cada leitura sob demanda faz UMA pergunta pela porta do
/// HidRequest (sujeita a licenca da marca e a "So escutar"). O resto do
/// enquadramento bate com o que o openrazer (PR 2794) e o HaloBattery (#367)
/// documentam; so o formato, nenhum codigo copiado.
///
/// BlackShark V3 Pro (standard edition, dongle 1532:0577), added 2026-12-22:
/// same frame and same battery question. It also answers a charging question
/// (class 0x2A, value 1 = cable plugged in), and replies 0xFF when the headset
/// is off. Format from HeadsetControl issue #661; no code copied.
///
/// BlackShark V3 Pro PS (PlayStation edition, dongle 1532:101B), added 2026-12-22:
/// same frame, battery question and 0xFF when off. Source: captures of a real 101B
/// in Diddlik/windows-headset-control, docs/device-research.md; no code copied.
/// The charging question was only confirmed on 0577, so it is not sent here.
/// Both Pro editions also announce a new level by themselves (notice 02).
///
/// PS edition on its USB cable: the wireless link drops and the headset becomes a USB device
/// of its own, 1532:101C (seen on real hardware, 2026-12-22). Present = charging. The level is
/// asked with byte 9 = 00 (no wireless hop), as captured on the PC edition's cable (0576);
/// with no answer the row just says "wired", never a guessed number.
/// </summary>
public sealed class BlackSharkProvider : IBatteryProvider, IPassiveListenerProvider, ICableAndDongleProvider, IDisposable
{
    private const ushort Vid = 0x1532;
    private const byte BatteryClass = 0x21, ChargingClass = 0x2A, HeadsetOff = 0xFF;
    private const byte OverDongle = 0x80, OverCable = 0x00;
    private const ushort VendorUsagePage = 0xFF14;
    private const int ReportLength = 64;

    private static readonly TimeSpan AskTimeout = TimeSpan.FromSeconds(1.5);

    private readonly ushort _pid;
    private readonly string _model;
    private readonly bool _isPro;
    private readonly bool _asksCharging;
    private readonly PassiveReportListener _listener;

    // The headset on its own USB cable (0 / null = this model has no known cable id).
    private readonly ushort _cablePid;
    private readonly PassiveReportListener? _cableListener;
    private DateTime? _cableSinceUtc;
    private DateTime _cableLastSeenUtc;

    // Charging answer of the last on-demand reading, and when it arrived.
    private volatile bool _charging;
    private DateTime _chargingUtc;

    /// <summary>One instance per model: they differ only in USB id, name and what is confirmed for each.</summary>
    private BlackSharkProvider(ushort pid, string model, bool isPro, bool asksCharging, ushort cablePid = 0)
    {
        _pid = pid;
        _model = model;
        _isPro = isPro;
        _asksCharging = asksCharging;
        Name = model.Replace(" ", "");
        _listener = new PassiveReportListener(Name, IsTarget, isPro ? r => ParseHeard(r) : ParsePercent);
        _cablePid = cablePid;
        if (cablePid != 0) _cableListener = new PassiveReportListener(Name + " (cable)", IsCableTarget, r => ParseHeard(r, OverCable));
    }

    public static BlackSharkProvider V3() => new(0x057A, "BlackShark V3", isPro: false, asksCharging: false);
    public static BlackSharkProvider V3Pro() => new(0x0577, "BlackShark V3 Pro", isPro: true, asksCharging: true);
    public static BlackSharkProvider V3ProPs() => new(0x101B, "BlackShark V3 Pro PS", isPro: true, asksCharging: false, cablePid: 0x101C);

    private bool IsTarget(HidCollection c) =>
        c.Vid == Vid && c.Pid == _pid && c.UsagePage == VendorUsagePage && c.InputLen == ReportLength;

    private bool IsCableTarget(HidCollection c) =>
        IsCable(c.Vid, c.Pid) && c.UsagePage == VendorUsagePage && c.InputLen == ReportLength;

    public bool IsCable(ushort vid, ushort pid) => _cablePid != 0 && vid == Vid && pid == _cablePid;

    public string Name { get; }

    public IReadOnlyList<(ushort Vid, ushort Pid)> SupportedIds =>
        _cablePid == 0 ? new[] { (Vid, _pid) } : new[] { (Vid, _pid), (Vid, _cablePid) };

    public string LogicalKey(ushort vid, ushort pid) => $"razer:{_model.ToLowerInvariant()}";

    public string DisplayName(ReadContext ctx) => $"Razer {_model}";

    public void EnsureListening(IReadOnlyList<HidCollection> collections)
    {
        _listener.Ensure(collections);
        _cableListener?.Ensure(collections);
    }

    public void StopListening()
    {
        _listener.Stop();
        _cableListener?.Stop();
    }

    public bool IsListening => _listener.IsListening || _cableListener?.IsListening == true;

    public event Action? ValueChanged
    {
        add { _listener.ValueChanged += value; if (_cableListener is not null) _cableListener.ValueChanged += value; }
        remove { _listener.ValueChanged -= value; if (_cableListener is not null) _cableListener.ValueChanged -= value; }
    }

    public void Dispose() => StopListening();

    public BatteryReading Read(ReadContext ctx)
    {
        if (_cablePid != 0 && ctx.IsPresent(Vid, _cablePid)) return ReadCable(ctx);
        _cableSinceUtc = null;

        if (!ctx.IsPresent(Vid, _pid))
            return BatteryReading.Disconnected(L.T("dongle do BlackShark V3 nao esta presente", "BlackShark V3 dongle not present"));

        if (!ctx.Settings.PassiveListenersEnabled)
            return BatteryReading.NoData(L.T("escuta passiva desligada", "passive listening off"));

        try
        {
            EnsureListening(ctx.AllCollections);
        }
        catch (Exception ex)
        {
            Log.Error("BlackShark.Ensure", ex);
            return BatteryReading.Error(ex.Message);
        }

        // Uma pergunta por leitura (nunca em laco: o autor do driver do openrazer relata que
        // pergunta frequente reinicia o fone). Sem licenca ou em "So escutar", Ask devolve null
        // e vale o que o listener ja viu.
        if (ctx.AllCollections.FirstOrDefault(IsTarget) is { } target)
        {
            using var session = HidRequest.Open(new[] { target });
            var reply = session?.Ask(target, BuildRequest(BatteryClass), r => IsReply(r, BatteryClass), AskTimeout);
            if (reply is not null && _isPro && reply[13] == HeadsetOff)
                return BatteryReading.NoData(L.T("fone desligado ou longe do receptor; ligue e atualize", "headset off or far from the receiver; turn it on and refresh"));
            if (reply is not null && ParsePercent(reply) is int asked)
            {
                // The second question only leaves after the first one was answered.
                if (_asksCharging)
                {
                    var charge = session!.Ask(target, BuildRequest(ChargingClass), r => IsReply(r, ChargingClass), AskTimeout);
                    _charging = charge is not null && charge[13] == 1;
                    _chargingUtc = DateTime.UtcNow;
                }
                return BatteryReading.Percentage(asked, observedUtc: DateTime.UtcNow, chargeText: ChargeText);
            }
        }

        // A level heard before the last charge is no longer true.
        if (_listener.Last is { } last && last.SeenUtc > _cableLastSeenUtc)
        {
            // The listener also hears the answer to our own question, and that triggers a live repaint
            // with no questions allowed: keep the charging answer that came with that same value.
            bool sameReading = (last.SeenUtc - _chargingUtc).Duration() < TimeSpan.FromSeconds(5);
            return BatteryReading.Percentage(last.Percent, observedUtc: last.SeenUtc, chargeText: sameReading ? ChargeText : null);
        }

        return BatteryReading.NoData(_listener.IsListening
            ? L.T("o valor chega quando o fone ou o Synapse trocar a bateria; ligue o fone", "the value arrives when the headset or Synapse reports battery; switch the headset on")
            : L.T("nao foi possivel abrir a colecao 0xFF14 para escuta", "couldn’t open collection 0xFF14 to listen"));
    }

    /// <summary>The headset is plugged into this PC: it is charging, and the dongle can no longer reach it.</summary>
    private BatteryReading ReadCable(ReadContext ctx)
    {
        var now = DateTime.UtcNow;
        _cableSinceUtc ??= now;
        _cableLastSeenUtc = now;

        if (ctx.Settings.PassiveListenersEnabled)
        {
            try { EnsureListening(ctx.AllCollections); }
            catch (Exception ex) { Log.Error("BlackShark.Cable", ex); }
        }

        if (ctx.AllCollections.FirstOrDefault(IsCableTarget) is { } target)
        {
            using var session = HidRequest.Open(new[] { target });
            var reply = session?.Ask(target, BuildRequest(BatteryClass, OverCable), r => IsReply(r, BatteryClass, OverCable), AskTimeout);
            if (reply is not null && reply[13] <= 100)
                return BatteryReading.Percentage(reply[13], observedUtc: DateTime.UtcNow, chargeText: L.T("carregando", "charging"));
        }

        // Only what was heard since this cable was plugged in.
        if (_cableListener?.Last is { } last && last.SeenUtc >= _cableSinceUtc)
            return BatteryReading.Percentage(last.Percent, observedUtc: last.SeenUtc, chargeText: L.T("carregando", "charging"));
        return BatteryReading.Charging();
    }

    private string? ChargeText => _charging ? L.T("carregando", "charging") : null;

    /// <summary>
    /// Pergunta de bateria: 02 00 60 00 00 00 04 00 00 80 21 00 00 .. [62]=XOR dos bytes 0..61.
    /// Conferida em aparelho real: uma pergunta, uma resposta 21 01 01 &lt;bat&gt;.
    /// </summary>
    internal static byte[] BuildRequest(byte question = BatteryClass, byte to = OverDongle)
    {
        var r = new byte[ReportLength];
        r[0] = 0x02; r[2] = 0x60; r[6] = 0x04; r[9] = to; r[10] = question;
        for (int i = 0; i < 62; i++) r[62] ^= r[i];
        return r;
    }

    /// <summary>The headset's (0x80, or 0x00 on the cable) answer (01) to this question, with one value in [13]. Skips the notices (02) it sends by itself.</summary>
    internal static bool IsReply(byte[] r, byte question, byte from = OverDongle) =>
        r.Length >= ReportLength && r[0] == 0x02 && r[9] == from && r[10] == question && r[11] == 0x01 && r[12] == 0x01;

    /// <summary>
    /// What the Pro listener accepts: an answer (01) or the headset's own notice of a new level (02).
    /// Over the dongle, only from the headset (0x80): the dongle itself (0x00) sends a battery notice of its own, which is not this.
    /// </summary>
    internal static int? ParseHeard(byte[] r, byte from = OverDongle) =>
        r.Length >= ReportLength && r[0] == 0x02 && r[9] == from && r[10] == BatteryClass
        && r[11] is 0x01 or 0x02 && r[12] == 0x01 && r[13] <= 100 ? r[13] : null;

    /// <summary>Relatorio 02, classe 0x21, resposta (01), um argumento, percentual &lt;= 100; senao null.</summary>
    internal static int? ParsePercent(byte[] r)
    {
        if (r.Length < ReportLength) return null;
        if (r[0] != 0x02 || r[10] != BatteryClass || r[11] != 0x01 || r[12] != 0x01) return null;
        return r[13] <= 100 ? r[13] : null;
    }
}
