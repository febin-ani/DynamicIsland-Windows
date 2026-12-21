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
using DynamicIsland.Services.Lyrics;

namespace DynamicIsland.UI;

public partial class IslandWindow : Window
{
    private enum Mode { Idle, Privacy, Compact, Toast, Magnifier, Expanded }
    private enum Tab { Media, Lyrics, Clipboard, Shelf, Tools }

    private readonly record struct Shape(double W, double H, double R);

    private readonly Shape CompactShape; // same height as idle: resting, the notch never grows taller
    private static readonly Shape ToastShape = new(320, 40, 20);
    private static readonly Shape MagnifierShape = new(380, 40, 20);
    // A line naming what uses the camera / microphone makes the expanded island a little taller.
    private Shape ExpandedShape => new(410, _priv.Any ? 238 : 214, 34);
    private Shape PrivacyShape => new(_idleW, _idleH, _idleH / 2);

    // Same Ctrl+Alt shortcuts as the original Dynamic Island.
    private enum Hotkey
    {
        Color = 1, Clipboard, Toggle, Settings, Lens, Zoom, Mode, Reset,
        ZoomInPlus, ZoomInNumpad, ZoomInUp, ZoomOutMinus, ZoomOutNumpad, ZoomOutDown,
        Escape, // registered only while a magnifier is on
    }

    private readonly AppSettings _settings;
    private readonly MediaService _media = new();
    private readonly AudioActivityService _audible = new();

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_SYSTEM_MINIMIZEEND = 0x0017, WINEVENT_OUTOFCONTEXT = 0;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    private WinEventProc? _foregroundHook; // kept in a field so the GC doesn't collect the callback
    private readonly System.Collections.Generic.List<IntPtr> _hooks = new();
    private MediaSnapshot? _systemMedia;
    private readonly VolumeService _volume = new();
    private readonly BatteryService _battery = new();
    private readonly PrivacyService _privacy = new();
    private PrivacyState _priv = PrivacyState.None;
    private readonly MagnifierController _magnifier = new();
    private ClipboardWatcher? _clipboard;
    private readonly FileShelf _shelf = new();
    private readonly LyricsService _lyrics = new();
    private readonly DispatcherTimer _lyricsTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    // Music apps report a new song's title before its length; wait for the details to settle (and for
    // quick skipping to stop) so each song is looked up once, with the right length.
    private readonly DispatcherTimer _lyricsDelay = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private LyricsResult? _lyricsResult;
    private string? _lyricsKey;          // the song the Lyrics tab is showing (or looking up)
    private int _lyricIndex = -2;        // current line; -2 = not placed yet
    private bool _lyricsGradientRunning;
    private HwndSource? _source;

    private readonly double _idleW, _idleH;
    // When idle the island rests as a small circle (setting IdleCircle), or as the IdleWidth pill.
    private Shape IdleShape => new(_settings.IdleCircle ? _idleH : _idleW, _idleH, _idleH / 2);
    private readonly Spring _w, _h, _r;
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
        // Idle size comes from settings.json (IdleWidth / IdleHeight); fully rounded ends.
        double iw = Math.Clamp(settings.IdleWidth, 60, 300), ih = Math.Clamp(settings.IdleHeight, 16, 60);
        _idleW = iw; _idleH = ih;
        if (settings.IdleCircle) iw = ih;
        CompactShape = new Shape(270, ih, ih / 2);
        _w = new Spring(iw); _h = new Spring(ih); _r = new Spring(ih / 2);
        InitializeComponent();
        Island.Width = iw;
        Island.Height = ih;
        Island.CornerRadius = new CornerRadius(ih / 2);
        ContentClip.Rect = new Rect(0, 0, iw, ih);
        ContentClip.RadiusX = ContentClip.RadiusY = ih / 2;

