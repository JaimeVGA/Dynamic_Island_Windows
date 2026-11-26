using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Animation;
using DynamicIsland.Interop;
using DynamicIsland.Services;
using Microsoft.Win32;

namespace DynamicIsland;

public partial class MainWindow : Window
{
    private const double ExpandedW = 424, ExpandedR = 30, ExpandedTop = 6;
    private double ExpandedH => !_settings.ShowAiUsage ? 160
                              : _ai.Current.Families is { Count: > 0 } ? 276
                              : 208;
    private (double w, double h, double r, double top) _fromDims = (130, 34, 17, 6), _toDims = (130, 34, 17, 6);
    private bool _modeInitialized;
    private readonly SpringAnimator _modeSpring = new(1) { Stiffness = 260, Damping = 30, Mass = 1 };
    private string _shownTrack = "";
    private readonly Settings _settings;

    private readonly SpringAnimator _spring = new(0) { Stiffness = 380, Damping = 30, Mass = 1 };
    private readonly MediaService _media = new();
    private readonly AiUsageService _ai = new();
    private readonly DispatcherTimer _clockTimer = new();
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _collapseDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _topmostTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _aiTimer = new() { Interval = TimeSpan.FromSeconds(45) };
    private DateTime _lastAiRefresh = DateTime.MinValue;

    private IntPtr _hwnd;
    private IslandMode _mode = IslandMode.Classic;
    private bool _hasMaximized;
    private readonly DispatcherTimer _foregroundTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private bool _expanded;
    private bool _animating;
    private TimeSpan _lastTick;

    public MainWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();
        Width = 460;
        Height = 290;
        Loaded += OnLoaded;
        SourceInitialized += OnSourceInitialized;

        Pill.MouseEnter += (_, _) => { _collapseDelay.Stop(); SetExpanded(true); };
        Pill.MouseLeave += (_, _) => { _collapseDelay.Stop(); _collapseDelay.Start(); };
        _collapseDelay.Tick += (_, _) => { _collapseDelay.Stop(); if (!Pill.IsMouseOver) SetExpanded(false); };
        _settings.Changed += () => { ApplyMode(); UpdateClock(); OnAiChanged(); _ = _ai.RefreshAsync(_settings); };

        PrevBtn.Click += async (_, _) => await _media.PreviousAsync();
        PlayBtn.Click += async (_, _) => await _media.TogglePlayPauseAsync();
        NextBtn.Click += async (_, _) => await _media.NextAsync();
        SettingsBtn.Click += (_, _) => SettingsWindow.ShowSingle(_settings);
        AiRefreshBtn.Click += async (_, _) => await _ai.RefreshAsync(_settings);
        AiProgressTrack.SizeChanged += (_, _) => UpdateAiProgressBar();

        _clockTimer.Tick += (_, _) => UpdateClock();
        _progressTimer.Tick += (_, _) => UpdateProgress();
        _topmostTimer.Tick += (_, _) => Win32.ReassertTopmost(_hwnd);
        _foregroundTimer.Tick += (_, _) => PollForeground();
        _aiTimer.Tick += async (_, _) => await _ai.RefreshAsync(_settings);
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Win32.AddExStyle(_hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        PositionWindow();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyMode();
        UpdateClock();
        _topmostTimer.Start();
        _foregroundTimer.Start();
        _ai.Changed += OnAiChanged;
        _aiTimer.Start();
        _media.Changed += OnMediaChanged;
        try { await _media.InitializeAsync(); } catch { /* GSMTC no disponible */ }
        OnMediaChanged();
        await _ai.RefreshAsync(_settings);
    }

    private void PositionWindow()
    {
        var area = SystemParameters.WorkArea; // monitor principal
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
        _ = area;
    }

    // ---------- Win32: sin foco + click-through fuera de la píldora ----------
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case Win32.WM_MOUSEACTIVATE:
                handled = true;
                return (IntPtr)Win32.MA_NOACTIVATE;

