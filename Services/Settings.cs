using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DynamicIsland.Services;

internal sealed class AppSettings
{
    public bool ExpandOnHover { get; set; } = true;
    public bool ShowVolumeToasts { get; set; } = true;
    public bool ShowBatteryToasts { get; set; } = true;
    public bool ShowClipboardToasts { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    /// <summary>Never hide for fullscreen apps, and come back on top whenever another window takes the front.</summary>
    public bool AlwaysOnTop { get; set; } = true;
    /// <summary>Opt-in: the only setting that lets the app go online (to look up lyrics on lrclib.net).</summary>
    public bool ShowLyrics { get; set; } = false;
    /// <summary>Shrink to a small circle while nothing is happening.</summary>
    public bool IdleCircle { get; set; } = true;
    public double IdleWidth { get; set; } = 100;
    public double IdleHeight { get; set; } = 26;

    /// <summary>Raised after every save, so open windows can follow a change without a restart.</summary>
    public event Action? Changed;

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Log.Warn("Settings unreadable, using defaults: " + ex.Message);
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
        Changed?.Invoke();
    }
}

/// <summary>"Start with Windows" lives in the registry, not in settings.json, so it can't drift.</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DynamicIsland";

    private static string ExePath => Environment.ProcessPath ?? "";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string v &&
                   v.Trim('"').Equals(ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enable) key.SetValue(ValueName, $"\"{ExePath}\"");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
