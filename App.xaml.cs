using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.UI;
using Forms = System.Windows.Forms;

namespace DynamicIsland;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private Forms.NotifyIcon? _tray;
    private IslandWindow? _island;
    private SettingsWindow? _settingsWindow;
    private AppSettings _settings = new();

    // Signals between instances: "--quit" (used by the installer) and "a second copy was launched".
    private const string QuitEventName = @"Local\DynamicIsland.Quit";
    private const string ActivateEventName = @"Local\DynamicIsland.Activate";
    private readonly System.Collections.Generic.List<RegisteredWaitHandle> _signalWaits = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        bool quit = Array.Exists(e.Args, a => a.Equals("--quit", StringComparison.OrdinalIgnoreCase));

        _singleInstance = new Mutex(true, @"Local\DynamicIsland.SingleInstance", out bool first);
        if (!first || quit)
        {
            // Hand off to the running copy: ask it to quit, or to show itself.
            if (EventWaitHandle.TryOpenExisting(quit ? QuitEventName : ActivateEventName, out var signal))
                using (signal) signal.Set();
            Shutdown();
            return;
        }

        ListenFor(QuitEventName, Quit);
        ListenFor(ActivateEventName, () =>
        {
            if (_island?.IsUserHidden == true) _island.ToggleVisibility();
            OpenSettings();
        });

        DispatcherUnhandledException += OnDispatcherException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Fatal", (Exception)a.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Unobserved task", a.Exception); a.SetObserved(); };

        base.OnStartup(e);
        Forms.Application.EnableVisualStyles();

        _settings = AppSettings.Load();
        _island = new IslandWindow(_settings);
        _island.SettingsRequested += OpenSettings;
        _island.Show();

        CreateTray();
    }

    private void ListenFor(string name, Action action)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        _signalWaits.Add(ThreadPool.RegisterWaitForSingleObject(signal,
            (_, _) => Dispatcher.BeginInvoke(action), null, Timeout.Infinite, executeOnlyOnce: false));
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        var toggle = new Forms.ToolStripMenuItem("Hide island\tCtrl+Alt+I", null, (_, _) => _island?.ToggleVisibility());
        menu.Items.Add(toggle);
        menu.Items.Add("Magnifier lens\tCtrl+Alt+L", null, (_, _) => _island?.ToggleLens());
        menu.Items.Add("Presentation zoom\tCtrl+Alt+Z", null, (_, _) => _island?.ToggleZoom());
        menu.Items.Add("Pick a color\tCtrl+Alt+X", null, (_, _) => _island?.PickColor());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        menu.Opening += (_, _) => toggle.Text = (_island?.IsUserHidden == true ? "Show island" : "Hide island") + "\tCtrl+Alt+I";

        using var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/island.ico"))!.Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(iconStream),
            Text = "Dynamic Island",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) OpenSettings(); };
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void Quit()
    {
        _settingsWindow?.Close();
        _island?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_tray != null)
        {
            _tray.Visible = false; // otherwise a ghost icon lingers until hovered
            _tray.Dispose();
        }
        foreach (var w in _signalWaits) w.Unregister(null);
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // A widget glitch should not kill the whole app; log it and carry on.
        Log.Error("Unhandled UI exception", e.Exception);
        e.Handled = true;
    }
}
