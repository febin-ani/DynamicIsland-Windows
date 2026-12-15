using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Interop;

namespace DynamicIsland.Services;

/// <summary>An app that is audibly playing something, found through the Windows audio mixer.</summary>
internal sealed record AudibleApp(
    string ProcessName,
    string AppName,
    string Title,
    string Site,
    IntPtr Window,
    ImageSource? Icon,
    Color Accent);

/// <summary>
/// Catches media from apps that don't report to Windows' media controls (some browser setups, VLC 3,
/// players, games): it reads each app's live audio level, the same data Volume Mixer shows, and takes
/// the title from that app's window. Sound has to last a moment, so notification blips are ignored.
/// Raises <see cref="Changed"/> on a thread-pool thread.
/// </summary>
internal sealed class AudioActivityService : IDisposable
{
    private const float AudibleLevel = 0.0015f;
    private static readonly TimeSpan StartAfter = TimeSpan.FromSeconds(1.5);  // sustained sound before showing
    private static readonly TimeSpan StopAfter = TimeSpan.FromSeconds(5);     // silence before hiding
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(500);

    private const int eRender = 0;
    private const int DEVICE_STATE_ACTIVE = 1;
    private const int CLSCTX_ALL = 0x17;

    // Never "media": ourselves, Windows' audio engine and shell sounds.
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "DynamicIsland", "audiodg", "System", "Idle", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "explorer", "SystemSettings", "LockApp", "RuntimeBroker",
    };

    private sealed class Activity
    {
        public DateTime FirstAudible;
        public DateTime LastAudible;
    }

    private readonly Dictionary<string, Activity> _activity = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (ImageSource? Icon, Color Accent)> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _ownPid = Environment.ProcessId;
    private readonly object _gate = new();
    private Timer? _timer;
    private int _polling;
    private IMMDeviceEnumerator? _devices;

    public AudibleApp? Current { get; private set; }
    public event Action? Changed;

    public void Start()
    {
        _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, Poll);
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return; // previous poll still running
        try
        {
            var levels = ReadLevels();
            var now = DateTime.UtcNow;
            AudibleApp? next;
            lock (_gate)
            {
                foreach (var (name, level) in levels)
                {
                    if (level < AudibleLevel) continue;
                    if (!_activity.TryGetValue(name, out var a) || now - a.LastAudible > StopAfter)
                        _activity[name] = a = new Activity { FirstAudible = now };
                    a.LastAudible = now;
                }
                foreach (var stale in _activity.Where(kv => now - kv.Value.LastAudible > StopAfter).Select(kv => kv.Key).ToList())
                    _activity.Remove(stale);

                var playing = _activity
                    .Where(kv => now - kv.Value.LastAudible <= StopAfter && kv.Value.LastAudible - kv.Value.FirstAudible >= StartAfter)
                    .OrderByDescending(kv => kv.Value.FirstAudible)
                    .Select(kv => kv.Key)
                    .ToList();

                // Stay on the app already shown while it plays; otherwise take the newest.
                string? pick = Current != null && playing.Contains(Current.ProcessName, StringComparer.OrdinalIgnoreCase)
                    ? Current.ProcessName
                    : playing.FirstOrDefault();
                next = pick == null ? null : Describe(pick);
            }

            if (!Equals(next, Current))
            {
                Current = next;
                Changed?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Audio activity poll failed: {ex.GetType().Name} {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    /// <summary>Peak level per process name across every active output device.</summary>
    private Dictionary<string, float> ReadLevels()
    {
        var result = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        _devices ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        if (_devices.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out var collection) != 0 || collection == null)
            return result;
        try
        {
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var device) != 0 || device == null) continue;
                try { ReadDevice(device, result); }
                finally { Marshal.ReleaseComObject(device); }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }
        return result;
    }

    private void ReadDevice(IMMDevice device, Dictionary<string, float> result)
    {
        var iid = typeof(IAudioSessionManager2).GUID;
        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var managerObj) != 0) return;
        var manager = (IAudioSessionManager2)managerObj;
        try
        {
            if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions == null) return;
            try
            {
                sessions.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    if (sessions.GetSession(i, out var obj) != 0 || obj == null) continue;
                    try
                    {
                        var control = (IAudioSessionControl2)obj;
                        if (control.IsSystemSoundsSession() == 0) continue; // S_OK means "yes, system sounds"
                        control.GetState(out int state);
                        if (state != 1) continue; // AudioSessionStateActive
                        control.GetProcessId(out uint pid);
                        if (pid == 0 || pid == _ownPid) continue;

                        var meter = (IAudioMeterInformation)obj;
                        meter.GetPeakValue(out float peak);

                        string? name = ProcessNameOf((int)pid);
                        if (name == null || Ignored.Contains(name)) continue;
                        result[name] = Math.Max(peak, result.TryGetValue(name, out var p) ? p : 0);
                    }
                    catch (InvalidCastException) { /* session without a meter */ }
                    finally { Marshal.ReleaseComObject(obj); }
                }
            }
            finally { Marshal.ReleaseComObject(sessions); }
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    private static string? ProcessNameOf(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch { return null; } // exited
    }

    // ---------- turning a process into something to show ----------

    private AudibleApp Describe(string processName)
    {
        string app = MediaService.FriendlyAppName(processName);
        var (title, site, hwnd) = FindTitle(processName, app);
        var (icon, accent) = IconFor(processName);
        return new AudibleApp(processName, app, title, site, hwnd, icon, accent);
    }

    private static readonly string[] Browsers = { "brave", "chrome", "msedge", "firefox", "opera", "vivaldi", "arc", "zen", "librewolf", "waterfox", "thorium", "chromium", "yandex" };

    private static readonly (string Pattern, string Site)[] Sites =
    {
        ("YouTube Music", "YouTube Music"), ("YouTube", "YouTube"), ("Netflix", "Netflix"), ("Twitch", "Twitch"),
        ("Prime Video", "Prime Video"), ("Disney+", "Disney+"), ("Hotstar", "Hotstar"), ("JioCinema", "JioCinema"),
        ("SoundCloud", "SoundCloud"), ("Spotify", "Spotify"), ("Apple Music", "Apple Music"), ("Deezer", "Deezer"),
        ("TIDAL", "TIDAL"), ("Vimeo", "Vimeo"), ("Kick", "Kick"), ("Crunchyroll", "Crunchyroll"), ("Gaana", "Gaana"),
        ("JioSaavn", "JioSaavn"), ("Instagram", "Instagram"), ("Facebook", "Facebook"), ("TikTok", "TikTok"),
        ("X", "X"), ("Reddit", "Reddit"), ("Dailymotion", "Dailymotion"), ("Bandcamp", "Bandcamp"),
    };

    /// <summary>Best window title for the app: a known media site wins, then the foreground window, then any.</summary>
    private static (string Title, string Site, IntPtr Window) FindTitle(string processName, string appName)
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(processName)) { pids.Add((uint)p.Id); p.Dispose(); }

        var candidates = new List<(string Title, string Site, IntPtr Hwnd)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (!pids.Contains(pid)) return true;
            int len = GetWindowTextLength(hwnd);
            if (len == 0) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(hwnd, sb, sb.Capacity);
            var (title, site) = CleanTitle(sb.ToString(), processName, appName);
            if (title.Length > 0) candidates.Add((title, site, hwnd));
            return true;
        }, IntPtr.Zero);

        var fg = GetForegroundWindow();
        var best = candidates.FirstOrDefault(c => c.Site.Length > 0);
        // A browser window's title is its front tab, which may not be the one playing (YouTube in a
        // background tab). Only trust it when it names a media site.
        if (best.Title == null && Browsers.Contains(processName.ToLowerInvariant()))
        {
            var any = candidates.FirstOrDefault(c => c.Hwnd == fg);
            return ("Playing audio", "", any.Title != null ? any.Hwnd : candidates.FirstOrDefault().Hwnd);
        }
        if (candidates.Count == 0) return ("Playing audio", "", IntPtr.Zero);
        if (best.Title == null) best = candidates.FirstOrDefault(c => c.Hwnd == fg);
        if (best.Title == null) best = candidates[0];
        return best;
    }

    /// <summary>
    /// "(3) Lo-fi beats - YouTube - Brave" -> ("Lo-fi beats", "YouTube").
    /// Also handles Edge's "and 2 more pages - Personal - Microsoft Edge" and Firefox's " — Mozilla Firefox".
    /// </summary>
    internal static (string Title, string Site) CleanTitle(string raw, string processName, string appName)
    {
        string t = raw.Replace('​', ' ').Trim();
        t = Regex.Replace(t, @"^\(\d+\+?\)\s*", "");                 // unread counter
        t = Regex.Replace(t, @"^[▶⏸■♪♫🔊\s]+", ""); // play/speaker marks some sites add

        var parts = Regex.Split(t, @"\s+[-–—|]\s+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        bool isBrowser = Browsers.Contains(processName.ToLowerInvariant());

        // Drop the app's own name and, for browsers, profile names / "and N more pages" from the end.
        while (parts.Count > 1)
        {
            string last = parts[^1];
            bool isApp = last.Contains(appName, StringComparison.OrdinalIgnoreCase)
                      || last.Contains(processName, StringComparison.OrdinalIgnoreCase)
                      || (isBrowser && Regex.IsMatch(last, @"(Google Chrome|Microsoft\s*Edge|Mozilla Firefox|Brave|Opera|Vivaldi)", RegexOptions.IgnoreCase));
            bool isProfile = isBrowser && (Regex.IsMatch(last, @"^(Personal|Work|Profile \d+|Guest|InPrivate|Private Browsing)$", RegexOptions.IgnoreCase));
            if (isApp || isProfile) parts.RemoveAt(parts.Count - 1);
            else break;
        }
        if (parts.Count == 0) return ("", "");
        parts[^1] = Regex.Replace(parts[^1], @"\s+and \d+ more pages?$", "", RegexOptions.IgnoreCase);

        string site = "";
        if (parts.Count > 1)
        {
            foreach (var (pattern, name) in Sites)
            {
                if (parts[^1].Equals(pattern, StringComparison.OrdinalIgnoreCase))
                {
                    site = name;
                    parts.RemoveAt(parts.Count - 1);
                    break;
                }
            }
        }
        string title = string.Join(" - ", parts).Trim();
        if (title.Equals(appName, StringComparison.OrdinalIgnoreCase)) return ("", "");
        return (title, site);
    }

    private (ImageSource?, Color) IconFor(string processName)
    {
        if (_icons.TryGetValue(processName, out var cached)) return cached;
        (ImageSource?, Color) result = (null, Color.FromRgb(0xF2, 0xF2, 0xF7));
        try
        {
            var proc = Process.GetProcessesByName(processName).FirstOrDefault();
            string? path = proc?.MainModule?.FileName;
            proc?.Dispose();
            if (path != null)
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    using var big = new System.Drawing.Icon(icon, 64, 64);
                    var src = Imaging.CreateBitmapSourceFromHIcon(big.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    result = (src, MediaService.AccentOf(src));
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Icon for {processName} unavailable: {ex.Message}");
        }
        _icons[processName] = result;
        return result;
    }

    // ---------- Win32 ----------

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
        if (_devices != null)
        {
            try { Marshal.ReleaseComObject(_devices); } catch { }
            _devices = null;
        }
    }
}
