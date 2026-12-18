namespace BatteryTray.Core;

/// <summary>
/// Contas de cor da aparencia (cor de destaque escolhida, 2026-12-08), sem WPF:
/// o selftest do diag roda sem ele.
/// </summary>
public static class Look
{
    /// <summary>Paleta da cor de destaque: a mesma da alca do widget, sem o amarelo (e' o do Joule) e os cinzas.</summary>
    public static readonly string[] Palette = { "#FF5C5C", "#FF8A3D", "#6EE7A0", "#2DD4BF", "#4CC2FF", "#7C8CFF", "#C084FC", "#F472B6" };

    /// <summary>
    /// Tema de Natal em uso: "noite", "pisca" ou "" (desligado, ou fora de dezembro). Em 1/1 volta sozinho
    /// ao visual de antes, sem mexer na configuracao: quem desligou continua desligado no ano seguinte.
    /// </summary>
    public static string Season(string setting, DateTime today) => SeasonOffered(today) && setting is "noite" or "pisca" ? setting : "";

    /// <summary>A escolha do Natal (tela depois de atualizar, linhas em Aparencia) so aparece em dezembro.</summary>
    public static bool SeasonOffered(DateTime today) => today.Month == 12;

    /// <summary>Destaque como texto no tema claro: escurece a cor ate 4,5:1 sobre o fundo #F3F3F3, como o #826313 faz com o amarelo.</summary>
    public static string Readable(string hex)
    {
        var (r, g, b) = Rgb(hex);
        for (int i = 0; i <= 20; i++)
        {
            double k = 1 - i / 20.0;
            (int R, int G, int B) m = ((int)Math.Round(r * k), (int)Math.Round(g * k), (int)Math.Round(b * k));
            if (Contrast(m, (0xF3, 0xF3, 0xF3)) >= 4.5) return $"#{m.R:X2}{m.G:X2}{m.B:X2}";
        }
        return "#000000";
    }

    /// <summary>Texto preto ou branco em cima da cor (botao de destaque): o que tiver mais contraste.</summary>
    public static bool DarkText(string hex) => Contrast(Rgb(hex), (0, 0, 0)) >= Contrast(Rgb(hex), (255, 255, 255));

    public static double Contrast((int R, int G, int B) a, (int R, int G, int B) b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static (int R, int G, int B) Rgb(string hex) =>
        (Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16));

    // Luminancia relativa do WCAG.
    private static double Luminance((int R, int G, int B) c)
    {
        static double Lin(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
