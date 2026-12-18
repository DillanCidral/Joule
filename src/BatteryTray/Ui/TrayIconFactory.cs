using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BatteryTray.Ui;

/// <summary>
/// Icone da bandeja "Brasa" (pagina aprovada em 2026-11-10,
/// https://claude.ai/artifact/EcDQAWtAJaq6skqmhzCrLp), desenhado em tempo de
/// execucao na grade de 32. Nao mostra porcentagem (ninguem le o numero ali;
/// ele fica na dica e no painel), so o estado, e cada estado muda de forma:
/// tudo bem = a barra de luz da logo, acesa e sumindo na ponta; bateria baixa
/// = pilula apagada com um trecho vermelho curto; lendo = tres pontos; sem
/// valor = so o contorno. O contorno escuro (halo) segura a leitura sobre
/// qualquer papel de parede com a barra transparente.
/// </summary>
public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    private static readonly Color Low = Color.FromArgb(0xF0, 0x45, 0x3A);
    private static readonly Color Ember = Color.FromArgb(0xFF, 0xC2, 0x1F); // amarelo do icone final
    private static readonly Color EmberLight = Color.FromArgb(0xFF, 0xE3, 0x8A); // miolo
    private static readonly Color Full = Color.FromArgb(0xC8, 0xE0, 0x5A); // lima da identidade: 100% carregando
    private static readonly Color FullLight = Color.FromArgb(0xE6, 0xF2, 0xAE);

    /// <param name="percent">O mais fraco entre os que tem numero; null = sem valor.</param>
    /// <param name="reading">Leitura em curso: tres pontos.</param>
    /// <param name="season">Tema de Natal ("noite", "pisca" ou ""): enfeite so no estado normal; bateria baixa, lendo e sem valor ficam sem.</param>
    /// <param name="frame">Quadro da animacao curta do enfeite (0 a <see cref="Frames"/>-1); -1 = parado.</param>
    public static Icon Create(int? percent, int lowThreshold, bool reading = false, bool full = false, string season = "", int frame = -1)
    {
        bool lightBar = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme") == 1;
        Color glyph = lightBar ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
        Color halo = lightBar ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(140, 0, 0, 0);
        Color box = lightBar ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(56, 255, 255, 255);

        // Desenha no tamanho que a bandeja usa (16 a 100%, 20 a 125%...), a
        // partir da grade de 32: sem reescala borrada do Windows.
        int size = Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size / 32f, size / 32f);

            if (reading)
            {
                Fill(g, box, Pill(2, 9.5f, 28, 13));
                foreach (var (x, alpha) in new[] { (9f, 255), (16f, 191), (23f, 128) })
                    using (var dot = new SolidBrush(Color.FromArgb(alpha, Ember))) g.FillEllipse(dot, x - 2.2f, 13.8f, 4.4f, 4.4f);
            }
            else if (percent is null)
            {
                using var outline = Pill(3, 10.5f, 26, 11);
                using var pen = new Pen(glyph, 2);
                g.DrawPath(pen, outline);
            }
            else if (percent < lowThreshold)
            {
                Fill(g, box, Pill(2, 9.5f, 28, 13));
                Fill(g, Low, Pill(4.5f, 12, 11, 8));
            }
            else
            {
                Fill(g, halo, Pill(0.75f, 8.25f, 30.5f, 15.5f));
                using var pill = Pill(2, 9.5f, 28, 13);
                // A ponta some como na logo: clara no comeco, amarela a 30%, quase transparente no fim.
                Color main = full ? Full : Ember, light = full ? FullLight : EmberLight;
                using var brush = new LinearGradientBrush(new RectangleF(2, 9.5f, 28, 13), main, main, LinearGradientMode.Horizontal)
                {
                    InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { light, main, Color.FromArgb(51, main) },
                        Positions = new[] { 0f, 0.3f, 1f },
                    },
                };
                g.FillPath(brush, pill);
                Decorate(g, season, frame);
            }

            if (AppInfo.IsTest)
            {
                // Canal de teste: ponto violeta no canto, com o halo da barra.
                using var haloDot = new SolidBrush(lightBar ? Color.FromArgb(204, 255, 255, 255) : Color.FromArgb(153, 0, 0, 0));
                using var testDot = new SolidBrush(Color.FromArgb(0xB5, 0x7B, 0xFF));
                g.FillEllipse(haloDot, 20, 0, 12, 12);
                g.FillEllipse(testDot, 22, 2, 8, 8);
            }
        }

        IntPtr handle = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// <summary>Quadros da animacao do enfeite (a 110 ms, ~1,5 s).</summary>
    public const int Frames = 14;

    private static readonly Color[] Bulbs = { Color.FromArgb(0xFF, 0x5A, 0x5F), Color.FromArgb(0x3D, 0xD6, 0x8C), Color.FromArgb(0xFF, 0xC9, 0x4D) };

    /// <summary>
    /// Enfeite do Natal (mostra aprovada em 2026-12-08, https://claude.ai/artifact/5bQGxhVL3a8ZoY1N1eUzYf):
    /// neve em cima da pilula, com tres flocos caindo na animacao (Noite); fio com tres lampadas que acendem
    /// uma a uma e piscam duas vezes (Pisca).
    /// </summary>
    private static void Decorate(Graphics g, string season, int frame)
    {
        if (season == "noite")
        {
            using var snow = new SolidBrush(Color.White);
            using var cap = new GraphicsPath();
            cap.AddBezier(3.6f, 10.4f, 3.8f, 7.6f, 6.8f, 6.6f, 9f, 7.5f);
            cap.AddBezier(9f, 7.5f, 10.6f, 6.3f, 13.6f, 6.3f, 15.2f, 7.9f);
            cap.AddBezier(15.2f, 7.9f, 16.6f, 8.1f, 17.2f, 9f, 17.2f, 10.1f);
            cap.CloseFigure();
            g.FillPath(snow, cap);
            if (frame < 0) return;
            foreach (var (x, y, start) in new[] { (9f, 0f, 0), (20f, 1f, 2), (26f, -1f, 4) })
            {
                float k = (frame - start) / 10f; // cada floco cai em 10 quadros, um depois do outro
                if (k is < 0 or > 1) continue;
                using var flake = new SolidBrush(Color.FromArgb((int)(255 * (k < 0.25f ? k / 0.25f : (1 - k) / 0.75f)), Color.White));
                g.FillEllipse(flake, x - 1.4f, y - 3 + k * 9 - 1.4f, 2.8f, 2.8f);
            }
        }
        else if (season == "pisca")
        {
            // Fio M1 3.5 Q7 7.5 12 5.2 T23 3.8 da mostra, em curvas cubicas (o GDI+ nao tem a quadratica).
            using var wire = new Pen(Color.FromArgb(0x8A, 0x8A, 0x8A), 0.8f);
            g.DrawBezier(wire, 1f, 3.5f, 5f, 6.17f, 8.67f, 6.73f, 12f, 5.2f);
            g.DrawBezier(wire, 12f, 5.2f, 15.33f, 3.67f, 19f, 3.2f, 23f, 3.8f);
            foreach (var (x, y, i) in new[] { (5.5f, 6.8f, 0), (11.5f, 7.4f, 1), (17.5f, 6.6f, 2) })
            {
                bool on = frame < 0 || (frame >= i && frame != 5 + i && frame != 7 + i); // acende em sequencia, pisca duas vezes
                using var bulb = new SolidBrush(Color.FromArgb(on ? 255 : 70, Bulbs[i]));
                g.FillEllipse(bulb, x - 2, y - 2.5f, 4, 5);
            }
        }
    }

    private static void Fill(Graphics g, Color color, GraphicsPath path)
    {
        using (path)
        using (var brush = new SolidBrush(color))
            g.FillPath(brush, path);
    }

    /// <summary>Pilula deitada: as pontas sao meias-voltas da altura.</summary>
    private static GraphicsPath Pill(float x, float y, float w, float h)
    {
        var path = new GraphicsPath();
        path.AddArc(x, y, h, h, 90, 180);
        path.AddArc(x + w - h, y, h, h, 270, 180);
        path.CloseFigure();
        return path;
    }

    private static int ReadDword(string path, string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue(name) is int v ? v : 0;
        }
        catch { return 0; }
    }
}
