using System;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicIsland.Interop;
using DynamicIsland.Services;

namespace DynamicIsland.UI;

public partial class IslandWindow : Window
{
    private enum Mode { Idle, Compact, Toast, Expanded }

    private readonly record struct Shape(double W, double H, double R);

    private static readonly Shape IdleShape = new(120, 32, 16);
    private static readonly Shape CompactShape = new(270, 36, 18);
    private static readonly Shape ToastShape = new(320, 40, 20);
    private static readonly Shape ExpandedShape = new(410, 214, 34);

    private const int HotkeyColor = 1, HotkeyClipboard = 2, HotkeyToggle = 3;

    private readonly AppSettings _settings;
    private readonly MediaService _media = new();
    private readonly VolumeService _volume = new();
    private readonly BatteryService _battery = new();
    private ClipboardWatcher? _clipboard;
    private HwndSource? _source;

    private readonly Spring _w = new(IdleShape.W), _h = new(IdleShape.H), _r = new(IdleShape.R);
    private bool _animating;
    private TimeSpan _lastFrame;

    private Mode _mode = Mode.Idle;
    private bool _expanded;
    private bool _toastActive;
    private bool _userHidden;
    private bool _fullscreenHidden;
    private bool _pickingColor;
    private MediaSnapshot? _nowPlaying;

    private readonly DispatcherTimer _expandDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer _collapseDelay = new() { Interval = TimeSpan.FromMilliseconds(380) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(1900) };
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _fullscreenTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private Storyboard? _bars;

    public event Action? SettingsRequested;

