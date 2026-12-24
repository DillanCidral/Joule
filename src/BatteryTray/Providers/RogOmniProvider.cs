using BatteryTray.Core;
using BatteryTray.Interop;

namespace BatteryTray.Providers;

/// <summary>
/// ASUS ROG mouse on the ROG Omni Receiver (0B05:1ACE), from two USB captures of
/// Armoury Crate (issue #166, @kutsaltotem, 2026-12-04, ROG Keris Wireless AimPoint,
/// the app showing 62% and 73%). Caixa C2 of .claude/rules/providers.md.
///
/// The receiver has three vendor collections, one per report id (1, 2, 3). Armoury
/// Crate asks the mouse on report 3 (usage page 0xFF01, 64 bytes): `03 12 07`, the
/// same command the ROG Pelta answers on report 0xCC. The reply echoes the three
/// bytes and carries the level in byte 5 (0x3E and 0x49 in the captures).
///
/// One question per on-demand reading through HidRequest. Left out: the `03 12 00 02`
/// Armoury Crate sends first (its reply has no battery). Bytes 6 to 9 of the reply are
/// not understood, so charging is not shown. The receiver does not say which mouse is
/// paired, so the row carries the receiver's name.
/// </summary>
public sealed class RogOmniProvider : IBatteryProvider
{
    internal const ushort Vid = 0x0B05, Pid = 0x1ACE;
    private const ushort MousePage = 0xFF01;
    private const int ReportLength = 64;
    private static readonly TimeSpan AskTimeout = TimeSpan.FromSeconds(1);

    internal static readonly byte[] Request = { 0x03, 0x12, 0x07 };

    private static bool IsTarget(HidCollection c) =>
        c.Vid == Vid && c.Pid == Pid && c.UsagePage == MousePage && c.InputLen >= ReportLength && c.OutputLen >= ReportLength;

    public string Name => "ROG Omni Receiver";

    public IReadOnlyList<(ushort Vid, ushort Pid)> SupportedIds { get; } = new[] { (Vid, Pid) };

    public string LogicalKey(ushort vid, ushort pid) => "asus:rog-omni";

    public string DisplayName(ReadContext ctx) => "ASUS ROG (Omni Receiver)";

    public BatteryReading Read(ReadContext ctx)
    {
        var target = ctx.AllCollections.FirstOrDefault(IsTarget);
        if (target is null)
            return BatteryReading.NoData(L.T("não achei o canal de bateria deste aparelho", "couldn’t find this device’s battery channel"));

        using (var session = HidRequest.Open(new[] { target }))
        {
            if (session?.Ask(target, Request, IsReply, AskTimeout) is { } reply && ParseLevel(reply) is int level)
                return BatteryReading.Percentage(level, observedUtc: DateTime.UtcNow);
        }

        return BatteryReading.NoData(L.T("não respondeu; ligue o aparelho e atualize", "didn’t answer; turn the device on and refresh"));
    }

    internal static bool IsReply(byte[] r) => r.Length >= 7 && r.AsSpan(0, 3).SequenceEqual(Request);

    /// <summary>Level 1-100; null for another reply, the FF AA error of the ROG family, a 0 (no captured reply has it) or a value above 100.</summary>
    internal static int? ParseLevel(byte[] r) => IsReply(r) && r[5] is >= 1 and <= 100 ? r[5] : null;
}
