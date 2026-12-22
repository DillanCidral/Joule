using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace BatteryTray.Ui;

/// <summary>
/// Icone da bandeja direto pelo Shell_NotifyIconW, sem WinForms e sem reflexao:
/// tira ~23 MB do pacote final e ja abre um ContextMenu WPF que segue o tema
/// claro/escuro do Joule. Recria o icone se o explorer.exe reiniciar.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int WM_APP = 0x8000;
    private const int WM_TRAY = WM_APP + 1;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_CONTEXTMENU = 0x007B;
    private const int NIN_BALLOONUSERCLICK = 0x0405;

    private const int NIM_ADD = 0x0;
    private const int NIM_MODIFY = 0x1;
    private const int NIM_DELETE = 0x2;

    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;
    private const uint NIF_INFO = 0x10;

    private const uint NIIF_INFO = 0x01;
    private const uint NIIF_WARNING = 0x02;
    private const uint NIIF_NOSOUND = 0x10;

    private const uint IconId = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier { public int Size; public IntPtr Hwnd; public uint Id; public Guid Item; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(int message, ref NotifyIconData data);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier id, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    private readonly HwndSource _window;
    private readonly uint _taskbarCreated;
    private IntPtr _icon;
    private string _text = "";
    private bool _visible;
    private bool _disposed;

    public ContextMenu? Menu { get; set; }
    public event Action? LeftClicked;
    public event Action? BalloonClicked;

    public TrayIcon()
    {
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        // WS_POPUP + WS_EX_TOOLWINDOW: janela escondida, fora do Alt+Tab e da barra, mas ainda recebe TaskbarCreated.
        _window = new HwndSource(new HwndSourceParameters("JouleTray")
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x80,
            Width = 0,
            Height = 0,
        });
        _window.AddHook(WndProc);
    }

    public IntPtr Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            if (_visible) Modify(NIF_ICON);
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            _text = value.Length > 127 ? value[..127] : value;
            if (_visible) Modify(NIF_TIP);
        }
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value || _disposed) return;
            _visible = value;
            if (value) Add();
            else Delete();
        }
    }

    public void ShowBalloon(string title, string text, bool warning, bool silent)
    {
        if (!_visible || _disposed) return;
        try
        {
            var data = NewData(NIF_INFO);
            data.InfoTitle = title.Length > 63 ? title[..63] : title;
            data.Info = text.Length > 255 ? text[..255] : text;
            data.InfoFlags = (warning ? NIIF_WARNING : NIIF_INFO) | (silent ? NIIF_NOSOUND : 0u);
            data.TimeoutOrVersion = 8000;
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
        catch (Exception ex) { Core.Log.Error("Balloon", ex); }
    }

    /// <summary>
    /// Onde o icone esta na barra de tarefas, em pixels; nulo se escondido na
    /// setinha (o retangulo cai dentro da area de trabalho) ou se o Windows nao informar.
    /// </summary>
    public Native.PixelRect? GetRect()
    {
        try
        {
            var nid = new NotifyIconIdentifier
            {
                Size = Marshal.SizeOf<NotifyIconIdentifier>(),
                Hwnd = _window.Handle,
                Id = IconId,
            };
            if (Shell_NotifyIconGetRect(ref nid, out var r) != 0 || r.Right <= r.Left) return null;
            int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
            var work = Native.MonitorAt(cx, cy).Work;
            bool insideWork = cx > work.Left && cx < work.Right && cy > work.Top && cy < work.Bottom;
            return insideWork ? null : new Native.PixelRect(r.Left, r.Top, r.Right, r.Bottom);
        }
        catch (Exception ex) { Core.Log.Error("TrayIconRect", ex); return null; }
    }

    private NotifyIconData NewData(uint flags) => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = _window.Handle,
        Id = IconId,
        Flags = flags,
        CallbackMessage = WM_TRAY,
        Icon = _icon,
        Tip = _text,
        Info = "",
        InfoTitle = "",
    };

    private void Add()
    {
        var data = NewData(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        if (!Shell_NotifyIconW(NIM_ADD, ref data)) Core.Log.Write("TrayIcon: NIM_ADD falhou.");
    }

    private void Modify(uint flags)
    {
        var data = NewData(flags);
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    private void Delete()
    {
        var data = NewData(0);
        Shell_NotifyIconW(NIM_DELETE, ref data);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TRAY)
        {
            int evt = (int)(lParam.ToInt64() & 0xFFFF);
            if (evt == WM_LBUTTONUP)
            {
                LeftClicked?.Invoke();
                handled = true;
            }
            else if (evt is WM_RBUTTONUP or WM_CONTEXTMENU)
            {
                ShowMenu();
                handled = true;
            }
            else if (evt == NIN_BALLOONUSERCLICK)
            {
                BalloonClicked?.Invoke();
                handled = true;
            }
        }
        else if (_taskbarCreated != 0 && msg == _taskbarCreated && _visible && !_disposed)
        {
            Add();
        }
        return IntPtr.Zero;
    }

    private void ShowMenu()
    {
        if (Menu is null) return;
        ApplyMenuTheme(Menu);
        SetForegroundWindow(_window.Handle);
        Menu.Placement = PlacementMode.MousePoint;
        Menu.IsOpen = true;
        // Foca a janela do proprio Popup WPF para fechar corretamente ao clicar fora na barra ou na area de trabalho.
        if (PresentationSource.FromVisual(Menu) is HwndSource popup)
            SetForegroundWindow(popup.Handle);
    }

    private static (bool Dark, Color Accent)? _menuThemeKey;
    private static Style? _menuStyle, _sepStyle, _itemStyle;
    private static SolidColorBrush? _menuBg, _menuFg, _menuBorder;

    /// <summary>Aplica as cores do tema claro/escuro do Joule ao menu da bandeja (item 52).</summary>
    internal static void ApplyMenuTheme(ContextMenu menu)
    {
        bool dark = Theme.IsDark;
        // Accent.Text garante >= 4,5:1 no tema claro (#826313 sobre #F6F6F6) em vez do amarelo puro.
        var accent = System.Windows.Application.Current.Resources["Accent.Text"] as Brush
            ?? System.Windows.Application.Current.Resources["Accent"] as Brush
            ?? Brushes.Gold;
        var accentColor = (accent as SolidColorBrush)?.Color ?? Colors.Gold;
        var key = (dark, accentColor);

        if (_menuThemeKey != key || _menuStyle is null || _sepStyle is null || _itemStyle is null)
        {
            _menuBg = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF6, 0xF6, 0xF6)));
            _menuFg = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0xF5, 0xF5, 0xF5) : Color.FromRgb(0x1A, 0x1A, 0x1A)));
            _menuBorder = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x38, 0x38, 0x38) : Color.FromRgb(0xDC, 0xDC, 0xDC)));
            var sep = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x33, 0x33, 0x33) : Color.FromRgb(0xE0, 0xE0, 0xE0)));
            var hover = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x32, 0x32, 0x32) : Color.FromRgb(0xE8, 0xE8, 0xE8)));
            var disabled = Freeze(new SolidColorBrush(dark ? Color.FromRgb(0x7A, 0x7A, 0x7A) : Color.FromRgb(0x9A, 0x9A, 0x9A)));

            _menuStyle = BuildMenuStyle(_menuBg, _menuBorder);
            _sepStyle = BuildSeparatorStyle(sep);
            _itemStyle = BuildItemStyle(_menuFg, hover, accent, disabled);
            _menuThemeKey = key;
        }

        menu.Background = _menuBg;
        menu.Foreground = _menuFg;
        menu.BorderBrush = _menuBorder;
        menu.BorderThickness = new Thickness(1);
        menu.Style = _menuStyle;

        foreach (var obj in menu.Items)
        {
            if (obj is Separator s) s.Style = _sepStyle;
            else if (obj is MenuItem mi) mi.Style = _itemStyle;
        }
    }

    private static Style BuildMenuStyle(Brush bg, Brush border)
    {
        var template = new ControlTemplate(typeof(ContextMenu));
        var box = new FrameworkElementFactory(typeof(Border));
        box.SetValue(Border.BackgroundProperty, bg);
        box.SetValue(Border.BorderBrushProperty, border);
        box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        box.SetValue(Border.PaddingProperty, new Thickness(4));
        var items = new FrameworkElementFactory(typeof(StackPanel));
        items.SetValue(Panel.IsItemsHostProperty, true);
        box.AppendChild(items);
        template.VisualTree = box;
        var style = new Style(typeof(ContextMenu));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Setters.Add(new Setter(ContextMenu.HasDropShadowProperty, true));
        return style;
    }

    private static Style BuildSeparatorStyle(Brush sep)
    {
        var template = new ControlTemplate(typeof(Separator));
        var line = new FrameworkElementFactory(typeof(Border));
        line.SetValue(FrameworkElement.HeightProperty, 1.0);
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 4, 8, 4));
        line.SetValue(Border.BackgroundProperty, sep);
        template.VisualTree = line;
        var style = new Style(typeof(Separator));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static Style BuildItemStyle(Brush fg, Brush hover, Brush accent, Brush disabled)
    {
        var template = new ControlTemplate(typeof(MenuItem));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "Bd";
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        bd.SetValue(Border.PaddingProperty, new Thickness(10, 6, 14, 6));

        var grid = new FrameworkElementFactory(typeof(Grid));
        var col1 = new FrameworkElementFactory(typeof(ColumnDefinition));
        col1.SetValue(ColumnDefinition.WidthProperty, new GridLength(18));
        var col2 = new FrameworkElementFactory(typeof(ColumnDefinition));
        col2.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
        grid.AppendChild(col1);
        grid.AppendChild(col2);

        var check = new FrameworkElementFactory(typeof(TextBlock));
        check.Name = "Chk";
        check.SetValue(TextBlock.TextProperty, "✓");
        check.SetValue(TextBlock.FontSizeProperty, 11.0);
        check.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        check.SetValue(TextBlock.ForegroundProperty, accent);
        check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        check.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
        grid.AppendChild(check);

        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(Grid.ColumnProperty, 1);
        content.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.AppendChild(content);

        bd.AppendChild(grid);
        template.VisualTree = bd;

        var checkedTrigger = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
        checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Chk"));
        template.Triggers.Add(checkedTrigger);

        var hoverTrigger = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hover, "Bd"));
        template.Triggers.Add(hoverTrigger);

        var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(Control.ForegroundProperty, disabled));
        template.Triggers.Add(disabledTrigger);

        var style = new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(Control.ForegroundProperty, fg));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Segoe UI Variable Text, Segoe UI")));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_visible) { _visible = false; Delete(); }
        _window.Dispose();
    }
}
