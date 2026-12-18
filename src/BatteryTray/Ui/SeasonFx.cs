using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace BatteryTray.Ui;

/// <summary>
/// Enfeites do tema de Natal (mostra aprovada em 2026-12-08:
/// https://claude.ai/artifact/5bQGxhVL3a8ZoY1N1eUzYf). Noite de Natal: neve por
/// cima do painel inteiro e estrela no lugar do ponto do nome; Pisca-pisca: fio de
/// luzes no topo. Leve: os enfeites do painel existem so com a lista aberta (Clear
/// fora dela), rodam a 30 quadros (luzes a 20) em vez dos 60 do WPF, e sem
/// movimento (Theme.SeasonMotion) ficam parados.
/// (Corrigido em 2026-12-08, teste do Dillan: neve refeita, estrela na linha do
/// texto, sem lampadinha no nome e sem enfeite na alca do widget.)
/// </summary>
public static class SeasonFx
{
    private static readonly Color[] Bulbs = { Rgb(0xFF5A5F), Rgb(0x3DD68C), Rgb(0xFFC94D), Rgb(0x8FD3FF) };
    public static readonly Geometry Star = Frozen(Geometry.Parse("M5 0L6.4 3.3 10 3.6 7.3 5.9 8.1 9.5 5 7.6 1.9 9.5 2.7 5.9 0 3.6 3.6 3.3Z"));

    // ---------------- painel ----------------

    /// <summary>Monta os enfeites na camada; ao abrir, a neve aparece ja caindo e as luzes acendem uma a uma.</summary>
    public static void Fill(Canvas c, string season, bool motion)
    {
        Clear(c);
        if (season == "noite") Snow(c, motion);
        else if (season == "pisca") Lights(c, motion);
    }

    /// <summary>Tira os enfeites e para as animacoes deles: fora da tela o relogio da animacao seguia rodando ate a coleta de lixo completa (auditoria de 2026-12-08).</summary>
    public static void Clear(Canvas c)
    {
        foreach (UIElement e in c.Children)
        {
            e.BeginAnimation(UIElement.OpacityProperty, null);
            if (e.RenderTransform is not TransformGroup g) continue;
            foreach (var t in g.Children.OfType<TranslateTransform>())
            {
                t.BeginAnimation(TranslateTransform.XProperty, null);
                t.BeginAnimation(TranslateTransform.YProperty, null);
            }
        }
        c.Children.Clear();
        c.Tag = null;
    }

    // Um floco: tamanho, velocidade (px/s; 0 = parado, sem animacao) e o quanto o vento o leva de lado numa descida.
    private sealed record Flake(TranslateTransform Fall, double Size, double Speed, double Wind);