    internal IslandWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _expandDelay.Tick += (_, _) => { _expandDelay.Stop(); SetExpanded(true); };
        _collapseDelay.Tick += (_, _) => { _collapseDelay.Stop(); if (!Island.IsMouseOver) SetExpanded(false); };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toastActive = false; Resolve(); };
        _progressTimer.Tick += (_, _) => UpdateProgress();
        _fullscreenTimer.Tick += (_, _) => CheckFullscreen();

        SourceInitialized += OnSourceInitialized;
        Loaded += async (_, _) =>
        {
            PositionOnPrimary();
            BuildBarsAnimation();
            _fullscreenTimer.Start();
            await _media.StartAsync();
        };
        Closed += (_, _) => Cleanup();
        DpiChanged += (_, _) => PositionOnPrimary();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _media.Changed += s => Dispatcher.BeginInvoke(() => OnMediaChanged(s));
        _volume.VolumeChanged += (level, muted) => Dispatcher.BeginInvoke(() => OnVolumeChanged(level, muted));
        _battery.Plugged += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "Charging"));
        _battery.Unplugged += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "On battery"));
        _battery.Low += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "Battery low"));
        _volume.Start();
        _battery.Start();
    }

    // ---------- window plumbing ----------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.MakeToolWindow(hwnd); // no taskbar button, no Alt+Tab entry, never steals focus

        _source = HwndSource.FromHwnd(hwnd);
        _source.AddHook(WndProc);

        _clipboard = new ClipboardWatcher(_source);
        _clipboard.Copied += OnCopied;
        _clipboard.History.CollectionChanged += OnClipHistoryChanged;
        ClipList.ItemsSource = _clipboard.History;

        RegisterHotkey(HotkeyColor, 'C', "Ctrl+Alt+C");
        RegisterHotkey(HotkeyClipboard, 'V', "Ctrl+Alt+V");
        RegisterHotkey(HotkeyToggle, 'I', "Ctrl+Alt+I");
    }

    private void RegisterHotkey(int id, char key, string label)
    {
        if (!Native.RegisterHotKey(_source!.Handle, id, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, key))
            Log.Warn($"Hotkey {label} is taken by another app and won't work.");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case HotkeyColor: PickColor(); break;
                case HotkeyClipboard: ShowClipboardPanel(); break;
                case HotkeyToggle: ToggleVisibility(); break;
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(PositionOnPrimary);

    private void PositionOnPrimary()
    {
        // WPF coordinates are DIPs relative to the primary monitor, whose top-left is (0,0).
        Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2);
        Top = 0;
    }

    private void CheckFullscreen()
    {
        bool fullscreen = false;
        // Our own eyedropper overlay is fullscreen too; it must not hide the island.
        if (_settings.HideInFullscreen && !_pickingColor && Native.SHQueryUserNotificationState(out int state) == 0)
            fullscreen = state is 2 or 3 or 4;

        if (fullscreen != _fullscreenHidden)
        {
            _fullscreenHidden = fullscreen;
            ApplyVisibility();
        }

        if (IsVisible && _source != null) Native.ReassertTopmost(_source.Handle);
    }

    public void ToggleVisibility()
    {
        _userHidden = !_userHidden;
        ApplyVisibility();
    }

    public bool IsUserHidden => _userHidden;

    private void ApplyVisibility()
    {
        bool show = !_userHidden && !_fullscreenHidden;
        if (show && !IsVisible) Show();
        else if (!show && IsVisible) Hide();
    }

    // ---------- state machine ----------

    private void Resolve()
    {
        Mode next = _expanded ? Mode.Expanded
                  : _toastActive ? Mode.Toast
                  : _nowPlaying != null ? Mode.Compact
                  : Mode.Idle;
        if (next != _mode) ApplyMode(next);
    }

    private void ApplyMode(Mode mode)
    {
        _mode = mode;
        var shape = mode switch
        {
            Mode.Compact => CompactShape,
            Mode.Toast => ToastShape,
            Mode.Expanded => ExpandedShape,
            _ => IdleShape,
        };
        _w.Target = shape.W; _h.Target = shape.H; _r.Target = shape.R;
        StartAnimation();

        ShowPanel(CompactPanel, mode == Mode.Compact, shape);
        ShowPanel(ToastPanel, mode == Mode.Toast, shape);
        ShowPanel(ExpandedPanel, mode == Mode.Expanded, shape);

        UpdateBars();
        if (mode == Mode.Expanded) { UpdateBattery(); UpdateProgress(); _progressTimer.Start(); }
        else _progressTimer.Stop();
    }

    private static void ShowPanel(FrameworkElement panel, bool visible, Shape shape)
    {
        if (!visible)
        {
            panel.BeginAnimation(OpacityProperty, null);
            panel.Visibility = Visibility.Collapsed;
            return;
        }
        // Fix the panel at its final size so it is revealed by the growing clip instead of reflowing.
        panel.Width = shape.W - panel.Margin.Left - panel.Margin.Right;
        panel.Height = shape.H - panel.Margin.Top - panel.Margin.Bottom;
        panel.Visibility = Visibility.Visible;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            BeginTime = TimeSpan.FromMilliseconds(70),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private void StartAnimation()
    {
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : (now - _lastFrame).TotalSeconds;
        _lastFrame = now;

        _w.Update(dt); _h.Update(dt); _r.Update(dt);

        double w = Math.Max(20, _w.Value), h = Math.Max(20, _h.Value);
        double r = Math.Clamp(_r.Value, 0, h / 2);
        Island.Width = w;
        Island.Height = h;
        Island.CornerRadius = new CornerRadius(r);
        ContentClip.Rect = new Rect(0, 0, w, h);
        ContentClip.RadiusX = ContentClip.RadiusY = r;

        if (_w.IsSettled && _h.IsSettled && _r.IsSettled)
        {
            CompositionTarget.Rendering -= OnFrame;
            _animating = false;
        }
    }

    // ---------- hover / click ----------

    private void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseDelay.Stop();
        _collapseDelay.Interval = TimeSpan.FromMilliseconds(380);
        if (_settings.ExpandOnHover && !_expanded) _expandDelay.Start();
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        _expandDelay.Stop();
        if (_expanded) _collapseDelay.Start();
    }

    private void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_expanded)
        {
            _expandDelay.Stop();
            SetExpanded(true);
        }
    }

    private void Island_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        SettingsRequested?.Invoke();
        e.Handled = true;
    }

    private void Island_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Let the clipboard list scroll; everywhere else the wheel is a volume knob.
        if (_expanded && ClipView.Visibility == Visibility.Visible) return;
        _volume.Nudge(e.Delta > 0 ? 0.04f : -0.04f);
        e.Handled = true;
    }

    private void SetExpanded(bool expanded)
    {
        if (_expanded == expanded) return;
        _expanded = expanded;
        if (expanded)
        {
            _toastTimer.Stop();
            _toastActive = false;
            if (_nowPlaying == null && _clipboard?.History.Count > 0) SelectTab(clipboard: true);
        }
        Resolve();
    }

    private void ShowClipboardPanel()
    {
        if (_userHidden) ToggleVisibility();
        SelectTab(clipboard: true);
        SetExpanded(true);
        // Opened from the keyboard: close on its own unless the pointer comes over.
        _collapseDelay.Interval = TimeSpan.FromSeconds(6);
        if (!Island.IsMouseOver) _collapseDelay.Start();
    }

    private void MediaTab_Click(object sender, RoutedEventArgs e) => SelectTab(clipboard: false);
    private void ClipTab_Click(object sender, RoutedEventArgs e) => SelectTab(clipboard: true);

    private void SelectTab(bool clipboard)
    {
        MediaTab.IsChecked = !clipboard;
        ClipTab.IsChecked = clipboard;
        MediaView.Visibility = clipboard ? Visibility.Collapsed : Visibility.Visible;
        ClipView.Visibility = clipboard ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- toasts ----------

    private void ShowToast(string icon, string text, string value = "", double? meter = null, Color? swatch = null)
    {
        if (_expanded) return;

        ToastIcon.Text = icon;
        ToastIcon.Visibility = swatch == null ? Visibility.Visible : Visibility.Collapsed;
        ToastSwatch.Visibility = swatch == null ? Visibility.Collapsed : Visibility.Visible;
        if (swatch != null) ToastSwatch.Fill = new SolidColorBrush(swatch.Value);

        ToastText.Text = text;
        ToastText.Visibility = meter == null ? Visibility.Visible : Visibility.Collapsed;
        ToastMeter.Visibility = meter == null ? Visibility.Collapsed : Visibility.Visible;
        if (meter != null)
        {
            ToastMeterScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(Math.Clamp(meter.Value, 0, 1), TimeSpan.FromMilliseconds(120)));
        }
        ToastValue.Text = value;

        _toastActive = true;
        _toastTimer.Stop();
        _toastTimer.Start();
        Resolve();
    }

    private void OnVolumeChanged(float level, bool muted)
    {
        if (!_settings.ShowVolumeToasts) return;
        int pct = (int)Math.Round(level * 100);
        string icon = muted || pct == 0 ? "" : pct < 34 ? "" : pct < 67 ? "" : "";
        ShowToast(icon, "", muted ? "Muted" : $"{pct}%", muted ? 0 : level);
    }

    private void OnBatteryToast(BatteryState s, string label)
    {
        if (!_settings.ShowBatteryToasts) return;
        ShowToast(BatteryGlyph(s), label, $"{s.Percent}%");
    }

    private void OnCopied(string text)
    {
        if (!_settings.ShowClipboardToasts || _pickingColor) return;
        string preview = OneLine.Collapse(text, 60);
        ShowToast("", "Copied", preview.Length > 26 ? preview[..26] + "…" : preview);
    }

    private void OnClipHistoryChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        ClipEmpty.Visibility = _clipboard!.History.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void ClipItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: string text } && _clipboard != null)
        {
            if (_clipboard.Restore(text))
            {
                SetExpanded(false);
                ShowToast("", "Copied back to clipboard");
            }
            ClipList.ScrollIntoView(_clipboard.History.FirstOrDefault());
        }
        e.Handled = true;
    }

    private void ClearClipboard_Click(object sender, RoutedEventArgs e) => _clipboard?.Clear();

    private void PickColor_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        // Let the island collapse before the screen is frozen, so it isn't in the screenshot expanded.
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { t.Stop(); PickColor(); };
        t.Start();
    }

    public void PickColor()
    {
        if (_pickingColor) return;
        _pickingColor = true;
        var overlay = new EyedropperOverlay(color =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (color is { } c)
                {
                    string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                    _clipboard?.Restore(hex);
                    ShowToast("", "Color copied", hex, swatch: Color.FromRgb(c.R, c.G, c.B));
                }
                _pickingColor = false;
                if (_source != null) Native.ReassertTopmost(_source.Handle);
            });
        });
        overlay.Show();
    }

    // ---------- media ----------

    private void OnMediaChanged(MediaSnapshot? s)
    {
        bool trackChanged = s?.Title != _nowPlaying?.Title || s?.Artist != _nowPlaying?.Artist;
        _nowPlaying = s;

        if (s != null)
        {
            CompactArt.Source = ExpandedArt.Source = s.Artwork;
            CompactTitle.Text = s.Title;
            MediaTitle.Text = s.Title;
            MediaArtist.Text = s.Artist;
            MediaApp.Text = s.AppName;
            PlayPauseButton.Content = s.IsPlaying ? "" : "";
            PlayPauseButton.ToolTip = s.IsPlaying ? "Pause" : "Play";
            var accent = new SolidColorBrush(s.Accent);
            accent.Freeze();
            foreach (var bar in Bars.Children.OfType<Rectangle>()) bar.Fill = accent;
            ProgressRow.Visibility = s.Duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Hidden;
        }

        NothingPlaying.Visibility = s == null ? Visibility.Visible : Visibility.Collapsed;
        foreach (UIElement child in MediaView.Children)
            if (child != NothingPlaying) child.Visibility = s == null ? Visibility.Hidden : Visibility.Visible;
        if (s != null && s.Duration <= TimeSpan.Zero) ProgressRow.Visibility = Visibility.Hidden;

        if (trackChanged && s != null && !_expanded && _mode != Mode.Compact)
            _toastActive = false; // a new song beats a stale toast

        UpdateProgress();
        UpdateBars();
        Resolve();
    }

    private void UpdateProgress()
    {
        var s = _nowPlaying;
        if (s == null || s.Duration <= TimeSpan.Zero) return;
        var pos = s.LivePosition;
        ProgressScale.ScaleX = Math.Clamp(pos.TotalSeconds / s.Duration.TotalSeconds, 0, 1);
        ElapsedText.Text = Format(pos);
        RemainingText.Text = "-" + Format(s.Duration - pos);
    }

    private static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private void ProgressTrack_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var s = _nowPlaying;
        if (s == null || s.Duration <= TimeSpan.Zero || ProgressTrack.ActualWidth <= 0) return;
        double frac = Math.Clamp(e.GetPosition(ProgressTrack).X / ProgressTrack.ActualWidth, 0, 1);
        _ = _media.Seek(TimeSpan.FromSeconds(s.Duration.TotalSeconds * frac));
        e.Handled = true;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => _ = _media.TogglePlayPause();
    private void Next_Click(object sender, RoutedEventArgs e) => _ = _media.Next();
    private void Previous_Click(object sender, RoutedEventArgs e) => _ = _media.Previous();

    private void BuildBarsAnimation()
    {
        _bars = new Storyboard();
        double[] periods = { 0.42, 0.55, 0.38, 0.6 };
        var bars = Bars.Children.OfType<Rectangle>().ToArray();
        for (int i = 0; i < bars.Length; i++)
        {
            var anim = new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(periods[i]))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Storyboard.SetTarget(anim, bars[i]);
            Storyboard.SetTargetProperty(anim, new PropertyPath("RenderTransform.ScaleY"));
            _bars.Children.Add(anim);
        }
    }

    private bool _barsRunning;

    private void UpdateBars()
    {
        if (_bars == null) return;
        bool run = _mode == Mode.Compact && _nowPlaying?.IsPlaying == true;
        if (run == _barsRunning) return;
        _barsRunning = run;
        if (run) _bars.Begin(this, isControllable: true);
        else _bars.Stop(this);
        Bars.Opacity = run ? 1 : 0.5;
    }

    // ---------- battery ----------

    private void UpdateBattery()
    {
        var s = _battery.Current;
        BatteryBadge.Visibility = s.HasBattery ? Visibility.Visible : Visibility.Collapsed;
        if (!s.HasBattery) return;
        BatteryText.Text = $"{s.Percent}%";
        BatteryIcon.Text = BatteryGlyph(s);
        BatteryIcon.Foreground = !s.Charging && s.Percent <= 20 ? Brushes.OrangeRed : Brushes.White;
    }

    private static string BatteryGlyph(BatteryState s)
    {
        int step = Math.Clamp(s.Percent / 10, 0, 10);
        return ((char)((s.Charging ? 0xEBAB : 0xEBA0) + step)).ToString();
    }

    // ---------- teardown ----------

    private void Cleanup()
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        if (_animating) CompositionTarget.Rendering -= OnFrame;
        foreach (var t in new[] { _expandDelay, _collapseDelay, _toastTimer, _progressTimer, _fullscreenTimer }) t.Stop();
        if (_source != null)
        {
            Native.UnregisterHotKey(_source.Handle, HotkeyColor);
            Native.UnregisterHotKey(_source.Handle, HotkeyClipboard);
            Native.UnregisterHotKey(_source.Handle, HotkeyToggle);
            _source.RemoveHook(WndProc);
        }
        _clipboard?.Dispose();
        _media.Dispose();
        _volume.Dispose();
        _battery.Dispose();
    }
}

/// <summary>Shows multi-line clipboard text as one line.</summary>
public sealed class OneLine : IValueConverter
{
    public static OneLine Instance { get; } = new();

    public static string Collapse(string text, int max)
    {
        var s = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > max ? s[..max] + "…" : s;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string s ? Collapse(s, 200) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
