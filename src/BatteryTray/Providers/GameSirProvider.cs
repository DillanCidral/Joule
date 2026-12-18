using BatteryTray.Core;
using BatteryTray.Interop;

namespace BatteryTray.Providers;

/// <summary>
/// GameSir Cyclone 2 (3537:100B, XInput mode), from two USB captures of GameSir
/// Connect on Windows (issue #175, @StateDusk, 2026-11-18, the app showing 58% and
/// 48%). Caixa C2 of .claude/rules/providers.md.
///
/// Besides the XInput interface the games use, the controller has a HID interface
/// with 64-byte reports. GameSir Connect sends output report 0x0F with F2 in byte 1
/// (the rest zero) once a second; after the first one the controller streams input
/// report 0x12, whose byte 36 is the battery percentage (58 and 48 in the captures;
/// 59 at the start of the first one, which drained to 58). Nothing arrives on that
/// channel before the first 0x0F F2.
///
/// Joule sends 0x0F F2 once per on-demand reading through HidRequest and takes the
/// first 0x12 with a level in 1..100 (a lone 0 showed up once mid-stream: not a
/// level). The XInput interface is not touched. Left out: the 0x0F 04 memory reads
/// GameSir Connect does when it opens, and every configuration command.
/// </summary>
public sealed class GameSirProvider : IBatteryProvider
{
    internal const ushort Vid = 0x3537, Pid = 0x100B;
    private const int ReportLength = 64;
    private const byte OutId = 0x0F, BatteryAsk = 0xF2, StateId = 0x12;
    private const int LevelByte = 36;
    private static readonly TimeSpan AskTimeout = TimeSpan.FromSeconds(1);

    // With report ids the HID buffer starts at the id (64 bytes); without them Windows puts a 0 in front (65).
    private static bool IsTarget(HidCollection c) =>
        c.Vid == Vid && c.Pid == Pid && c.InputLen is 64 or 65 && c.OutputLen is 64 or 65 && HidRequest.CanAsk(c);

    public string Name => "GameSir";

    public IReadOnlyList<(ushort Vid, ushort Pid)> SupportedIds { get; } = new[] { (Vid, Pid) };

    public string LogicalKey(ushort vid, ushort pid) => "gamesir:cyclone2";

    public string DisplayName(ReadContext ctx) => "GameSir Cyclone 2";

    public BatteryReading Read(ReadContext ctx)
    {
        if (!ctx.IsPresent(Vid, Pid))
            return BatteryReading.Disconnected(L.T("controle não está presente", "controller not present"));

        var target = ctx.AllCollections.FirstOrDefault(IsTarget);
        if (target is null)
            return BatteryReading.NoData(L.T("não achei o canal da GameSir no controle", "couldn’t find the controller’s GameSir channel"));

        int shift = target.OutputLen - ReportLength;
        using (var session = HidRequest.Open(new[] { target }))
        {
            if (session?.Ask(target, BuildRequest(shift), r => ParseLevel(r, shift) is not null, AskTimeout) is { } reply)
                return BatteryReading.Percentage(ParseLevel(reply, shift)!.Value, observedUtc: DateTime.UtcNow);
        }

        return BatteryReading.NoData(L.T(
            "o controle não respondeu; a pergunta pode estar sem permissão ou o GameSir Connect pode estar usando o canal",
            "the controller didn’t answer; the request may not be permitted, or GameSir Connect may be holding the channel"));
    }

    internal static byte[] BuildRequest(int shift) =>
        shift == 0 ? new byte[] { OutId, BatteryAsk } : new byte[] { 0, OutId, BatteryAsk };

    /// <summary>Level 1-100 from a 0x12 report; null for any other report, a 0 or a value above 100.</summary>
    internal static int? ParseLevel(byte[] r, int shift) =>
        r.Length > shift + LevelByte && r[shift] == StateId && r[shift + LevelByte] is >= 1 and <= 100 ? r[shift + LevelByte] : null;
}