    /// <summary>
    /// Neve em tres planos, como se ve de uma janela: longe (55%, pequena, apagada e lenta), no meio (35%) e
    /// perto (10%, maior e mais rapida). Flocos de borda suave, cada um com velocidade, balanco e vento proprios,
    /// espalhados pela queda desde o primeiro quadro.
    /// </summary>
    private static void Snow(Canvas c, bool motion)
    {
        double w = c.ActualWidth > 0 ? c.ActualWidth : 360, h = c.ActualHeight > 0 ? c.ActualHeight : 520;
        var rnd = new Random();
        var soft = SoftDot(Theme.IsDark ? Colors.White : Rgb(0x8FA9BF));
        int n = (int)Math.Clamp(w * h / 3800, 8, 70); // painel ~47; a miniatura da tela de escolha, 8
        var flakes = new List<Flake>(n);
        for (int i = 0; i < n; i++)
        {
            double d = rnd.NextDouble();
            var (size, opacity, speed, sway) =
                d < 0.55 ? (Lerp(rnd, 1.6, 2.4), Lerp(rnd, 0.35, 0.55), Lerp(rnd, 16, 24), Lerp(rnd, 3, 6)) :
                d < 0.90 ? (Lerp(rnd, 2.6, 3.6), Lerp(rnd, 0.6, 0.8), Lerp(rnd, 28, 40), Lerp(rnd, 6, 10)) :
                           (Lerp(rnd, 4.2, 5.6), Lerp(rnd, 0.75, 0.9), Lerp(rnd, 48, 64), Lerp(rnd, 10, 15));
            var flake = new Ellipse { Width = size, Height = size, Fill = soft, Opacity = opacity };
            var swing = new TranslateTransform();
            var fall = new TranslateTransform();
            flake.RenderTransform = new TransformGroup { Children = { swing, fall } };
            Canvas.SetLeft(flake, Lerp(rnd, -14, w));
            c.Children.Add(flake);
            if (!motion)
            {
                fall.Y = rnd.NextDouble() * h; // parada: espalhada, como um desenho
                flakes.Add(new Flake(fall, size, 0, 0));
                continue;
            }
            var f = new Flake(fall, size, speed, Lerp(rnd, 4, 18));
            flakes.Add(f);
            Drop(f, h, rnd.NextDouble());
            double period = Lerp(rnd, 2.4, 4.8);
            var sw = new DoubleAnimation(-sway / 2, sway / 2, TimeSpan.FromSeconds(period))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Sine,
                BeginTime = TimeSpan.FromSeconds(-rnd.NextDouble() * period * 2),
            };
            Timeline.SetDesiredFrameRate(sw, 30);
            swing.BeginAnimation(TranslateTransform.XProperty, sw);
        }
        c.Tag = flakes;
        c.SizeChanged -= Resized;
        c.SizeChanged += Resized;
        if (motion) Motion.Run(c, UIElement.OpacityProperty, 0, 1, 500, Motion.Out);
    }

    /// <summary>Queda do topo ao fim da camada, na velocidade do floco, comecando na fracao <paramref name="at"/> do caminho (0 = topo).</summary>
    private static void Drop(Flake f, double h, double at)
    {
        double from = -f.Size - 2, to = h + 2, secs = (to - from) / f.Speed;
        var begin = TimeSpan.FromSeconds(-at * secs); // negativo: como se tivesse comecado antes
        var y = new DoubleAnimation(from, to, TimeSpan.FromSeconds(secs)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
        var x = new DoubleAnimation(0, f.Wind, TimeSpan.FromSeconds(secs)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
        Timeline.SetDesiredFrameRate(y, 30);
        Timeline.SetDesiredFrameRate(x, 30);
        f.Fall.BeginAnimation(TranslateTransform.YProperty, y);
        f.Fall.BeginAnimation(TranslateTransform.XProperty, x);
    }

    /// <summary>O painel mudou de altura ("mostrar outros"): cada floco continua de onde esta, agora ate o novo fim; parada, a neve se espalha na altura nova.</summary>
    private static void Resized(object sender, SizeChangedEventArgs e)
    {
        if (!e.HeightChanged || sender is not Canvas { Tag: List<Flake> flakes }) return;
        double h = e.NewSize.Height, old = e.PreviousSize.Height;
        foreach (var f in flakes)
        {
            if (f.Speed == 0)
            {
                if (old > 0) f.Fall.Y *= h / old;
                continue;
            }
            double from = -f.Size - 2;
            Drop(f, h, Math.Clamp((f.Fall.Y - from) / (h + 2 - from), 0, 1));
        }
    }

    /// <summary>Fio com 8 lampadas penduradas na vertical: 4 arcos iguais, lampadas em t=0,3 e t=0,7 de cada arco.</summary>
    private static void Lights(Canvas c, bool motion)
    {
        double w = c.ActualWidth > 0 ? c.ActualWidth : 360, k = w / 360;
        var wireBrush = (Brush)Application.Current.Resources["Text.Tertiary"];
        var fig = new PathFigure { StartPoint = new Point(0, 5) };
        for (int s = 0; s < 4; s++) fig.Segments.Add(new QuadraticBezierSegment(new Point((s * 90 + 45) * k, 22), new Point((s * 90 + 90) * k, 5), true));
        c.Children.Add(new Path { Data = new PathGeometry(new[] { fig }), Stroke = wireBrush, StrokeThickness = 1, Opacity = 0.75 });

        static double Q(double t, double a, double ctl, double b) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * ctl + t * t * b;
        for (int i = 0; i < 8; i++)
        {
            int s = i / 2;
            double t = i % 2 == 0 ? 0.3 : 0.7, x = Q(t, s * 90, s * 90 + 45, s * 90 + 90) * k, y = Q(t, 5, 22, 5);
            var cap = new Rectangle { Width = 3.2, Height = 3.4, RadiusX = 0.7, RadiusY = 0.7, Fill = wireBrush };
            Canvas.SetLeft(cap, x - 1.6);
            Canvas.SetTop(cap, y - 0.5);
            c.Children.Add(cap);
            var bulb = Bulb(Bulbs[i % 4], 6.4, 9.2);
            Canvas.SetLeft(bulb, x - 3.2);
            Canvas.SetTop(bulb, y + 2.8);
            c.Children.Add(bulb);
            if (motion) LightUp(bulb, i * 0.09, (i * 1.13) % 2.6);
        }
    }

    /// <summary>Acende (280 ms, depois de <paramref name="delay"/>) e passa a piscar devagar, cada uma no seu tempo.</summary>
    private static void LightUp(UIElement bulb, double delay, double offset)
    {
        bulb.Opacity = 0;
        var on = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { BeginTime = TimeSpan.FromSeconds(delay) };
        on.Completed += (_, _) =>
        {
            var tw = new DoubleAnimation(1, 0.38, TimeSpan.FromSeconds(2.6)) { BeginTime = TimeSpan.FromSeconds(offset % 1.3), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Sine };
            Timeline.SetDesiredFrameRate(tw, 20);
            bulb.BeginAnimation(UIElement.OpacityProperty, tw);
        };
        Timeline.SetDesiredFrameRate(on, 30);
        bulb.BeginAnimation(UIElement.OpacityProperty, on);
    }

    /// <summary>Nome do painel na Noite de Natal: a estrela entra girando no lugar do ponto.</summary>
    public static void Brand(UIElement star, string season, bool motion)
    {
        star.Visibility = season == "noite" ? Visibility.Visible : Visibility.Collapsed;
        if (!motion || season != "noite") return;
        var turn = new RotateTransform(-120);
        var grow = new ScaleTransform(0, 0);
        star.RenderTransform = new TransformGroup { Children = { grow, turn } };
        Motion.Run(turn, RotateTransform.AngleProperty, -120, 0, 600, Motion.Out, delayMs: 150);
        Motion.Run(grow, ScaleTransform.ScaleXProperty, 0, 1, 600, Pop, delayMs: 150);
        Motion.Run(grow, ScaleTransform.ScaleYProperty, 0, 1, 600, Pop, delayMs: 150);
    }

    // ---------------- comum ----------------

    private static Ellipse Bulb(Color c, double w, double h) => new()
    {
        Width = w,
        Height = h,
        Fill = Frozen(new SolidColorBrush(c)),
        Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 6, Color = c, Opacity = 0.9 },
    };

    /// <summary>Ponto de borda suave: cheio no meio, some na borda.</summary>
    private static Brush SoftDot(Color c)
    {
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(c, 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0xD0, c.R, c.G, c.B), 0.45));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        return Frozen(g);
    }

    private static double Lerp(Random r, double a, double b) => a + r.NextDouble() * (b - a);

    private static readonly IEasingFunction Sine = Freeze(new SineEase { EasingMode = EasingMode.EaseInOut });
    private static readonly IEasingFunction Pop = Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });

    private static IEasingFunction Freeze(EasingFunctionBase e) { e.Freeze(); return e; }
    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
}
