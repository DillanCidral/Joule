using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BatteryTray.Core;

namespace BatteryTray.Ui;

/// <summary>
/// Flyout da bandeja (design v1, secoes 01, 02 e 04). Nao tem timer: so
/// redesenha quando recebe um resultado, muda de "lendo" ou o tema muda.
/// </summary>
public partial class PanelWindow : Window
{
    private readonly Settings _settings;
    private RefreshResult? _last;
    private bool _busy;
    private bool _othersOpen;
    private DateTime _hiddenByDeactivateAt = DateTime.MinValue;

    private static readonly TimeSpan AutoCloseAfter = TimeSpan.FromSeconds(15);
    private readonly System.Windows.Threading.DispatcherTimer _outsideCheck = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private DateTime _lastInsideAt;
    private bool _wasDown;

    private bool _loadingSettings;
    private bool _closing;

    // Boas-vindas: painel fixo na tela, exemplos no lugar de uma lista vazia, destaque pulsando.
    private bool _showcase;
    private RefreshResult? _examples;
    private Spot _spot;
    private Brush? _pulse;

    public event Action? RefreshRequested;

    /// <summary>Alguma configuracao mudou e ja foi salva.</summary>
    public event Action? SettingsChanged;

    /// <summary>"Rever a apresentacao" na tela Sobre.</summary>
    public event Action? OnboardingRequested;

    /// <summary>"Mandar meu aparelho" nas Configuracoes.</summary>
    public event Action? SendDeviceRequested;

    /// <summary>"Procurar atualizacao" (ou "Reiniciar e atualizar") na tela Sobre.</summary>
    public event Action? UpdateRequested;

    /// <summary>Escolheu "No widget" ou "Do Windows": mostrar um aviso de exemplo.</summary>
    public event Action? NotifySampleRequested;

    /// <summary>"Permitir" num aparelho de marca nao testada: o VID em hex.</summary>
    public event Action<string>? AllowRequested;

    /// <summary>"Reabrir agora", depois de trocar o idioma.</summary>
    public event Action? RestartRequested;