        _expandDelay.Tick += (_, _) => { _expandDelay.Stop(); SetExpanded(true); };
        _collapseDelay.Tick += (_, _) =>
        {
            _collapseDelay.Stop();
            if (!PointerOnIsland() && !_fileDragOver && !_draggingOut) SetExpanded(false);
        };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _toastActive = false;
            if (_magnifier.IsActive) ShowMagnifierStatus();
            Resolve();
        };
        _progressTimer.Tick += (_, _) => UpdateProgress();
        _fullscreenTimer.Tick += (_, _) => CheckFullscreen();
        // Tabs also switch when checked without a click (screen readers, UI Automation).
        MediaTab.Checked += (_, _) => SelectTab(Tab.Media);
        LyricsTab.Checked += (_, _) => SelectTab(Tab.Lyrics);
        _lyricsTimer.Tick += (_, _) => FollowLyrics();
        _lyricsDelay.Tick += (_, _) => { _lyricsDelay.Stop(); LookUpLyrics(); };
        _settings.Changed += UpdateLyrics;
        _settings.Changed += () => { if (_mode == Mode.Idle) ApplyMode(Mode.Idle); }; // circle on/off, live
        ClipTab.Checked += (_, _) => SelectTab(Tab.Clipboard);
        ShelfTab.Checked += (_, _) => SelectTab(Tab.Shelf);
        ToolsTab.Checked += (_, _) => SelectTab(Tab.Tools);
        ShelfList.ItemsSource = _shelf.Items;
        _shelf.Items.CollectionChanged += (_, _) => UpdateShelfEmpty();
        UpdateShelfEmpty();
        // Whenever another window comes to the front or is restored, put the island back above it at once
        // instead of waiting for the next fullscreen check.
        _foregroundHook = (_, _, _, _, _, _, _) =>
        {
            if (_settings.AlwaysOnTop && IsVisible && _source != null) Native.ReassertTopmost(_source.Handle);
        };
        _hooks.Add(SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _foregroundHook, 0, 0, WINEVENT_OUTOFCONTEXT));
        _hooks.Add(SetWinEventHook(EVENT_SYSTEM_MINIMIZEEND, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _foregroundHook, 0, 0, WINEVENT_OUTOFCONTEXT));

        SourceInitialized += OnSourceInitialized;
        Loaded += async (_, _) =>
        {
            PositionOnPrimary();
            BuildBarsAnimation();
            _fullscreenTimer.Start();
            await _media.StartAsync();
            _audible.Start();
        };
        Closed += (_, _) => Cleanup();
        DpiChanged += (_, _) => PositionOnPrimary();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _media.Changed += s => Dispatcher.BeginInvoke(() => { _systemMedia = s; ChooseMedia(); });
        _audible.Changed += () => Dispatcher.BeginInvoke(ChooseMedia);
        _volume.VolumeChanged += (level, muted) => Dispatcher.BeginInvoke(() => OnVolumeChanged(level, muted));
        _battery.Plugged += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "Charging"));
        _battery.Unplugged += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "On battery"));
        _battery.Low += s => Dispatcher.BeginInvoke(() => OnBatteryToast(s, "Battery low"));
        _privacy.Changed += () => Dispatcher.BeginInvoke(OnPrivacyChanged);
        _volume.Start();
        _battery.Start();
        _privacy.Start();

        _magnifier.Changed += OnMagnifierChanged;
        _magnifier.HideHostForSnapshot = HideForSnapshot;
    }

    // ---------- window plumbing ----------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.MakeToolWindow(hwnd); // no taskbar button, no Alt+Tab entry, never steals focus

        _source = HwndSource.FromHwnd(hwnd);
        _magnifier.HostHandle = hwnd;
        _source.AddHook(WndProc);

        _clipboard = new ClipboardWatcher(_source);
        _clipboard.Copied += OnCopied;
        _clipboard.History.CollectionChanged += OnClipHistoryChanged;
        ClipList.ItemsSource = _clipboard.History;

        RegisterHotkey(Hotkey.Color, 'X');
        RegisterHotkey(Hotkey.Clipboard, 'C');
        RegisterHotkey(Hotkey.Toggle, 'I');
        RegisterHotkey(Hotkey.Settings, 'S');
        RegisterHotkey(Hotkey.Lens, 'L');
        RegisterHotkey(Hotkey.Zoom, 'Z');
        RegisterHotkey(Hotkey.Mode, 'M');
        RegisterHotkey(Hotkey.Reset, '0');
        RegisterHotkey(Hotkey.ZoomInPlus, 0xBB, repeat: true);    // = / +
        RegisterHotkey(Hotkey.ZoomInNumpad, 0x6B, repeat: true);  // numpad +
        RegisterHotkey(Hotkey.ZoomInUp, 0x26, repeat: true);      // Up
        RegisterHotkey(Hotkey.ZoomOutMinus, 0xBD, repeat: true);  // -
        RegisterHotkey(Hotkey.ZoomOutNumpad, 0x6D, repeat: true); // numpad -
        RegisterHotkey(Hotkey.ZoomOutDown, 0x28, repeat: true);   // Down
    }

    private void RegisterHotkey(Hotkey id, uint vk, bool repeat = false, uint modifiers = Native.MOD_CONTROL | Native.MOD_ALT)
    {
        if (!repeat) modifiers |= Native.MOD_NOREPEAT;
        if (!Native.RegisterHotKey(_source!.Handle, (int)id, modifiers, vk))
            Log.Warn($"Hotkey {id} is taken by another app and won't work.");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            switch ((Hotkey)wParam.ToInt32())
            {
                case Hotkey.Color: PickColor(); break;
                case Hotkey.Clipboard: ShowClipboardPanel(); break;
                case Hotkey.Toggle: ToggleVisibility(); break;
                case Hotkey.Settings: SettingsRequested?.Invoke(); break;
                case Hotkey.Lens: _magnifier.Toggle(MagnifierMode.Lens); break;
                case Hotkey.Zoom: _magnifier.Toggle(MagnifierMode.Fullscreen); break;
                case Hotkey.Mode: _magnifier.SwitchMode(); break;
                case Hotkey.Reset or Hotkey.Escape: _magnifier.Stop(); break;
                case Hotkey.ZoomInPlus or Hotkey.ZoomInNumpad or Hotkey.ZoomInUp: _magnifier.ZoomIn(); break;
                case Hotkey.ZoomOutMinus or Hotkey.ZoomOutNumpad or Hotkey.ZoomOutDown: _magnifier.ZoomOut(); break;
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
        // Our own eyedropper, lens dimmer and zoom overlays cover the screen too; they must not hide the island.
        bool ownOverlay = _pickingColor || _magnifier.IsActive;
        if (_settings.HideInFullscreen && !_settings.AlwaysOnTop && !ownOverlay && Native.SHQueryUserNotificationState(out int state) == 0)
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
                  : _magnifier.IsActive ? Mode.Magnifier
                  : _nowPlaying != null ? Mode.Compact
                  : _priv.Any ? Mode.Privacy
                  : Mode.Idle;
        if (next != _mode) ApplyMode(next);
    }

    private void ApplyMode(Mode mode)
    {
        _mode = mode;
        var shape = mode switch
        {
            Mode.Compact => CompactShape,
            Mode.Privacy => PrivacyShape,
            Mode.Toast => ToastShape,
            Mode.Magnifier => MagnifierShape,
            Mode.Expanded => ExpandedShape,
            _ => IdleShape,
        };
        _w.Target = shape.W; _h.Target = shape.H; _r.Target = shape.R;
        StartAnimation();

        ShowPanel(CompactPanel, mode == Mode.Compact, shape);
        ShowPanel(PrivacyPanel, mode == Mode.Privacy, shape);
        ShowPanel(ToastPanel, mode is Mode.Toast or Mode.Magnifier, shape);
        MagnifierControls.Visibility = mode == Mode.Magnifier ? Visibility.Visible : Visibility.Collapsed;
        ToastValue.Visibility = mode == Mode.Magnifier ? Visibility.Collapsed : Visibility.Visible;
        if (mode == Mode.Magnifier) ShowMagnifierStatus();
        ShowPanel(ExpandedPanel, mode == Mode.Expanded, shape);
        UpdateBanner(mode);

        UpdateBars();
        if (mode == Mode.Expanded) { UpdateBattery(); UpdateProgress(); _progressTimer.Start(); }
        else _progressTimer.Stop();
        UpdateLyricsActivity(mode);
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
        if (_settings.ExpandOnHover && !_expanded && !_magnifier.IsActive) _expandDelay.Start();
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
        // Let the clipboard and shelf lists scroll; everywhere else the wheel is a volume knob.
        if (_expanded && (ClipView.Visibility == Visibility.Visible || ShelfView.Visibility == Visibility.Visible)) return;
        // Untimed lyrics scroll by hand; synced ones follow the song, so the wheel stays a volume knob there.
        if (_expanded && LyricsView.Visibility == Visibility.Visible && _lyricsResult?.State == LyricsState.Plain)
        {
            ScrollLyricsBy(e.Delta * 0.5);
            e.Handled = true;
            return;
        }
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
            if (_nowPlaying == null && _clipboard?.History.Count > 0) SelectTab(Tab.Clipboard);
        }
        Resolve();
    }

    private void ShowClipboardPanel()
    {
        if (_userHidden) ToggleVisibility();
        SelectTab(Tab.Clipboard);
        SetExpanded(true);
        // Opened from the keyboard: close on its own unless the pointer comes over.
        _collapseDelay.Interval = TimeSpan.FromSeconds(6);
        if (!Island.IsMouseOver) _collapseDelay.Start();
    }

    private void MediaTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Media);
    private void LyricsTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Lyrics);
    private void ClipTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Clipboard);
    private void ShelfTab_Click(object sender, RoutedEventArgs e)
    {
        _shelf.Prune(); // files moved or deleted since they were shelved (not done during drags: disk checks can stall)
        SelectTab(Tab.Shelf);
    }
    private void ToolsTab_Click(object sender, RoutedEventArgs e) => SelectTab(Tab.Tools);

    private void SelectTab(Tab tab)
    {
        MediaTab.IsChecked = tab == Tab.Media;
        LyricsTab.IsChecked = tab == Tab.Lyrics;
        ClipTab.IsChecked = tab == Tab.Clipboard;
        ShelfTab.IsChecked = tab == Tab.Shelf;
        ToolsTab.IsChecked = tab == Tab.Tools;
        MediaView.Visibility = tab == Tab.Media ? Visibility.Visible : Visibility.Collapsed;
        UpdateBanner();
        ClipView.Visibility = tab == Tab.Clipboard ? Visibility.Visible : Visibility.Collapsed;
        ShelfView.Visibility = tab == Tab.Shelf ? Visibility.Visible : Visibility.Collapsed;
        ToolsView.Visibility = tab == Tab.Tools ? Visibility.Visible : Visibility.Collapsed;
        LyricsView.Visibility = tab == Tab.Lyrics ? Visibility.Visible : Visibility.Collapsed;
        if (tab == Tab.Lyrics) // lines have no size until the view is laid out: place the current one after layout
            Dispatcher.BeginInvoke(() => { _lyricIndex = -2; FollowLyrics(); }, DispatcherPriority.Loaded);
        UpdateLyricsActivity();
    }

    /// <summary>
    /// Whether the pointer is really over the island. IsMouseOver goes stale during drag and drop,
    /// when OLE owns the mouse and WPF sees no moves, so read the cursor position instead.
    /// </summary>
    private bool PointerOnIsland()
    {
        if (!IsVisible) return false;
        var c = System.Windows.Forms.Cursor.Position;
        var p = Island.PointFromScreen(new Point(c.X, c.Y));
        return p.X >= 0 && p.Y >= 0 && p.X <= Island.ActualWidth && p.Y <= Island.ActualHeight;
    }

    // ---------- file shelf ----------

    private bool _fileDragOver;   // files from another app are being dragged over the island
    private bool _draggingOut;    // a shelf item is being dragged out of the island
    private ShelfItem? _pressedShelfItem;
    private Point _shelfPressPoint;

    private bool AcceptsFiles(DragEventArgs e)
    {
        if (_draggingOut || _magnifier.IsActive) return false;
        try { return e.Data.GetDataPresent(DataFormats.FileDrop); }
        catch (Exception ex) { Log.Warn($"Drag data unreadable: {ex.GetType().Name}"); return false; }
    }

    private void Island_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = AcceptsFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        _collapseDelay.Stop();
        if (e.Effects == DragDropEffects.None || _fileDragOver) return; // also raised on every move between children
        _fileDragOver = true;
        _expandDelay.Stop();
        SetExpanded(true);
        SelectTab(Tab.Shelf); // after expanding, which may pick its own tab
    }

    private void Island_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = AcceptsFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        _collapseDelay.Stop(); // still over the island, whatever is being dragged
        if (e.Effects != DragDropEffects.None) _fileDragOver = true;
    }

    private void Island_DragLeave(object sender, DragEventArgs e)
    {
        // Also raised when the drag moves between the island's own children; DragOver clears this again
        // if the pointer is still on the island, so only a real exit lets the delay collapse it.
        _fileDragOver = false;
        _collapseDelay.Interval = TimeSpan.FromMilliseconds(380);
        if (_expanded) _collapseDelay.Start();
    }

    private void Island_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _fileDragOver = false;
        try
        {
            if (AcceptsFiles(e) && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                _shelf.Add(paths);
                SelectTab(Tab.Shelf);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Shelf drop failed: {ex.GetType().Name}");
        }
        // Leave the shelf open a moment so the drop is visible, unless the pointer stays on it.
        _collapseDelay.Interval = TimeSpan.FromSeconds(1.5);
        _collapseDelay.Start();
    }

    private void ShelfItem_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedShelfItem = null;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return; // the remove button
        _pressedShelfItem = (sender as FrameworkElement)?.DataContext as ShelfItem;
        _shelfPressPoint = e.GetPosition(this);
    }

    private void ShelfItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedShelfItem == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { _pressedShelfItem = null; return; }
        var delta = e.GetPosition(this) - _shelfPressPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var item = _pressedShelfItem;
        _pressedShelfItem = null;
        if (!System.IO.File.Exists(item.Path) && !System.IO.Directory.Exists(item.Path))
        {
            _shelf.Remove(item);
            return;
        }

        _draggingOut = true;
        try
        {
            // Copy only: the receiving app gets the file, the original stays where it is.
            var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            Log.Warn($"Shelf drag failed: {ex.GetType().Name}");
        }
        finally
        {
            _draggingOut = false;
        }
        // The tick checks where the pointer really is, so this is safe if it came back onto the island.
        _collapseDelay.Interval = TimeSpan.FromMilliseconds(380);
        _collapseDelay.Start();
    }

    private static bool IsInsideButton(DependencyObject? d)
    {
        for (; d != null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : null)
            if (d is Button) return true;
        return false;
    }

    private void ShelfRemove_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is ShelfItem item) _shelf.Remove(item);
    }

    private void ClearShelf_Click(object sender, RoutedEventArgs e) => _shelf.Clear();

    private void UpdateShelfEmpty()
    {
        bool empty = _shelf.Items.Count == 0;
        ShelfEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ShelfHint.Visibility = ShelfClear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---------- magnifier ----------

    private void LensTool_Click(object sender, RoutedEventArgs e) => RunAfterCollapse(() => _magnifier.Start(MagnifierMode.Lens));
    private void ZoomTool_Click(object sender, RoutedEventArgs e) => RunAfterCollapse(() => _magnifier.Start(MagnifierMode.Fullscreen));
    private void ColorTool_Click(object sender, RoutedEventArgs e) => RunAfterCollapse(PickColor);

    /// <summary>Collapses the island first so tools that snapshot the screen don't capture it expanded.</summary>
    private void RunAfterCollapse(Action action)
    {
        SetExpanded(false);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { t.Stop(); action(); };
        t.Start();
    }

    public void ToggleLens() => _magnifier.Toggle(MagnifierMode.Lens);
    public void ToggleZoom() => _magnifier.Toggle(MagnifierMode.Fullscreen);

    private bool _escapeRegistered;

    private void OnMagnifierChanged()
    {
        // Esc ends the magnifier from anywhere, but is only taken from other apps while one is on.
        if (_source != null && _magnifier.IsActive != _escapeRegistered)
        {
            _escapeRegistered = _magnifier.IsActive;
            if (_escapeRegistered) RegisterHotkey(Hotkey.Escape, 0x1B, modifiers: 0);
            else Native.UnregisterHotKey(_source.Handle, (int)Hotkey.Escape);
        }

        if (_magnifier.IsActive)
        {
            _expandDelay.Stop();
            if (!_toastActive) ShowMagnifierStatus();
            else UpdateMagnifierControls();
            if (_userHidden) ToggleVisibility();
            if (_source != null) Native.ReassertTopmost(_source.Handle); // stay above the overlays
        }
        else
        {
            CheckFullscreen();
        }
        Resolve();
    }

    private void ShowMagnifierStatus()
    {
        bool lens = _magnifier.Mode == MagnifierMode.Lens;
        SetToastContent(lens ? "\uE71E" : "\uE740", lens ? "Magnifier lens" : "Presentation zoom",
            "", null, null);
        UpdateMagnifierControls();
    }

    private void UpdateMagnifierControls()
    {
        MagPercent.Text = $"{_magnifier.Percent}%";
        MagZoomInButton.IsEnabled = _magnifier.CanZoomIn;
        MagZoomOutButton.IsEnabled = _magnifier.CanZoomOut;
    }

    private void MagControls_MouseUp(object sender, MouseButtonEventArgs e) => e.Handled = true; // clicks in the strip never expand the island

    private void MagZoomOut_Click(object sender, RoutedEventArgs e) { e.Handled = true; _magnifier.ZoomOut(); }
    private void MagZoomIn_Click(object sender, RoutedEventArgs e) { e.Handled = true; _magnifier.ZoomIn(); }
    private void MagStop_Click(object sender, RoutedEventArgs e) { e.Handled = true; _magnifier.Stop(); }

    private IDisposable HideForSnapshot()
    {
        bool wasVisible = IsVisible;
        if (wasVisible)
        {
            Hide();
            MagNative.DwmFlush(); // wait for a frame without the island before the screenshot
        }
        return new Restore(() => { if (wasVisible) ApplyVisibility(); });
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    // ---------- toasts ----------

    private void ShowToast(string icon, string text, string value = "", double? meter = null, Color? swatch = null)
    {
        if (_expanded) return;
        SetToastContent(icon, text, value, meter, swatch);
        _toastActive = true;
        _toastTimer.Stop();
        _toastTimer.Start();
        Resolve();
    }

    private void SetToastContent(string icon, string text, string value, double? meter, Color? swatch)
    {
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

    /// <summary>
    /// Playing media reported to Windows wins (it has artwork and controls). Otherwise, an app that is
    /// audibly playing but doesn't report (some browsers, VLC 3, players) is shown from its window title.
    /// A paused reported session comes last.
    /// </summary>
    private void ChooseMedia()
    {
        var sys = _systemMedia;
        if (sys is { IsPlaying: true }) { OnMediaChanged(sys); return; }
        var a = _audible.Current;
        if (a != null)
        {
            OnMediaChanged(new MediaSnapshot(
                a.Title, a.Site, a.AppName, IsPlaying: true, IsVideo: a.Site.Length > 0,
                TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.Now, CanSeek: false, CanNext: false, CanPrevious: false,
                a.Icon, a.Accent, AudioOnly: true, Window: a.Window));
            return;
        }
        OnMediaChanged(sys);
    }

    private void OnMediaChanged(MediaSnapshot? s)
    {
        bool trackChanged = s?.Title != _nowPlaying?.Title || s?.Artist != _nowPlaying?.Artist;
        _nowPlaying = s;

        if (s != null)
        {
            CompactArt.Source = ExpandedArt.Source = s.Artwork;
            CompactTitle.Text = s.Title;
            MediaTitle.Text = s.Title;
            // Videos often have no artist: show the source (e.g. "Brave") there instead of a blank line.
            MediaArtist.Text = string.IsNullOrEmpty(s.Artist) ? s.AppName : s.Artist;
            MediaApp.Text = string.IsNullOrEmpty(s.Artist) ? "" : s.AppName;
            LayoutArtwork(s);
            NextButton.IsEnabled = s.CanNext;
            PreviousButton.IsEnabled = s.CanPrevious;
            NextButton.Opacity = s.CanNext ? 1 : 0.35;
            PreviousButton.Opacity = s.CanPrevious ? 1 : 0.35;
            ProgressTrack.Cursor = s.CanSeek ? Cursors.Hand : Cursors.Arrow;
            PlayPauseButton.Content = s.AudioOnly ? "\uE8A7" : s.IsPlaying ? "\uE769" : "\uE768";
            PlayPauseButton.ToolTip = s.AudioOnly ? $"Show {s.AppName}" : s.IsPlaying ? "Pause" : "Play";
            NextButton.Visibility = PreviousButton.Visibility = s.AudioOnly ? Visibility.Hidden : Visibility.Visible;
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
        UpdateBanner();
        UpdateLyrics();
    }

    // ---------------------------------------------------------------- lyrics

    /// <summary>Lyrics are opt-in, and only for songs: videos and sound-only finds have no lyrics to look up.</summary>
    private bool LyricsAllowed =>
        _settings.ShowLyrics && _nowPlaying is { IsVideo: false, AudioOnly: false } s && s.Artist.Length > 0;

    /// <summary>Shows or hides the Lyrics tab, and schedules a lookup when the song changes.</summary>
    private void UpdateLyrics()
    {
        bool allowed = LyricsAllowed;
        LyricsTab.Visibility = allowed ? Visibility.Visible : Visibility.Collapsed;
        if (!allowed)
        {
            _lyricsDelay.Stop();
            _lyricsKey = null;
            _lyricsResult = null;
            if (LyricsTab.IsChecked == true) SelectTab(Tab.Media);
            UpdateLyricsActivity();
            return;
        }

        var song = _nowPlaying!;
        UpdateLyricsColors(song.Accent); // the cover (and its color) often arrives after the title
        string key = LyricsService.KeyOf(song);
        if (key == _lyricsKey) return;
        _lyricsKey = key;
        ShowLyrics(LyricsResult.Of(key, LyricsState.Loading));
        _lyricsDelay.Stop();
        _lyricsDelay.Start();
    }

    private async void LookUpLyrics()
    {
        if (!LyricsAllowed) return;
        var song = _nowPlaying!;
        string key = LyricsService.KeyOf(song);
        if (key != _lyricsKey) return; // changed again; that change scheduled its own lookup

        LyricsResult result;
        try { result = await _lyrics.GetAsync(song); }
        catch (Exception ex)
        {
            Log.Warn($"Lyrics lookup failed: {ex.GetType().Name}");
            result = LyricsResult.Of(key, LyricsState.Unavailable);
        }
        if (result.Key != _lyricsKey || !LyricsAllowed) return; // the song changed, or lyrics were turned off, meanwhile
        ShowLyrics(result);
    }

    private void ShowLyrics(LyricsResult result)
    {
        _lyricsResult = result;
        _lyricIndex = -2;
        LyricsLines.Children.Clear();
        LyricsScroll.BeginAnimation(TranslateTransform.YProperty, null);
        LyricsScroll.Y = 0;
        LyricsStatus.Text = result.State switch
        {
            LyricsState.Loading => "Looking up lyrics\u2026",
            LyricsState.NotFound => "No lyrics found",
            LyricsState.Unavailable => "Lyrics unavailable",
            _ => "",
        };

        if (result.State == LyricsState.Synced)
            foreach (var line in result.Lines)
                LyricsLines.Children.Add(LyricText(line.Text.Length > 0 ? line.Text : "\u266A", 0.4)); // ♪ for an instrumental gap
        else if (result.State == LyricsState.Plain)
            foreach (var line in result.Plain.Replace("\r\n", "\n").Split('\n'))
                LyricsLines.Children.Add(LyricText(line, 0.85));

        if (LyricsView.IsVisible) Dispatcher.BeginInvoke(() => FollowLyrics(), DispatcherPriority.Loaded);
        UpdateLyricsActivity();
    }

    private static TextBlock LyricText(string text, double opacity) => new()
    {
        Text = text,
        Foreground = Brushes.White,
        FontSize = 17,
        FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 5, 2, 5),
        Opacity = opacity,
    };

    /// <summary>Brightens the line being sung and slides it to the middle of the view.</summary>
    private void FollowLyrics()
    {
        if (_lyricsResult is not { State: LyricsState.Synced } r || _nowPlaying == null || LyricsLines.Children.Count == 0) return;
        int i = Lrc.IndexAt(r.Lines, _nowPlaying.LivePosition);
        if (i == _lyricIndex) return;
        var line = (FrameworkElement)LyricsLines.Children[Math.Max(i, 0)];
        if (line.ActualHeight <= 0) return; // not laid out yet; try again on the next tick

        bool placed = _lyricIndex != -2;
        if (!placed)
        {
            // Placing afresh (tab reopened, new lyrics): whichever line was bright before may no longer be current.
            foreach (UIElement e in LyricsLines.Children) { e.BeginAnimation(OpacityProperty, null); e.Opacity = 0.4; }
        }
        else if (_lyricIndex >= 0 && _lyricIndex < LyricsLines.Children.Count) Fade(LyricsLines.Children[_lyricIndex], 0.4);
        _lyricIndex = i;
        if (i >= 0) Fade(LyricsLines.Children[i], 1);
        double top = line.TranslatePoint(new Point(0, 0), LyricsLines).Y;
        double target = LyricsViewport.ActualHeight / 2 - top - line.ActualHeight / 2;
        if (!placed) { LyricsScroll.BeginAnimation(TranslateTransform.YProperty, null); LyricsScroll.Y = target; return; }
        LyricsScroll.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(target, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        static void Fade(UIElement e, double to) =>
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(200)));
    }

    private void ScrollLyricsBy(double delta)
    {
        double min = Math.Min(0, LyricsViewport.ActualHeight - LyricsLines.ActualHeight);
        LyricsScroll.BeginAnimation(TranslateTransform.YProperty, null);
        LyricsScroll.Y = Math.Clamp(LyricsScroll.Y + delta, min, 0);
    }

    private void UpdateLyricsColors(Color accent)
    {
        static Color Scale(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
        LyricsStop0.Color = Scale(accent, 0.38); // dark enough for white text even when the accent is near-white
        LyricsStop1.Color = Scale(accent, 0.18);
    }

    /// <summary>The follow timer, backdrop and moving gradient run only while the Lyrics tab is on screen.</summary>
    private void UpdateLyricsActivity(Mode? mode = null)
    {
        bool onScreen = (mode ?? _mode) == Mode.Expanded && LyricsView.Visibility == Visibility.Visible;
        if (onScreen && _lyricsResult?.State == LyricsState.Synced) _lyricsTimer.Start(); else _lyricsTimer.Stop();

        double target = onScreen ? 1 : 0;
        if (!(LyricsBackdrop.Tag is double current && current == target))
        {
            LyricsBackdrop.Tag = target;
            LyricsBackdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(onScreen ? 320 : 120)));
        }

        if (onScreen == _lyricsGradientRunning) return;
        _lyricsGradientRunning = onScreen;
        if (onScreen)
        {
            var slow = TimeSpan.FromSeconds(12);
            LyricsGradient.BeginAnimation(LinearGradientBrush.StartPointProperty,
                new PointAnimation(new Point(0, 0), new Point(1, 0), slow) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            LyricsGradient.BeginAnimation(LinearGradientBrush.EndPointProperty,
                new PointAnimation(new Point(1, 1), new Point(0, 1), slow) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            LyricsGradient.BeginAnimation(LinearGradientBrush.StartPointProperty, null);
            LyricsGradient.BeginAnimation(LinearGradientBrush.EndPointProperty, null);
        }
    }

    /// <summary>
    /// The artwork fills the expanded Now Playing view as a soft, darkened banner. Not for app icons
    /// (audio-mixer finds), which look wrong blown up.
    /// </summary>
    private void UpdateBanner(Mode? mode = null)
    {
        var s = _nowPlaying;
        bool show = (mode ?? _mode) == Mode.Expanded && MediaTab.IsChecked == true
                    && s is { AudioOnly: false, Artwork: not null };
        if (show && !ReferenceEquals(BannerArt.Source, s!.Artwork)) BannerArt.Source = s.Artwork;
        double target = show ? 1 : 0;
        if (Banner.Tag is double current && current == target) return;
        Banner.Tag = target;
        Banner.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(show ? 320 : 120)));
    }

    /// <summary>Square covers stay square; wide video thumbnails get a 16:9 frame instead of a crop.</summary>
    private void LayoutArtwork(MediaSnapshot s)
    {
        bool wide = s.Artwork != null ? s.ArtAspect >= 1.3 : s.IsVideo;
        string glyph = s.IsVideo ? "\uE714" : "\uE8D6"; // video / music placeholder
        CompactArtGlyph.Text = ExpandedArtGlyph.Text = glyph;

        // Fits the notch height with 4 px above and below.
        double ch = Math.Max(12, CompactShape.H - 8), cw = wide ? Math.Round(ch * 16 / 9) : ch;
        CompactArtBox.Width = cw; CompactArtBox.Height = ch;
        CompactArtClip.Rect = new Rect(0, 0, cw, ch);

        double ew = wide ? 96 : 60, eh = wide ? 54 : 60;
        ExpandedArtBox.Width = ew; ExpandedArtBox.Height = eh;
        ExpandedArtClip.Rect = new Rect(0, 0, ew, eh);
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
        if (s == null || !s.CanSeek || ProgressTrack.ActualWidth <= 0) return;
        double frac = Math.Clamp(e.GetPosition(ProgressTrack).X / ProgressTrack.ActualWidth, 0, 1);
        _ = _media.Seek(TimeSpan.FromSeconds(s.Duration.TotalSeconds * frac));
        e.Handled = true;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_nowPlaying is { AudioOnly: true } s)
        {
            // Apps found through the audio mixer can't be controlled from outside; bring them up instead.
            if (s.Window != IntPtr.Zero)
            {
                if (IsIconic(s.Window)) ShowWindow(s.Window, 9 /* SW_RESTORE */);
                SetForegroundWindow(s.Window);
            }
            return;
        }
        _ = _media.TogglePlayPause();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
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

    // ---------- camera / microphone ----------

    private void OnPrivacyChanged()
    {
        _priv = _privacy.Current;
        PrivacyCam.Visibility = PrivacyRowCam.Visibility = _priv.Camera ? Visibility.Visible : Visibility.Collapsed;
        PrivacyMic.Visibility = PrivacyRowMic.Visibility = _priv.Mic ? Visibility.Visible : Visibility.Collapsed;
        PrivacyRow.Visibility = _priv.Any ? Visibility.Visible : Visibility.Collapsed;
        PrivacyMicApps.Text = string.Join(", ", _priv.MicApps);
        CompactPrivacyDot.Visibility = _priv.Any ? Visibility.Visible : Visibility.Collapsed;
        CompactPrivacyDot.Fill = (Brush)FindResource(_priv.Camera ? "CameraGreen" : "MicOrange");

        if (_mode == Mode.Expanded)
        {
            // Grow or shrink in place for the extra line, without replaying the whole expand.
            var shape = ExpandedShape;
            _h.Target = shape.H;
            ExpandedPanel.Height = shape.H - ExpandedPanel.Margin.Top - ExpandedPanel.Margin.Bottom;
            StartAnimation();
        }
        Resolve();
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
        foreach (var t in new[] { _expandDelay, _collapseDelay, _toastTimer, _progressTimer, _fullscreenTimer, _lyricsTimer, _lyricsDelay }) t.Stop();
        _settings.Changed -= UpdateLyrics;
        _lyrics.Dispose();
        _magnifier.Dispose();
        if (_source != null)
        {
            foreach (Hotkey id in Enum.GetValues<Hotkey>()) Native.UnregisterHotKey(_source.Handle, (int)id);
            _source.RemoveHook(WndProc);
        }
        _clipboard?.Dispose();
        _media.Dispose();
        _audible.Dispose();
        foreach (var h in _hooks) if (h != IntPtr.Zero) UnhookWinEvent(h);
        _volume.Dispose();
        _battery.Dispose();
        _privacy.Dispose();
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
