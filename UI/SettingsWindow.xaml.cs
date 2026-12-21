using System;
using System.Windows;
using System.Windows.Controls;
using DynamicIsland.Services;

namespace DynamicIsland.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    internal SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        StartWithWindows.IsChecked = Startup.IsEnabled;
        ExpandOnHover.IsChecked = settings.ExpandOnHover;
        HideInFullscreen.IsChecked = settings.HideInFullscreen;
        AlwaysOnTop.IsChecked = settings.AlwaysOnTop;
        HideInFullscreen.IsEnabled = !settings.AlwaysOnTop;
        ShowVolume.IsChecked = settings.ShowVolumeToasts;
        ShowBattery.IsChecked = settings.ShowBatteryToasts;
        ShowClipboard.IsChecked = settings.ShowClipboardToasts;
        ShowLyrics.IsChecked = settings.ShowLyrics;
        IdleCircle.IsChecked = settings.IdleCircle;

        // Every toggle applies and saves immediately; there is no OK button to forget.
        foreach (var box in new[] { ExpandOnHover, AlwaysOnTop, HideInFullscreen, ShowVolume, ShowBattery, ShowClipboard, ShowLyrics, IdleCircle })
            box.Click += (_, _) => SaveToggles();
        StartWithWindows.Click += (_, _) => ApplyStartup();

        SourceInitialized += (_, _) =>
        {
            // Dark title bar to match the window (DWMWA_USE_IMMERSIVE_DARK_MODE, Windows 10 20H1+).
            int on = 1;
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Interop.Native.DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
        };
    }

    private void SaveToggles()
    {
        _settings.ExpandOnHover = ExpandOnHover.IsChecked == true;
        _settings.HideInFullscreen = HideInFullscreen.IsChecked == true;
        _settings.AlwaysOnTop = AlwaysOnTop.IsChecked == true;
        HideInFullscreen.IsEnabled = !_settings.AlwaysOnTop; // staying on top means never hiding
        _settings.ShowVolumeToasts = ShowVolume.IsChecked == true;
        _settings.ShowBatteryToasts = ShowBattery.IsChecked == true;
        _settings.ShowClipboardToasts = ShowClipboard.IsChecked == true;
        _settings.ShowLyrics = ShowLyrics.IsChecked == true;
        _settings.IdleCircle = IdleCircle.IsChecked == true;
        _settings.Save();
    }

    private void ApplyStartup()
    {
        try
        {
            Startup.Set(StartWithWindows.IsChecked == true);
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            StartWithWindows.IsChecked = Startup.IsEnabled;
            ErrorText.Text = "Couldn't change the startup setting: " + ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