    private void OnAllowClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string vid) AllowRequested?.Invoke(vid);
    }

    // ---------------- nomes e pares da pessoa (MyDevices) ----------------

    private bool _editing;
    private DeviceLink? _question;

    /// <summary>Todos os nomes viram campos; a lista congela ate Concluir, para uma leitura no meio nao apagar o que foi digitado.</summary>
    private void StartEdit()
    {
        _editing = true;
        Draw();
        Dispatcher.BeginInvoke(() => Rows.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void StopEdit()
    {
        if (!_editing) return;
        foreach (NamedItem i in Rows.Items.OfType<NamedItem>().Concat(OtherRows.Items.OfType<NamedItem>())) SaveName(i); // o campo ainda em uso
        _editing = false;
        Render();
    }

    /// <summary>Cada campo se salva sozinho ao perder o foco (clique fora, Tab, Enter ou o botao de certo) e mostra "Salvo".</summary>
    private void SaveName(NamedItem i)
    {
        MyDevices.Rename(_settings, i.Key, i.Original, i.Draft);
        i.Draft = _settings.DeviceNames.GetValueOrDefault(i.Key, i.Original); // em branco, o original volta ao campo
        if (i.Draft == i.Name) return;
        i.Name = i.Draft;
        i.Saved = true;
        _settings.Save();
        SettingsChanged?.Invoke(); // widget e bandeja ja com o nome novo
    }

    private void OnNameFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        ((NamedItem)box.DataContext).Saved = false;
        box.CaretIndex = box.Text.Length; // com o mouse, o clique em seguida poe o cursor onde foi
    }

    private void OnNameLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_editing && e.NewFocus is not System.Windows.Controls.ContextMenu && ((TextBox)sender).DataContext is NamedItem i) SaveName(i);
        ((TextBox)sender).ScrollToHome(); // nome comprido: volta a mostrar o comeco
    }

    private void OnNameOk(object sender, RoutedEventArgs e) => Keyboard.ClearFocus();

    private void OnNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true; // Esc desfaz so este campo, nao fecha o painel
        if (e.Key == Key.Escape) { var i = (NamedItem)((TextBox)sender).DataContext; i.Draft = i.Name; }
        Keyboard.ClearFocus();
    }

    private void AnswerLink(DeviceLink link, bool joined)
    {
        StopEdit(); // senao a lista congelada seguiria com as duas linhas
        MyDevices.Answer(_settings, link, joined);
        _settings.Save();
        SettingsChanged?.Invoke();
        Render();
    }

    private void OnLinkToggle(object sender, RoutedEventArgs e)
    {
        var link = (DeviceLink)((FrameworkElement)sender).Tag;
        AnswerLink(link, !link.Joined);
        LoadSettings();
    }

    /// <summary>O que as boas-vindas destacam no painel.</summary>
    public enum Spot { None, Panel, Refresh, Others }

    /// <summary>
    /// Janela com transparencia por pixel (vidro tingido). Decidido na criacao:
    /// o WPF nao deixa trocar depois de aberta, entao mudar entre vidro e
    /// Sistema/Solido recria o painel (TrayController).
    /// </summary>
    public bool IsLayered { get; }

    public PanelWindow(Settings settings)
    {
        _settings = settings;
        IsLayered = Theme.Layered;
        InitializeComponent();

        if (IsLayered)
        {
            AllowsTransparency = true;
            Root.CornerRadius = new CornerRadius(8);
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            // Moldura de verdade (o DWM so pinta Mica em janela com moldura), escondida.
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false,
            });
        }

        TitleText.Text = AppInfo.Name;
        RefreshButton.Click += (_, _) => RefreshRequested?.Invoke();
        EmptyRefresh.Click += (_, _) => RefreshRequested?.Invoke();
        SettingsButton.Click += (_, _) => ShowSettings(true);
        BackButton.Click += (_, _) => ShowSettings(false);
        WireSettings();
        OthersToggle.Click += (_, _) => { _othersOpen = !_othersOpen; Render(); };
        EditButton.Click += (_, _) => StartEdit();
        EditDone.Click += (_, _) => StopEdit();
        // O WPF nao tira o foco do campo quando o clique cai em area vazia.
        PreviewMouseDown += (_, _) => { if (_editing && Keyboard.FocusedElement is TextBox { IsMouseOver: false }) Keyboard.ClearFocus(); };
        LinkJoin.Click += (_, _) => AnswerLink(_question!, true);
        LinkSeparate.Click += (_, _) => AnswerLink(_question!, false);

        // Fechar (recriacao ao trocar de aparencia) tambem desativa: esconder
        // uma janela que esta fechando lanca InvalidOperationException.
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) =>
        {
            if (_closing || !IsVisible || _showcase) return;
            _hiddenByDeactivateAt = DateTime.UtcNow;
            Dismiss();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { ShowSettings(false); _outsideCheck.Stop(); return; }
            _lastInsideAt = DateTime.UtcNow;
            _wasDown = Native.AnyMouseButtonDown();
            _outsideCheck.Start();
        };
        _outsideCheck.Tick += (_, _) => CheckOutside();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
        SizeChanged += (_, _) => PlaceNearTray();

        SourceInitialized += (_, _) =>
        {
            Native.MakeToolWindow(this);
            if (!IsLayered) Native.KeepBackdropActive(this);
            else _blur = BlurUnderlay.Attach(this);
            ApplyTheme();
        };
        Theme.Changed += OnThemeChanged;
        Closed += (_, _) => Theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (_closing) return; // o TrayController recria o painel no mesmo aviso; o antigo pode ja ter fechado
        ApplyTheme(); Render(); ShowSeason();
    });

    /// <summary>
    /// Enfeites do Natal (Ui/SeasonFx.cs): montados quando a lista aparece, para a neve comecar do topo e as
    /// luzes acenderem, e tirados fora dela (Configuracoes, painel fechado): nada roda escondido.
    /// </summary>
    private void ShowSeason()
    {
        bool shown = IsVisible && MainView.Visibility == Visibility.Visible;
        HeaderGrid.Margin = new Thickness(16, Theme.Season == "pisca" ? 28 : 12, 12, 10); // espaco para o fio de luzes
        BrandDot.Visibility = Theme.Season == "noite" ? Visibility.Collapsed : Visibility.Visible;
        SeasonFx.Brand(BrandStar, Theme.Season, shown && Theme.SeasonMotion);
        SeasonFx.Clear(SeasonLayer);
        if (!shown || Theme.Season == "") return;
        UpdateLayout(); // tamanho da camada na primeira abertura
        SeasonFx.Fill(SeasonLayer, Theme.Season, Theme.SeasonMotion);
    }

    /// <summary>
    /// O Deactivated so fecha o painel se ele chegou a ter o foco, e o Windows
    /// nao da o foco a um app em segundo plano: aberto no inicio, depois de uma
    /// leitura ou pelo widget, o painel ficava na tela para sempre. Enquanto
    /// visivel, olha o mouse: clique que comeca fora fecha; mouse longe por
    /// AutoCloseAfter fecha. So le cursor e botoes, nenhum aparelho.
    /// </summary>
    private void CheckOutside()
    {
        var (x, y) = Native.CursorPos();
        var r = Native.WindowRect(this);
        bool inside = x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
        bool down = Native.AnyMouseButtonDown();
        bool pressedNow = down && !_wasDown; // arrastar um slider para fora nao conta
        _wasDown = down;

        if (inside || _showcase) { _lastInsideAt = DateTime.UtcNow; return; }
        if (pressedNow || (!_editing && DateTime.UtcNow - _lastInsideAt > AutoCloseAfter)) // digitando, o mouse pode estar longe
        {
            _hiddenByDeactivateAt = DateTime.UtcNow; // o mesmo clique no icone nao reabre
            Dismiss();
        }
    }

    public bool IsShowingSettings => SettingsView.Visibility == Visibility.Visible;

    public void OpenSettings() => ShowSettings(true);

    /// <summary>
    /// Modo das boas-vindas: o painel nao se esconde ao perder o foco, mostra
    /// os exemplos (se houver) no lugar da leitura e pulsa o que a tela explica.
    /// Desligar volta tudo ao normal. Nao le aparelho nenhum.
    /// </summary>
    public void SetShowcase(bool on, RefreshResult? examples = null, Spot spot = Spot.None, Brush? pulse = null)
    {
        _showcase = on;
        _examples = on ? examples : null;
        _spot = on ? spot : Spot.None;
        _pulse = on ? pulse : null;
        Root.BorderBrush = _spot == Spot.Panel ? _pulse : null;
        Root.BorderThickness = new Thickness(_spot == Spot.Panel ? 2 : 0);
        RefreshRing.BorderBrush = _pulse;
        RefreshRing.Visibility = _spot == Spot.Refresh ? Visibility.Visible : Visibility.Collapsed;
        OthersRing.BorderBrush = _pulse;
        OthersRing.Visibility = _spot == Spot.Others ? Visibility.Visible : Visibility.Collapsed;
        // O destaque que chega aparece devagar, em vez de surgir de uma vez.
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        RefreshRing.BeginAnimation(OpacityProperty, fadeIn);
        OthersRing.BeginAnimation(OpacityProperty, fadeIn);
        Render();
    }

    public void ShowResult(RefreshResult result)
    {
        _last = result;
        Render();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        Render();
    }

    /// <summary>Repinta com o mesmo resultado (o tempo passou, ou um valor ao vivo mudou).</summary>
    public void Rerender() => Render();

    public void Toggle()
    {
        if (IsVisible && !_dismissing) { Dismiss(); return; }
        // O clique no icone tira o foco do painel antes de chegar aqui: sem
        // esta janela, o painel fecharia e reabriria no mesmo clique.
        if (DateTime.UtcNow - _hiddenByDeactivateAt < TimeSpan.FromMilliseconds(300)) return;
        ShowNearTray();
    }

    public void ShowNearTray()
    {
        _dismissing = false;
        Render();
        if (!IsVisible) Show();
        PlaceNearTray();
        Activate();
        ShowSeason();

        // Sobe 8 px em 200 ms (mostra de 2026-12-08; era 16 px em 420 ms), com a curva das janelas de telas.
        Motion.Run(Slide, TranslateTransform.YProperty, 8, 0, 200, Motion.Out);
        Motion.Run(Body, OpacityProperty, 0, 1, 200, Motion.Out);
    }

    private bool _dismissing;

    /// <summary>Fecha descendo e esmaecendo (120 ms, mais rapido do que abre) e so entao esconde.</summary>
    public void Dismiss()
    {
        if (!IsVisible || _dismissing) return;
        if (!Motion.Enabled || _closing) { Hide(); return; }
        _dismissing = true;
        Motion.Run(Slide, TranslateTransform.YProperty, null, 6, 120, Motion.In);
        Motion.Run(Body, OpacityProperty, null, 0, 120, Motion.In, () =>
        {
            if (!_dismissing) return; // reabriu no meio
            _dismissing = false;
            Hide();
        });
    }

    /// <summary>
    /// Canto inferior direito do monitor onde esta o mouse (o da bandeja, ou o
    /// do widget), em pixels. SystemParameters.WorkArea vem na escala do login:
    /// no Avell (escala trocada depois do login, ou monitor externo) o painel
    /// abria no meio da tela.
    /// </summary>
    private void PlaceNearTray()
    {
        var (cx, cy) = Native.CursorPos();
        var work = Native.MonitorAt(cx, cy).Work;
        var dpi = VisualTreeHelper.GetDpi(this);
        double workH = work.Height / dpi.DpiScaleY;
        Scroller.MaxHeight = Math.Max(200, workH - 160);
        SettingsScroller.MaxHeight = Math.Max(200, workH - 140);
        AboutScroller.MaxHeight = SettingsScroller.MaxHeight;

        // Tamanho pelo WPF, nao pelo GetWindowRect: no SizeChanged a janela ainda tem o velho.
        int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        int h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        int gap = (int)Math.Round(12 * dpi.DpiScaleX);
        Native.MoveWindowTo(this, work.Right - w - gap, work.Bottom - h - gap);
    }

    private void ApplyTheme()
    {
        // Vidro: a pelicula e' o fundo, por cima do que estiver atras.
        // Sistema: o Mica aparece sozinho. Solido: a tinta opaca e' o fundo.
        Root.Background = Theme.Current == Appearance.System
            ? Brushes.Transparent
            : (Brush)FindResource("Window.Tint");
        if (!IsLayered) Native.ApplyBackdrop(this, Theme.Current, Theme.IsDark);
        _blur?.Update(null, 8 * VisualTreeHelper.GetDpi(this).DpiScaleX, Theme.BlurOpacity);
    }

    private BlurUnderlay? _blur;

    private void ShowSettings(bool on)
    {
        StopEdit(); // passa por aqui tambem quando o painel fecha
        if (on) LoadSettings();
        bool wasAbout = AboutView.Visibility == Visibility.Visible;
        bool changed = (SettingsView.Visibility == Visibility.Visible) != on || wasAbout;
        MainView.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        SettingsView.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        AboutView.Visibility = Visibility.Collapsed;
        ShowSeason();
        // A tela nova entra do lado da seta: para frente da direita, voltando da esquerda.
        if (changed && IsVisible) Motion.EnterView(on ? SettingsView : MainView, on ? 1 : -1);
    }

    private void ShowAbout(bool on)
    {
        SettingsView.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        AboutView.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (IsVisible) Motion.EnterView(on ? AboutView : SettingsView, on ? 1 : -1);
    }

    /// <summary>O texto e o estado do botao de atualizacao, ditos pelo atualizador.</summary>
    public void SetUpdateStatus(string text, bool enabled)
    {
        UpdateText.Text = text;
        UpdateButton.IsEnabled = enabled;
    }

    private void OnCreditClick(object sender, RoutedEventArgs e) => TrayController.OpenExternal((string)((FrameworkElement)sender).Tag);

    private void LoadSettings()
    {
        _loadingSettings = true;
        try
        {
            AlertsSwitch.IsChecked = _settings.AlertsEnabled;
            PlaceWidget.IsChecked = _settings.NotifyPlace == "widget";
            PlaceWindows.IsChecked = _settings.NotifyPlace == "windows";
            PlaceOff.IsChecked = _settings.NotifyPlace == "off";
            SoundSwitch.IsChecked = _settings.NotifySound;
            ListenOnlySwitch.IsChecked = _settings.ListenOnly;
            ThresholdSlider.Value = _settings.LowBatteryThreshold;
            ThresholdValue.Text = L.Percent(_settings.LowBatteryThreshold);
            AutostartSwitch.IsChecked = Autostart.IsEnabled();
            AutoUpdateSwitch.IsChecked = _settings.AutoUpdateCheck;
            LanguageAuto.IsChecked = _settings.Language is not ("pt" or "en" or "es" or "fr" or "ru" or "zh-TW" or "tr");
            LanguagePt.IsChecked = _settings.Language == "pt";
            LanguageEn.IsChecked = _settings.Language == "en";
            LanguageEs.IsChecked = _settings.Language == "es";
            LanguageFr.IsChecked = _settings.Language == "fr";
            LanguageRu.IsChecked = _settings.Language == "ru";
            LanguageZhTw.IsChecked = _settings.Language == "zh-TW";
            LanguageTr.IsChecked = _settings.Language == "tr";
            LanguageRestart.Visibility = L.Resolve(_settings.Language) != L.Code ? Visibility.Visible : Visibility.Collapsed;
            LanguageValue.Text = LanguageList.Children.OfType<System.Windows.Controls.RadioButton>().First(r => r.IsChecked == true).Content as string;
            LanguageList.Visibility = Visibility.Collapsed; // escolheu (ou reabriu as Configuracoes): a lista fecha

            var requested = Theme.Parse(_settings.Appearance);
            AppearanceGlass.IsChecked = requested == Appearance.Glass;
            AppearanceSystem.IsChecked = requested == Appearance.System;
            AppearanceSolid.IsChecked = requested == Appearance.Solid;
            OpacityBlock.Visibility = requested == Appearance.Glass ? Visibility.Visible : Visibility.Collapsed;
            BlurBlock.Visibility = OpacityBlock.Visibility;
            AppearanceSystem.IsEnabled = Theme.TransparencyEffects || requested == Appearance.System;
            BlurSwitch.IsChecked = _settings.GlassBlur && Theme.TransparencyEffects;
            BlurSwitch.IsEnabled = Theme.TransparencyEffects;
            BlurTitle.Opacity = Theme.TransparencyEffects ? 1 : 0.5;
            BlurCaption.Text = Theme.TransparencyEffects
                ? L.T("O que fica atrás do painel aparece borrado", "What’s behind the panel shows blurred")
                : L.T("Precisa de “Efeitos de transparência” ligado no Windows", "Needs “Transparency effects” turned on in Windows");
            ColorsButton.Visibility = Theme.TransparencyEffects ? Visibility.Collapsed : Visibility.Visible;
            OpacitySlider.Value = _settings.GlassOpacity;
            OpacityValue.Text = L.Percent(_settings.GlassOpacity);

            AppearanceNote.Text = requested != Theme.Current
                ? L.T("“Efeitos de transparência” estão desligados no Windows, e o Sistema depende deles: usando Sólido.", "“Transparency effects” are off in Windows, and System depends on them: using Solid.")
                : requested != Appearance.Glass
                    ? L.T("O vidro tingido funciona mesmo com “Efeitos de transparência” desligados; o Sistema precisa deles.", "Tinted glass works even with “Transparency effects” off; System needs them.")
                    : Theme.Blur
                        ? L.T("Com desfoque dá para baixar bem a película sem o texto de trás atrapalhar.", "With blur you can lower the tint a lot without the text behind getting in the way.")
                        : L.T("Sem desfoque o vidro só escurece o fundo. Se atrapalhar a leitura, suba a película.", "Without blur the glass only darkens the background. If it gets hard to read, raise the tint.");

            ThemeAuto.IsChecked = _settings.ThemeMode == "auto";
            ThemeLight.IsChecked = _settings.ThemeMode == "light";
            ThemeDark.IsChecked = _settings.ThemeMode == "dark";
            foreach (System.Windows.Controls.RadioButton b in AccentPalette.Children)
                b.IsChecked = AccentValue(b).Equals(_settings.AccentColor, StringComparison.OrdinalIgnoreCase);
            AccentName.Text = AccentPalette.Children.OfType<System.Windows.Controls.RadioButton>().FirstOrDefault(b => b.IsChecked == true) is { } accent
                ? System.Windows.Automation.AutomationProperties.GetName(accent)
                : L.T("Joule (padrão)", "Joule (default)");
            // Natal: as linhas so em dezembro; com o tema ligado, a cor escolhida espera janeiro.
            SeasonBlock.Visibility = Core.Look.SeasonOffered(DateTime.Today) ? Visibility.Visible : Visibility.Collapsed;
            AccentNote.Visibility = Theme.Season != "" ? Visibility.Visible : Visibility.Collapsed;
            SeasonNoite.IsChecked = _settings.ChristmasTheme == "noite";
            SeasonPisca.IsChecked = _settings.ChristmasTheme == "pisca";
            SeasonOff.IsChecked = _settings.ChristmasTheme == "off";
            SeasonMotionSwitch.IsChecked = _settings.ChristmasAnimations;
            SeasonMotionSwitch.IsEnabled = _settings.ChristmasTheme != "off";

            WidgetSwitch.IsChecked = _settings.WidgetEnabled;
            SideLeft.IsChecked = _settings.WidgetSide == "left";
            SideRight.IsChecked = _settings.WidgetSide != "left";
            ShowAlways.IsChecked = !_settings.WidgetAutoHide;
            ShowAutoHide.IsChecked = _settings.WidgetAutoHide;

            // A alca so existe no "Esconder sozinho".
            string handle = _settings.WidgetHandleColor;
            bool custom = handle.StartsWith('#');
            HandleColorBlock.IsEnabled = _settings.WidgetAutoHide;
            HandleColorBlock.Opacity = _settings.WidgetAutoHide ? 1 : 0.4;
            HandleJoule.IsChecked = handle == "joule";
            HandleWindows.IsChecked = handle == "windows";
            HandleWhite.IsChecked = handle == "white";
            HandleNeutral.IsChecked = handle == "neutral";
            HandleCustom.IsChecked = custom;
            HandlePalette.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            foreach (System.Windows.Controls.RadioButton b in HandlePalette.Children)
                b.IsChecked = Hex(b).Equals(handle, StringComparison.OrdinalIgnoreCase);
            HandleColorName.Text = handle switch
            {
                "windows" => L.T("Tema do Windows", "Windows theme"),
                "white" => L.T("Branco", "White"),
                "neutral" => L.T("Neutro", "Neutral"),
                _ when custom => L.T("Cor própria", "Custom color"),
                _ => L.T("Joule (padrão)", "Joule (default)"),
            };

            AboutText.Text = $"{AppInfo.Name} {AppInfo.Version}";

            LinkRows.ItemsSource = _settings.DeviceLinks.Select(l => new LinkItem(l, _settings.DeviceNames.GetValueOrDefault(l.Dongle, l.Name))).ToList();
            LinksBlock.Visibility = _settings.DeviceLinks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _loadingSettings = false; }
    }

    private void WireSettings()
    {
        void Changed(Action apply)
        {
            if (_loadingSettings) return;
            apply();
            _settings.Save();
            SettingsChanged?.Invoke();
            LoadSettings();
        }

        AlertsSwitch.Click += (_, _) => Changed(() => _settings.AlertsEnabled = AlertsSwitch.IsChecked == true);
        void SetPlace(string place)
        {
            if (_loadingSettings) return;
            Changed(() => _settings.NotifyPlace = place);
            if (place != "off") NotifySampleRequested?.Invoke();
        }
        PlaceWidget.Checked += (_, _) => SetPlace("widget");
        PlaceWindows.Checked += (_, _) => SetPlace("windows");
        PlaceOff.Checked += (_, _) => SetPlace("off");
        SoundSwitch.Click += (_, _) => Changed(() => _settings.NotifySound = SoundSwitch.IsChecked == true);
        ListenOnlySwitch.Click += (_, _) => Changed(() => _settings.ListenOnly = ListenOnlySwitch.IsChecked == true); // vale na proxima leitura
        BlurSwitch.Click += (_, _) => Changed(() =>
        {
            _settings.GlassBlur = BlurSwitch.IsChecked == true;
            if (_settings.GlassBlur) _settings.GlassOpacity = Math.Min(_settings.GlassOpacity, 30); // pelicula alta esconde o borrado
            Theme.Apply(_settings);
        });
        ColorsButton.Click += (_, _) => TrayController.OpenExternal("ms-settings:colors");
        ThresholdSlider.ValueChanged += (_, e) => Changed(() => _settings.LowBatteryThreshold = (int)Math.Round(e.NewValue));
        AutostartSwitch.Click += (_, _) => Changed(() => Autostart.Set(AutostartSwitch.IsChecked == true));
        AutoUpdateSwitch.Click += (_, _) => Changed(() => _settings.AutoUpdateCheck = AutoUpdateSwitch.IsChecked == true);
        LanguageAuto.Checked += (_, _) => Changed(() => _settings.Language = "auto");
        LanguagePt.Checked += (_, _) => Changed(() => _settings.Language = "pt");
        LanguageEn.Checked += (_, _) => Changed(() => _settings.Language = "en");
        LanguageEs.Checked += (_, _) => Changed(() => _settings.Language = "es");
        LanguageFr.Checked += (_, _) => Changed(() => _settings.Language = "fr");
        LanguageRu.Checked += (_, _) => Changed(() => _settings.Language = "ru");
        LanguageZhTw.Checked += (_, _) => Changed(() => _settings.Language = "zh-TW");
        LanguageTr.Checked += (_, _) => Changed(() => _settings.Language = "tr");
        LanguageButton.Click += (_, _) => LanguageList.Visibility = LanguageList.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        RestartButton.Click += (_, _) => RestartRequested?.Invoke();

        void SetAppearance(Appearance a) => Changed(() =>
        {
            _settings.Appearance = Theme.ToSetting(a);
            Theme.Apply(_settings);
        });
        // ponytail: salva a cada passo do arrasto; settings.json e' pequeno.
        OpacitySlider.ValueChanged += (_, e) => Changed(() =>
        {
            _settings.GlassOpacity = (int)Math.Round(e.NewValue);
            Theme.Apply(_settings);
        });
        AppearanceGlass.Checked += (_, _) => SetAppearance(Appearance.Glass);
        AppearanceSystem.Checked += (_, _) => SetAppearance(Appearance.System);
        AppearanceSolid.Checked += (_, _) => SetAppearance(Appearance.Solid);

        void SetTheme(string mode) => Changed(() =>
        {
            _settings.ThemeMode = mode;
            Theme.Apply(_settings);
        });
        ThemeAuto.Checked += (_, _) => SetTheme("auto");
        ThemeLight.Checked += (_, _) => SetTheme("light");
        ThemeDark.Checked += (_, _) => SetTheme("dark");
        foreach (System.Windows.Controls.RadioButton b in AccentPalette.Children)
            b.Checked += (_, _) => Changed(() =>
            {
                _settings.AccentColor = AccentValue(b);
                Theme.Apply(_settings);
            });

        void SetSeason(string season) => Changed(() =>
        {
            _settings.ChristmasTheme = season;
            Theme.Apply(_settings);
        });
        SeasonNoite.Checked += (_, _) => SetSeason("noite");
        SeasonPisca.Checked += (_, _) => SetSeason("pisca");
        SeasonOff.Checked += (_, _) => SetSeason("off");
        SeasonMotionSwitch.Click += (_, _) => Changed(() =>
        {
            _settings.ChristmasAnimations = SeasonMotionSwitch.IsChecked == true;
            Theme.Apply(_settings);
        });

        WidgetSwitch.Click += (_, _) => Changed(() => _settings.WidgetEnabled = WidgetSwitch.IsChecked == true);
        SideLeft.Checked += (_, _) => Changed(() => _settings.WidgetSide = "left");
        SideRight.Checked += (_, _) => Changed(() => _settings.WidgetSide = "right");
        ShowAlways.Checked += (_, _) => Changed(() => _settings.WidgetAutoHide = false);
        ShowAutoHide.Checked += (_, _) => Changed(() => _settings.WidgetAutoHide = true);
        HandleJoule.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = "joule");
        HandleWindows.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = "windows");
        HandleWhite.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = "white");
        HandleNeutral.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = "neutral");
        HandleCustom.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = "#2DD4BF");
        foreach (System.Windows.Controls.RadioButton b in HandlePalette.Children)
            b.Checked += (_, _) => Changed(() => _settings.WidgetHandleColor = Hex(b));

        DataFolderButton.Click += (_, _) => TrayController.OpenDataFolder();
        OnboardingButton.Click += (_, _) => OnboardingRequested?.Invoke();
        SendDeviceButton.Click += (_, _) => SendDeviceRequested?.Invoke();

        AboutButton.Click += (_, _) => ShowAbout(true);
        AboutBackButton.Click += (_, _) => ShowAbout(false);
        AboutVersion.Text = $"{AppInfo.Name} {AppInfo.Version}";
        SourceRow.Content = new Credit(L.T("Ver o código no GitHub", "View the code on GitHub"), "", "", "https://" + AppInfo.Repository);
        ComponentsList.ItemsSource = Credit.Components;
        TablesList.ItemsSource = Credit.Tables;
        ProtocolsList.ItemsSource = Credit.Protocols;
        UpdateButton.Click += (_, _) => UpdateRequested?.Invoke();
        LicensesButton.Click += (_, _) => TrayController.OpenExternal(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));
    }

    // Valor de cada barra no ultimo desenho: quando muda, a barra anda do antigo ate o novo (Motion.GrowFrom).
    private readonly Dictionary<string, int> _barShown = new();

    private double BarFrom(DeviceRowView r)
    {
        if (r.ValueKind != ValueKind.Percent) return 1;
        double from = _barShown.TryGetValue(r.Key, out int old) && old != r.Percent && r.Percent > 0 ? (double)old / r.Percent : 1;
        _barShown[r.Key] = r.Percent;
        return from;
    }

    private string AccentValue(System.Windows.Controls.RadioButton b) => b == AccentJoule ? "joule" : Hex(b);

    private static string Hex(System.Windows.Controls.RadioButton b) => "#" + ((SolidColorBrush)b.Background).Color.ToString()[3..]; // #AARRGGBB -> #RRGGBB

    private void Render() { if (!_editing) Draw(); }

    private void Draw()
    {
        var shown = _examples ?? _last;
        var devices = shown?.Devices ?? Array.Empty<DeviceEntry>();
        int threshold = _settings.LowBatteryThreshold;
        var main = PanelView.MainRows(devices, threshold, DateTime.UtcNow);
        var consent = PanelView.NeedConsent(devices, BatteryTray.Interop.HidRequest.WaitingVid);
        var others = PanelView.Others(devices, BatteryTray.Interop.HidRequest.WaitingVid);

        Rows.ItemsSource = main.Select(r => new RowItem(r, _busy && _examples is null, _spot == Spot.Others && r.IsStale ? _pulse : null, BarFrom(r)) { Editing = _editing }).ToList();
        ConsentRows.ItemsSource = consent.Select(c => new ConsentItem(c)).ToList();
        OtherRows.ItemsSource = others.Select(o => new OtherItem(o) { Editing = _editing }).ToList();

        var ask = _examples is null ? MyDevices.Question(devices, _settings) : null;
        _question = ask?.Link;
        LinkCard.Visibility = ask is null ? Visibility.Collapsed : Visibility.Visible;
        if (ask is { } q)
        {
            LinkIcon.Data = Icons.For(q.Kind);
            LinkTitle.Text = q.Kind switch
            {
                DeviceKind.Mouse => L.T("É o mesmo mouse nas duas conexões?", "Is it the same mouse on both connections?"),
                DeviceKind.Keyboard => L.T("É o mesmo teclado nas duas conexões?", "Is it the same keyboard on both connections?"),
                DeviceKind.Headset => L.T("É o mesmo fone nas duas conexões?", "Is it the same headset on both connections?"),
                _ => L.T("É o mesmo controle nas duas conexões?", "Is it the same controller on both connections?"),
            };
            LinkText.Text = L.T($"{q.DongleName} (dongle) e {q.BluetoothName} (Bluetooth). Juntos, viram uma linha só.", $"{q.DongleName} (dongle) and {q.BluetoothName} (Bluetooth). Joined, they become a single row.");
        }

        // Cabecalho
        var low = main.Where(r => r.IsLow).ToList();
        string? subtitle = _busy ? L.T("Atualizando os aparelhos sob demanda", "Refreshing devices on demand")
            : low.Count == 1 ? L.T($"{low[0].Name} abaixo de {threshold}%", $"{low[0].Name} below {threshold}%")
            : low.Count > 1 ? L.T($"{low.Count} aparelhos abaixo de {threshold}%", $"{low.Count} devices below {threshold}%")
            : null;
        SubtitleText.Text = subtitle ?? "";
        SubtitleText.Visibility = subtitle is null ? Visibility.Collapsed : Visibility.Visible;
        SubtitleText.Foreground = (Brush)FindResource(!_busy && low.Count > 0 ? "Level.Alert" : "Text.Tertiary");

        ReadingPill.Visibility = _busy && !_editing ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.Visibility = _editing ? Visibility.Hidden : _busy ? Visibility.Collapsed : Visibility.Visible;
        if (_busy)
            Spin.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(130, 490, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            Spin.BeginAnimation(RotateTransform.AngleProperty, null);

        // Vazio: com "outros", e' "nenhum com bateria" e a lista ja abre.
        bool empty = main.Count == 0 && consent.Count == 0 && shown is not null;
        EmptyView.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (empty)
        {
            bool hasOthers = others.Count > 0;
            EmptyIcon.Data = hasOthers ? Icons.Generic : Icons.Plug;
            EmptyTitle.Text = hasOthers ? L.T("Nenhum aparelho com bateria", "No device with battery") : L.T("Nenhum aparelho conectado", "No device connected");
            EmptyBody.Text = hasOthers
                ? L.T("Há aparelhos plugados, mas nenhum informou bateria. Veja o motivo de cada um abaixo.", "Devices are plugged in, but none reported a battery. See each one’s reason below.")
                : L.T("Ligue o dongle ou conecte por Bluetooth. Valores guardados voltam quando o aparelho reconectar.", "Plug in the dongle or connect over Bluetooth. Saved values come back when the device reconnects.");
            EmptyRefresh.Visibility = hasOthers ? Visibility.Collapsed : Visibility.Visible;
        }

        bool othersOpen = _othersOpen || (empty && others.Count > 0);
        // Sem "outros", a linha fica como "Mostrar mais": o "Editar nomes" mora dentro dela.
        OthersBlock.Visibility = others.Count > 0 || (main.Count > 0 && _examples is null) ? Visibility.Visible : Visibility.Collapsed;
        OthersLabel.Text = others.Count == 0 ? (othersOpen ? L.T("Mostrar menos", "Show less") : L.T("Mostrar mais", "Show more"))
            : $"{(othersOpen ? L.T("Ocultar outros", "Hide others") : L.T("Mostrar outros", "Show others"))} ({others.Count})";
        EditButton.Visibility = othersOpen && _examples is null && !_editing ? Visibility.Visible : Visibility.Collapsed;
        OthersToggle.IsHitTestVisible = !_editing;
        EditBar.Visibility = _editing ? Visibility.Visible : Visibility.Collapsed;
        Footer.Visibility = _editing ? Visibility.Collapsed : Visibility.Visible;
        SettingsButton.Visibility = _editing ? Visibility.Hidden : Visibility.Visible; // Hidden: o topo nao muda de altura
        ChevronTurn.Angle = othersOpen ? 180 : 0;
        OtherRows.Visibility = othersOpen ? Visibility.Visible : Visibility.Collapsed;

        // Rodape
        FooterText.Text = _busy ? L.T("Lendo… leva até 3 s", "Reading… takes up to 3 s")
            : _last?.FatalError is { Length: > 0 } err ? L.T($"Erro na leitura: {err}", $"Reading error: {err}")
            : _last is null ? L.T("Ainda sem leitura", "No reading yet")
            : L.T($"Última leitura às {_last.WhenUtc.ToLocalTime():t}", $"Last reading at {_last.WhenUtc.ToLocalTime():t}"); // :t = hora curta do Windows (12 h ou 24 h)
        LiveLegend.Visibility = main.Any(r => r.IsLive) ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>O nome de uma linha: texto, ou campo durante o "Editar nomes".</summary>
public abstract class NamedItem(string key, string name, string original) : INotifyPropertyChanged
{
    private string _draft = name;
    private bool _saved;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key { get; } = key;
    /// <summary>O ultimo nome salvo.</summary>
    public string Name { get; set; } = name;
    public string Original { get; } = original;

    /// <summary>O que esta no campo. Vazio mostra o original apagado.</summary>
    public string Draft { get => _draft; set { _draft = value; PropertyChanged?.Invoke(this, new(nameof(Draft))); } }

    public bool Saved { get => _saved; set { _saved = value; PropertyChanged?.Invoke(this, new(nameof(Saved))); } }

    public bool Editing { get; init; }
    public bool Still => !Editing;
    public double Press => Editing ? 1 : 0.985; // clicar no campo nao afunda a linha
    public string Label => L.T($"Nome de {Original}", $"Name of {Original}");
}

/// <summary>Par respondido, nas Configuracoes.</summary>
public sealed class LinkItem(DeviceLink link, string name)
{
    public DeviceLink Link { get; } = link;
    public string Name { get; } = name;
    public string State { get; } = link.Joined ? L.T("Dongle e Bluetooth na mesma linha", "Dongle and Bluetooth on the same row") : L.T("Dongle e Bluetooth em linhas separadas", "Dongle and Bluetooth on separate rows");
    public string Action { get; } = link.Joined ? L.T("Separar", "Separate") : L.T("Juntar", "Join");
}

/// <summary>Linha da lista principal com as cores ja resolvidas para o tema atual.</summary>
public sealed class RowItem : NamedItem
{
    /// <param name="highlight">Contorno pulsando das boas-vindas; nulo = o normal do tema.</param>
    /// <param name="barFrom">Valor de antes / valor de agora: a barra anda dali ate o novo; 1 = parada.</param>
    public RowItem(DeviceRowView v, bool busy, Brush? highlight = null, double barFrom = 1) : base(v.Key, v.Name, v.Original)
    {
        BarFrom = barFrom;
        CardStroke = highlight ?? R("Card.Stroke");
        bool reading = busy && !v.IsLive; // "lendo" so nas linhas sob demanda
        bool stale = v.IsStale && !reading;

        Origin = Known.OriginLabel(v.Origin);
        Icon = Icons.For(v.Kind);
        Tooltip = v.Tooltip;

        ShowLive = v.IsLive;
        IsReading = reading;
        IsStale = stale;
        ChargeText = v.ChargeText;
        ShowCharge = v.ChargeText is not null && !reading;
        Age = v.Age;
        ShowAge = v.Age is not null && !reading;
        AgeBrush = R(stale ? "Text.Secondary" : "Text.Tertiary");
        Note = v.Note;
        ShowNote = v.Note is not null && !reading;
        NoteBrush = R(v.IsLow ? "Level.Alert" : "Text.Tertiary");

        IsPercent = v.ValueKind == ValueKind.Percent;
        IsBand = v.ValueKind == ValueKind.Band;
        IsCable = v.ValueKind == ValueKind.Cable;
        Percent = v.Percent;
        BandLabel = v.BandLabel;
        FillWidth = new GridLength(v.Percent, GridUnitType.Star);
        RestWidth = new GridLength(100 - v.Percent, GridUnitType.Star);

        BarBrush = R(v.IsLow ? "Ember.Alert" : stale ? "Level.Stale" : "Ember.Bar");
        BarOpacity = reading ? 0.45 : 1;
        bool lit = !v.IsLow && !stale && !reading;
        GlowOpacity = lit ? (ShowCharge ? 0.8 : 0.5) : 0;
        ShowShimmer = lit && ShowCharge && SystemParameters.ClientAreaAnimation;
        ValueBrush = R(v.IsLow ? "Level.Alert" : "Text.Primary");
        ValueOpacity = stale || reading ? 0.5 : 1;

        Brush filled = R(reading ? "Level.Stale" : v.IsLow ? "Level.Alert" : "Accent.Text");
        Brush track = R("Level.Track");
        Seg0 = v.BandCount > 0 ? filled : track;
        Seg1 = v.BandCount > 1 ? filled : track;
        Seg2 = v.BandCount > 2 ? filled : track;
    }

    public string Origin { get; }
    public Geometry Icon { get; }
    public string Tooltip { get; }
    public bool ShowLive { get; }
    public bool IsReading { get; }
    public bool IsStale { get; }
    public string? ChargeText { get; }
    public bool ShowCharge { get; }
    public string? Age { get; }
    public bool ShowAge { get; }
    public Brush AgeBrush { get; }
    public Brush CardStroke { get; }
    public string? Note { get; }
    public bool ShowNote { get; }
    public Brush NoteBrush { get; }
    public bool IsPercent { get; }
    public bool IsBand { get; }
    public bool IsCable { get; }
    public int Percent { get; }
    public bool ShowPercentPrefix => L.PercentSignFirst;
    public bool ShowPercentSuffix => !L.PercentSignFirst;
    public string BandLabel { get; }
    public GridLength FillWidth { get; }
    public GridLength RestWidth { get; }
    public Brush BarBrush { get; }
    public double BarFrom { get; }
    public double GlowOpacity { get; }
    public bool ShowShimmer { get; }
    public double BarOpacity { get; }
    public Brush ValueBrush { get; }
    public double ValueOpacity { get; }
    public Brush Seg0 { get; }
    public Brush Seg1 { get; }
    public Brush Seg2 { get; }

    internal static Brush R(string key) => (Brush)System.Windows.Application.Current.Resources[key];
}

public sealed class ConsentItem(ConsentRowView v)
{
    public string Name { get; } = v.Name;
    public string Vid { get; } = v.Vid;
    public Geometry Icon { get; } = Icons.For(v.Kind);
}

public sealed class OtherItem : NamedItem
{
    public OtherItem(OtherRowView v) : base(v.Key, v.Name, v.Original)
    {
        Reason = v.Reason;
        Icon = Icons.For(v.Kind);
    }

    public string Reason { get; }
    public Geometry Icon { get; }
}

/// <summary>Um projeto de terceiros citado na tela Sobre (o texto legal fica em THIRD-PARTY-NOTICES).</summary>
public sealed record Credit(string Name, string Use, string License, string Url)
{
    private static string Ver(Type t) =>
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(t.Assembly)?.InformationalVersion ?? "").Split('+')[0];

    public static readonly Credit[] Components =
    {
        new($".NET {Environment.Version}", L.T("Base do app, vai instalada junto", "The app’s foundation, installed with it"), "MIT", "https://github.com/dotnet/runtime"),
        new($"Velopack {Ver(typeof(Velopack.UpdateManager))}", L.T("Instalador e atualizações", "Installer and updates"), "MIT", "https://github.com/velopack/velopack"),
        new($"Geist {AppInfo.GeistVersion}", L.T("Fonte do nome Joule", "Font for the Joule name"), "SIL OFL 1.1", "https://github.com/vercel/geist-font"),
    };

    public static readonly Credit[] Tables =
    {
        new("razer-battery-report", L.T("Mouses Razer", "Razer mice"), "MIT", "https://github.com/xzeldon/razer-battery-report"),
        new("OpenRazer", L.T("Teclados Razer", "Razer keyboards"), "GPL-2.0+", "https://github.com/openrazer/openrazer"),
        new("OpenMouse", L.T("Attack Shark, ATK, Keychron e outras marcas", "Attack Shark, ATK, Keychron and other brands"), "AGPL-3.0", "https://github.com/OpenMouse-Project/mouse-protocol"),
    };

    public static readonly Credit[] Protocols =
    {
        new("Solaar", L.T("Receptores Logitech", "Logitech receivers"), "", "https://github.com/pwr-Solaar/Solaar"),
        new("HeadsetControl", L.T("Fones Logitech, SteelSeries, HyperX e Corsair", "Logitech, SteelSeries, HyperX and Corsair headsets"), "", "https://github.com/Sapd/HeadsetControl"),
        new("OpenLinkHub", L.T("Receptor Corsair Slipstream", "Corsair Slipstream receiver"), "", "https://github.com/jurkovic-nikola/OpenLinkHub"),
        new("rivalcfg", L.T("Mouses SteelSeries", "SteelSeries mice"), "", "https://github.com/flozz/rivalcfg"),
        new("Pulsefire Dart RE", "HyperX Pulsefire Dart", "", "https://github.com/santeri3700/hyperx_pulsefire_dart_reverse_engineering"),
        new("RazerNariBatteryLevel", L.T("Fone Razer Nari", "Razer Nari headset"), "", "https://github.com/Modzeleczek/RazerNariBatteryLevel"),
        new("sanshoku", L.T("Teclado AULA F75", "AULA F75 keyboard"), "", "https://github.com/ushineko/sanshoku"),
        new("Linux hid-nintendo", "Switch Pro Controller", "", "https://github.com/torvalds/linux/blob/master/drivers/hid/hid-nintendo.c"),
        new("Wireless-Device-Battery-Monitor", L.T("Teclados no receptor 8K (GravaStar)", "Keyboards on the 8K receiver (GravaStar)"), "", "https://github.com/oissevalt/Wireless-Device-Battery-Monitor"),
    };
}