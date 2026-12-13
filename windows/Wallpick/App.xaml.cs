using System.Windows.Input;
using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Wallpick;

public partial class App : Application
{
    const string Id = "wallpick-2f6c1a";
    PickerWindow? picker;
    SettingsWindow? settings;
    TaskbarIcon? tray;
    Mutex? mutex;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Write(e.Exception.ToString());
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var argv = Environment.GetCommandLineArgs();
        mutex = new Mutex(true, Id, out var first);
        var toggle = new EventWaitHandle(false, EventResetMode.AutoReset, Id + "-toggle");
        if (!first) { toggle.Set(); Environment.Exit(0); }

        var config = Config.Load();
        var library = new Library(config);
        picker = new PickerWindow(config, library);
        picker.SettingsRequested += OpenSettings;

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        new Thread(() => { while (toggle.WaitOne()) dispatcher.TryEnqueue(() => picker.Toggle()); }) { IsBackground = true }.Start();

        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem { Text = "Open picker", Command = new Command(() => picker.Toggle()) });
        menu.Items.Add(new MenuFlyoutItem { Text = "Settings", Command = new Command(OpenSettings) });
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Exit", Command = new Command(() => { tray?.Dispose(); Environment.Exit(0); }) });
        tray = new TaskbarIcon
        {
            ToolTipText = "wallpick",
            Icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "wallpick.ico")),
            ContextFlyout = menu,
            NoLeftClickDelay = true,
            LeftClickCommand = new Command(() => picker.Toggle()),
        };
        tray.ForceCreate(false);

        _ = library.ScanAsync();
        if (argv.Contains("--show")) picker.Toggle();
        if (argv.Contains("--settings")) OpenSettings();
    }

    void OpenSettings()
    {
        picker!.HidePicker();
        if (settings is null)
        {
            settings = new SettingsWindow(picker);
            settings.Closed += (_, _) => settings = null;
        }
        settings.Activate();
    }
}

sealed class Command(Action run) : ICommand
{
#pragma warning disable CS0067
    public event EventHandler? CanExecuteChanged;
#pragma warning restore CS0067
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => run();
}

static class Log
{
    public static void Write(string text)
    {
        try
        {
            Directory.CreateDirectory(Config.CacheDir);
            File.AppendAllText(Path.Combine(Config.CacheDir, "log.txt"), $"{DateTime.Now:s} {text}{Environment.NewLine}");
        }
        catch (IOException) { }
    }
}