            case Win32.WM_NCHITTEST:
                long l = lParam.ToInt64();
                int x = (short)(l & 0xFFFF);
                int y = (short)((l >> 16) & 0xFFFF);
                var local = Pill.PointFromScreen(new Point(x, y));
                bool inside = local.X >= 0 && local.Y >= 0 &&
                              local.X <= Pill.ActualWidth && local.Y <= Pill.ActualHeight;
                handled = true;
                return (IntPtr)(inside ? Win32.HTCLIENT : Win32.HTTRANSPARENT);
        }
        return IntPtr.Zero;
    }

    // ---------- Animación spring ----------
    private void SetExpanded(bool expanded)
    {
        if (_expanded == expanded) return;
        _expanded = expanded;
        _spring.SetTarget(expanded ? 1 : 0);
        ExpandedView.IsHitTestVisible = expanded;
        if (expanded)
        {
            UpdateProgress();
            if (_settings.ShowAiUsage && (DateTime.UtcNow - _lastAiRefresh).TotalSeconds >= 15)
            {
                _lastAiRefresh = DateTime.UtcNow;
                _ = _ai.RefreshAsync(_settings);
            }
        }
        UpdateProgressTimer();
        StartAnimating();
    }

    private void StartAnimating()
    {
        if (_animating) return;
        _animating = true;
        _lastTick = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastTick == TimeSpan.Zero ? 1.0 / 60 : (now - _lastTick).TotalSeconds;
        _lastTick = now;
        bool movingExpand = _spring.Update(dt);
        bool movingMode = _modeSpring.Update(dt);
        ApplyPill(_spring.Value);
        if (!movingExpand && !movingMode)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
        }
    }

    private void PollForeground()
    {
        if (!_settings.AutoSwitch) { if (_hasMaximized) { _hasMaximized = false; ApplyMode(); } return; }
        bool? result = Win32.ForegroundIsMaximizedOnPrimary((uint)Environment.ProcessId);
        if (result is bool maximized && maximized != _hasMaximized)
        {
            _hasMaximized = maximized;
            ApplyMode();
        }
    }

    private (double w, double h, double r, double top) DimsFor(IslandMode mode) => mode switch
    {
        IslandMode.Bar => (110d, 5d, 2.5d, 2d),
        IslandMode.Wide => (_settings.ShowAiUsage ? 364d : 300d, 38d, 19d, 6d),
        _ => (_settings.ShowAiUsage ? 200d : 130d, 34d, 17d, 6d)
    };

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Dimensiones colapsadas actuales, a mitad de camino durante una transición de modo.</summary>
    private (double w, double h, double r, double top) CurrentCollapsed()
    {
        double t = _modeSpring.Value;
        return (Lerp(_fromDims.w, _toDims.w, t), Lerp(_fromDims.h, _toDims.h, t),
                Lerp(_fromDims.r, _toDims.r, t), Lerp(_fromDims.top, _toDims.top, t));
    }

    private void ApplyMode()
    {
        var newMode = _settings.EffectiveMode(_media.IsPlaying, _hasMaximized);
        var newDims = DimsFor(newMode);
        bool first = !_modeInitialized;
        if (!first && newMode == _mode && newDims == _toDims) return;

        var from = first ? newDims : CurrentCollapsed();
        _mode = newMode;
        _fromDims = from;
        _toDims = newDims;
        _modeInitialized = true;

        WideView.Width = _settings.ShowAiUsage ? 364d : 300d;
        CollapsedView.Visibility = _mode == IslandMode.Classic ? Visibility.Visible : Visibility.Collapsed;
        WideView.Visibility = _mode == IslandMode.Wide ? Visibility.Visible : Visibility.Collapsed;

        if (first)
        {
            _modeSpring.Snap(1);
            ApplyPill(_spring.Value);
        }
        else
        {
            _modeSpring.Snap(0);
            _modeSpring.SetTarget(1);
            StartAnimating();
        }
    }

    private void ApplyPill(double p)
    {
        var (collW, collH, collR, collTop) = CurrentCollapsed();
        double c = Math.Clamp(p, 0, 1);
        double top = Lerp(collTop, ExpandedTop, c);
        double w = Math.Max(Math.Max(collW, 2), Lerp(collW, ExpandedW, p));
        double h = Math.Max(Math.Max(collH, 2), Lerp(collH, ExpandedH, p));

        Pill.Width = w;
        Pill.Height = h;
        Pill.Margin = new Thickness(0, top, 0, 0);
        Pill.CornerRadius = new CornerRadius(Math.Clamp(Lerp(collR, ExpandedR, p), Math.Min(collR, ExpandedR), ExpandedR + 6));

        double modeFade = Math.Clamp((_modeSpring.Value - 0.25) / 0.75, 0, 1);
        ExpandedView.Opacity = Math.Clamp((c - 0.45) / 0.55, 0, 1);
        CollapsedHost.Opacity = _mode == IslandMode.Bar ? 0 : Math.Clamp(1 - c * 2.2, 0, 1) * modeFade;
    }

    // ---------- Reloj sincronizado al minuto ----------
    private void UpdateClock()
    {
        var now = DateTime.Now;
        string text = now.ToString(_settings.Use24Hour ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);
        CollapsedTime.Text = text;
        ExpandedTime.Text = text;
        WideTime.Text = text;
        var next = now.AddMinutes(1);
        next = new DateTime(next.Year, next.Month, next.Day, next.Hour, next.Minute, 0);
        _clockTimer.Stop();
        _clockTimer.Interval = next - now + TimeSpan.FromMilliseconds(50);
        _clockTimer.Start();
    }

    // ---------- Datos de medios ----------
    private void OnMediaChanged()
    {
        bool has = _media.HasSession && !string.IsNullOrEmpty(_media.Title);
        TitleText.Text = has ? _media.Title : "Nada en reproducción";
        ArtistText.Text = has ? _media.Artist : "";
        Cover.Source = _media.Thumbnail;
        WideCover.Source = _media.Thumbnail;
        WideTitle.Text = has ? (string.IsNullOrEmpty(_media.Artist) ? _media.Title : _media.Title + " · " + _media.Artist) : "";
        PlayBtn.Content = _media.IsPlaying ? "\uE769" : "\uE768";
        PlayingDot.Visibility = _media.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        PrevBtn.IsEnabled = PlayBtn.IsEnabled = NextBtn.IsEnabled = has;
        string trackKey = _media.Title + "|" + _media.Artist;
        if (trackKey != _shownTrack)
        {
            bool hadTrack = _shownTrack.Length > 1;
            _shownTrack = trackKey;
            if (hadTrack) FadeInTrackInfo();
        }
        if (_settings.EffectiveMode(_media.IsPlaying, _hasMaximized) != _mode) ApplyMode();
        UpdateProgress();
        UpdateProgressTimer();
    }

    private void FadeInTrackInfo()
    {
        foreach (UIElement el in new UIElement[] { Cover, TitleText, ArtistText, WideCover, WideTitle })
        {
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }

    private void UpdateProgressTimer()
    {
        if (_expanded && _media.IsPlaying) _progressTimer.Start();
        else _progressTimer.Stop();
    }

    private void UpdateProgress()
    {
        var pos = _media.CurrentPosition();
        var dur = _media.Duration;
        PosText.Text = Format(pos);
        DurText.Text = Format(dur);
        double trackWidth = Math.Max(0, ExpandedView.ActualWidth - 32 - 68 - 8);
        double ratio = dur.TotalSeconds > 0 ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1) : 0;
        ProgressFill.Width = trackWidth * ratio;
    }

    private static string Format(TimeSpan t)
        => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    // ---------- Cuota de IA ----------
    private void OnAiChanged()
    {
        _lastAiRefresh = DateTime.UtcNow;
        bool show = _settings.ShowAiUsage;
        AiRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        CollapsedAiBadge.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        WideAiBadge.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            ApplyPill(_spring.Value);
            return;
        }

        var q = _ai.Current;
        AiProviderText.Text = q.ProviderName;
        bool multiFamily = q.Families is { Count: > 0 };

        if (multiFamily)
        {
            AiStatusText.Text = string.IsNullOrEmpty(q.ResetText) ? q.StatusText : $"{q.StatusText} · {q.ResetText}";
        }
        else
        {
            AiStatusText.Text = string.IsNullOrEmpty(q.ResetText) ? q.StatusText : q.ResetText;
        }

        string badge;
        string detail;
        if (q.RemainingTokens.HasValue && q.LimitTokens is > 0)
        {
            string remStr = AiUsageService.FormatTokens(q.RemainingTokens.Value);
            string limStr = AiUsageService.FormatTokens(q.LimitTokens.Value);
            badge = q.RemainingPercent.HasValue ? $"\u2726 {q.RemainingPercent.Value:0}%" : $"\u2726 {remStr}";
            detail = multiFamily && q.RemainingPercent.HasValue
                ? $"5h {q.RemainingPercent.Value:0}%"
                : (q.LimitTokens == 100 && q.RemainingPercent.HasValue
                    ? $"{q.RemainingPercent.Value:0}%"
                    : $"{remStr} / {limStr}");
        }
        else if (q.RemainingPercent.HasValue)
        {
            badge = $"\u2726 {q.RemainingPercent.Value:0}%";
            detail = $"{q.RemainingPercent.Value:0}%";
        }
        else
        {
            badge = "\u2726 --";
            detail = "--";
        }

        CollapsedAiBadge.Text = badge;
        WideAiBadge.Text = badge;
        AiRemainingText.Text = detail;

        double pct = q.RemainingPercent ?? 0;

        if (multiFamily)
        {
            AiProgressTrack.Visibility = Visibility.Collapsed;
            AiFamiliesPanel.Visibility = Visibility.Visible;
            RenderAiFamilies(q.Families!);
        }
        else
        {
            AiProgressTrack.Visibility = Visibility.Visible;
            AiFamiliesPanel.Visibility = Visibility.Collapsed;
            UpdateAiProgressBar();
        }

        ApplyColorForPercent(AiProgressFill, pct, q.HasData);
        ApplyColorForPercent(CollapsedAiBadge, pct, q.HasData);
        ApplyColorForPercent(WideAiBadge, pct, q.HasData);
        ApplyPill(_spring.Value);
    }

    private void RenderAiFamilies(IReadOnlyList<AiFamilyQuota> families)
    {
        AiFamiliesPanel.Children.Clear();
        foreach (var fam in families)
        {
            var row = new System.Windows.Controls.Grid { Margin = new Thickness(0, 4, 0, 2) };
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var nameTb = new System.Windows.Controls.TextBlock
            {
                Text = fam.FamilyName,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            nameTb.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandPrimary");
            System.Windows.Controls.Grid.SetColumn(nameTb, 0);
            row.Children.Add(nameTb);

            var col5h = BuildWindowBar("5h", fam.Remaining5hPercent, fam.Used5hTokens, new Thickness(2, 0, 8, 0));
            System.Windows.Controls.Grid.SetColumn(col5h, 1);
            row.Children.Add(col5h);

            var col7d = BuildWindowBar("Sem", fam.Remaining7dPercent, fam.Used7dTokens, new Thickness(8, 0, 0, 0));
            System.Windows.Controls.Grid.SetColumn(col7d, 2);
            row.Children.Add(col7d);

            AiFamiliesPanel.Children.Add(row);
        }
    }

    private UIElement BuildWindowBar(string label, double remPct, long usedTokens, Thickness margin)
    {
        var stack = new System.Windows.Controls.StackPanel { Margin = margin, VerticalAlignment = VerticalAlignment.Center };

        var header = new System.Windows.Controls.Grid();
        var lbl = new System.Windows.Controls.TextBlock { Text = label, FontSize = 10 };
        lbl.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandSecondary");

        string rightTxt = usedTokens > 0
            ? $"{remPct:0}% · {AiUsageService.FormatTokens(usedTokens)}"
            : $"{remPct:0}%";
        var val = new System.Windows.Controls.TextBlock
        {
            Text = rightTxt,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        val.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandPrimary");

        header.Children.Add(lbl);
        header.Children.Add(val);
        stack.Children.Add(header);

        var track = new System.Windows.Controls.Grid { Height = 3.5, Margin = new Thickness(0, 2, 0, 0) };
        var bg = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(1.75) };
        bg.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "IslandTrack");

        var fill = new System.Windows.Controls.Border
        {
            CornerRadius = new CornerRadius(1.75),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 136 * Math.Clamp(remPct / 100.0, 0, 1)
        };
        ApplyColorForPercent(fill, remPct, true);

        track.SizeChanged += (_, _) =>
        {
            if (track.ActualWidth > 0)
                fill.Width = track.ActualWidth * Math.Clamp(remPct / 100.0, 0, 1);
        };

        track.Children.Add(bg);
        track.Children.Add(fill);
        stack.Children.Add(track);
        return stack;
    }

    private static void ApplyColorForPercent(DependencyObject el, double pct, bool hasData)
    {
        var prop = el is System.Windows.Controls.Border
            ? System.Windows.Controls.Border.BackgroundProperty
            : System.Windows.Controls.TextBlock.ForegroundProperty;

        if (hasData && pct < 15)
            el.SetValue(prop, new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)));
        else if (hasData && pct < 35)
            el.SetValue(prop, new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)));
        else if (el is FrameworkElement fe)
            fe.SetResourceReference(prop, "IslandAccent");
    }

    private void UpdateAiProgressBar()
    {
        var q = _ai.Current;
        if (!_settings.ShowAiUsage || !q.HasData || q.Families is { Count: > 0 })
        {
            AiProgressFill.Width = 0;
            return;
        }
        double barMax = AiProgressTrack.ActualWidth > 0 ? AiProgressTrack.ActualWidth : 260;
        double pct = q.RemainingPercent ?? 0;
        AiProgressFill.Width = barMax * Math.Clamp(pct / 100.0, 0, 1);
    }
}
