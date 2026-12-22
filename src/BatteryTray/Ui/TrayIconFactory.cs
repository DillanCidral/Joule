using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace BatteryTray.Ui;

/// <summary>
/// Icone da bandeja "Brasa" (pagina aprovada em 2026-11-10,
/// https://claude.ai/artifact/EcDQAWtAJaq6skqmhzCrLp), desenhado em tempo de
/// execucao via WPF (sem System.Drawing/GDI+) na grade de 32. Nao mostra
/// porcentagem, so o estado, e cada estado muda de forma: tudo bem = barra de
/// luz da logo acesa e sumindo na ponta; bateria baixa = pilula apagada com um
/// trecho vermelho curto; lendo = tres pontos; sem valor = so o contorno.
/// </summary>
public static class TrayIconFactory
{
    private const int SM_CXSMICON = 49;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public bool IsIcon;
        public int XHotspot, YHotspot;
        public IntPtr MaskBitmap, ColorBitmap;
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateIconIndirect(ref IconInfo info);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool DestroyIcon(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, byte[] bits);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);

    private static readonly Color Low = Color.FromRgb(0xF0, 0x45, 0x3A);
    private static readonly Color Ember = Color.FromRgb(0xFF, 0xC2, 0x1F); // amarelo do icone final
    private static readonly Color EmberLight = Color.FromRgb(0xFF, 0xE3, 0x8A); // miolo
    private static readonly Color Full = Color.FromRgb(0xC8, 0xE0, 0x5A); // lima da identidade: 100% carregando
    private static readonly Color FullLight = Color.FromRgb(0xE6, 0xF2, 0xAE);
    private static readonly Color[] Bulbs = { Color.FromRgb(0xFF, 0x5A, 0x5F), Color.FromRgb(0x3D, 0xD6, 0x8C), Color.FromRgb(0xFF, 0xC9, 0x4D) };

    /// <summary>Quadros da animacao do enfeite (a 110 ms, ~1,5 s).</summary>
    public const int Frames = 14;

    /// <summary>Le se a barra de tarefas do Windows esta no tema claro (passe em Create durante animacoes para nao reler o Registro a cada quadro).</summary>
    public static bool IsLightTaskbar() =>
        ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme") == 1;

    /// <summary>Devolve um HICON (quem chama libera com <see cref="DestroyIcon"/>).</summary>
    public static IntPtr Create(int? percent, int lowThreshold, bool reading = false, bool full = false, string season = "", int frame = -1, bool? lightTaskbar = null)
    {
        bool lightBar = lightTaskbar ?? IsLightTaskbar();
        Color glyph = lightBar ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        Color halo = lightBar ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(140, 0, 0, 0);
        Color box = lightBar ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(56, 255, 255, 255);

        // Desenha no tamanho que a bandeja usa (16 a 100%, 20 a 125%...) a partir da grade de 32.
        int size = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double s = size / 32.0;
            dc.PushTransform(new ScaleTransform(s, s));

            if (reading)
            {
                FillPill(dc, box, 2, 9.5, 28, 13);
                dc.DrawEllipse(BrushOf(Ember), null, new Point(9, 16), 2.2, 2.2);
                dc.DrawEllipse(BrushOf(Color.FromArgb(191, Ember.R, Ember.G, Ember.B)), null, new Point(16, 16), 2.2, 2.2);
                dc.DrawEllipse(BrushOf(Color.FromArgb(128, Ember.R, Ember.G, Ember.B)), null, new Point(23, 16), 2.2, 2.2);
            }
            else if (percent is null)
            {
                var pen = new Pen(BrushOf(glyph), 2);
                pen.Freeze();
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 10.5, 26, 11), 5.5, 5.5);
            }
            else if (percent < lowThreshold)
            {
                FillPill(dc, box, 2, 9.5, 28, 13);
                FillPill(dc, Low, 4.5, 12, 11, 8);
            }
            else
            {
                FillPill(dc, halo, 0.75, 8.25, 30.5, 15.5);
                // A ponta some como na logo: clara no comeco, amarela a 30%, quase transparente no fim.
                Color main = full ? Full : Ember, light = full ? FullLight : EmberLight;
                var grad = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(light, 0.0),
                        new GradientStop(main, 0.3),
                        new GradientStop(Color.FromArgb(51, main.R, main.G, main.B), 1.0),
                    },
                };
                grad.Freeze();
                dc.DrawRoundedRectangle(grad, null, new Rect(2, 9.5, 28, 13), 6.5, 6.5);
                Decorate(dc, season, frame);
            }

            if (AppInfo.IsTest)
            {
                // Canal de teste: ponto violeta no canto, com o halo da barra.
                dc.DrawEllipse(BrushOf(lightBar ? Color.FromArgb(204, 255, 255, 255) : Color.FromArgb(153, 0, 0, 0)), null, new Point(26, 6), 6, 6);
                dc.DrawEllipse(BrushOf(Color.FromRgb(0xB5, 0x7B, 0xFF)), null, new Point(26, 6), 4, 4);
            }

            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        // CreateIconIndirect com DIB BI_RGB espera alfa direto (Bgra32), nao pre-multiplicado (Pbgra32).
        var straight = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
        int stride = size * 4;
        var pixels = new byte[stride * size];
        straight.CopyPixels(pixels, stride, 0);
        return CreateIconFromBgra(pixels, size);
    }

    private static IntPtr CreateIconFromBgra(byte[] pixels, int size)
    {
        var bmi = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = size,
            Height = -size, // top-down: mesma ordem de linhas do CopyPixels
            Planes = 1,
            BitCount = 32,
            Compression = 0, // BI_RGB
        };
        IntPtr colorBmp = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (colorBmp == IntPtr.Zero) return IntPtr.Zero;
        Marshal.Copy(pixels, 0, bits, pixels.Length);

        int maskStride = ((size + 15) / 16) * 2;
        IntPtr maskBmp = CreateBitmap(size, size, 1, 1, new byte[maskStride * size]);
        if (maskBmp == IntPtr.Zero) { DeleteObject(colorBmp); return IntPtr.Zero; }
        try
        {
            var info = new IconInfo { IsIcon = true, MaskBitmap = maskBmp, ColorBitmap = colorBmp };
            return CreateIconIndirect(ref info);
        }
        finally
        {
            if (maskBmp != IntPtr.Zero) DeleteObject(maskBmp);
            DeleteObject(colorBmp);
        }
    }

    /// <summary>
    /// Enfeite do Natal (mostra aprovada em 2026-12-08, https://claude.ai/artifact/5bQGxhVL3a8ZoY1N1eUzYf):
    /// neve em cima da pilula, com tres flocos caindo na animacao (Noite); fio com tres lampadas que acendem
    /// uma a uma e piscam duas vezes (Pisca).
    /// </summary>
    private static void Decorate(DrawingContext dc, string season, int frame)
    {
        if (season == "noite")
        {
            var cap = new StreamGeometry();
            using (var ctx = cap.Open())
            {
                ctx.BeginFigure(new Point(3.6, 10.4), true, true);
                ctx.BezierTo(new Point(3.8, 7.6), new Point(6.8, 6.6), new Point(9, 7.5), true, false);
                ctx.BezierTo(new Point(10.6, 6.3), new Point(13.6, 6.3), new Point(15.2, 7.9), true, false);
                ctx.BezierTo(new Point(16.6, 8.1), new Point(17.2, 9), new Point(17.2, 10.1), true, false);
            }
            cap.Freeze();
            dc.DrawGeometry(Brushes.White, null, cap);
            if (frame < 0) return;
            DrawFlake(dc, 9, 0, frame, 0);
            DrawFlake(dc, 20, 1, frame, 2);
            DrawFlake(dc, 26, -1, frame, 4);
        }
        else if (season == "pisca")
        {
            var wireGeo = new StreamGeometry();
            using (var ctx = wireGeo.Open())
            {
                ctx.BeginFigure(new Point(1, 3.5), false, false);
                ctx.BezierTo(new Point(5, 6.17), new Point(8.67, 6.73), new Point(12, 5.2), true, false);
                ctx.BezierTo(new Point(15.33, 3.67), new Point(19, 3.2), new Point(23, 3.8), true, false);
            }
            wireGeo.Freeze();
            var wire = new Pen(BrushOf(Color.FromRgb(0x8A, 0x8A, 0x8A)), 0.8);
            wire.Freeze();
            dc.DrawGeometry(null, wire, wireGeo);
            DrawBulb(dc, 5.5, 6.8, 0, frame);
            DrawBulb(dc, 11.5, 7.4, 1, frame);
            DrawBulb(dc, 17.5, 6.6, 2, frame);
        }
    }

    private static void DrawFlake(DrawingContext dc, double x, double y, int frame, int start)
    {
        double k = (frame - start) / 10.0;
        if (k is < 0 or > 1) return;
        byte alpha = (byte)(255 * (k < 0.25 ? k / 0.25 : (1 - k) / 0.75));
        dc.DrawEllipse(BrushOf(Color.FromArgb(alpha, 255, 255, 255)), null, new Point(x, y - 3 + k * 9), 1.4, 1.4);
    }

    private static void DrawBulb(DrawingContext dc, double x, double y, int i, int frame)
    {
        bool on = frame < 0 || (frame >= i && frame != 5 + i && frame != 7 + i);
        var c = Bulbs[i];
        dc.DrawEllipse(BrushOf(Color.FromArgb(on ? (byte)255 : (byte)70, c.R, c.G, c.B)), null, new Point(x, y), 2, 2.5);
    }

    private static void FillPill(DrawingContext dc, Color color, double x, double y, double w, double h) =>
        dc.DrawRoundedRectangle(BrushOf(color), null, new Rect(x, y, w, h), h / 2, h / 2);

    private static SolidColorBrush BrushOf(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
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
