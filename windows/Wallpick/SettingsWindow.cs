using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace Wallpick;

/// <summary>Windows 11 style settings: Mica, a side bar and one card per setting. Saves as you change.</summary>
public sealed class SettingsWindow : Window
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly PickerWindow picker;
    readonly Config config;
    readonly StackPanel page = new() { Spacing = 6, Padding = new Thickness(24, 8, 24, 24) };

    public SettingsWindow(PickerWindow picker)
    {
        this.picker = picker;
        config = picker.Config;
        Title = "wallpick settings";
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "wallpick.ico"));
        var scale = Native.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(1000 * scale), (int)(720 * scale)));

        var navigation = new NavigationView
        {
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsSettingsVisible = false,
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            OpenPaneLength = 220,
            IsPaneToggleButtonVisible = false,
            Content = new ScrollViewer { Content = page, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
        };
        foreach (var (name, glyph) in new[] { ("General", ""), ("Appearance", ""), ("Background", ""), ("Animation", "") })
            navigation.MenuItems.Add(new NavigationViewItem { Content = name, Icon = new FontIcon { Glyph = glyph } });
        navigation.SelectionChanged += (_, e) => Show((string)((NavigationViewItem)e.SelectedItem).Content);
        navigation.SelectedItem = navigation.MenuItems[0];
        Content = navigation;
    }

    void Show(string section)
    {
        page.Children.Clear();
        page.Children.Add(new TextBlock { Text = section, FontSize = 28, Margin = new Thickness(0, 0, 0, 12) });
        switch (section)
        {
            case "General":
                Folder();
                Hotkey();
                Autostart();
                break;
            case "Appearance":
                Number("Selected card width", "card_width", 620, 300, 1100, 10);
                Number("Other cards width", "strip_width", 140, 60, 300, 5);
                Number("Height", "height", 0.56, 0.3, 0.8, 0.01);
                Number("Slant (0 is straight)", "slant", -0.1, -0.3, 0.3, 0.01);
                Number("Corner radius", "radius", 14, 0, 40, 1);
                Card("Accent color", Box("accent", "auto", "auto or #cba6f7"));
                Switch("Show tabs", "show_tabs");
                Switch("Show search", "show_search");
                Switch("Show key hints", "show_hints");
                break;
            case "Background":
                var choice = new ComboBox { Items = { "wallpaper", "desktop" }, SelectedItem = config.Text("background", "wallpaper"), Width = 160 };
                choice.SelectionChanged += (_, _) => config.Set("background", (string)choice.SelectedItem);
                Card("Blurred wallpaper preview, or see-through desktop", choice);
                Number("Blur", "blur", 0.8, 0, 1, 0.05);
                Number("Dim", "dim", 0.5, 0, 1, 0.05);
                break;
            case "Animation":
                Number("Speed", "speed", 1, 0.5, 3, 0.1);
                Switch("Slide cards in on open", "slide_in");
                Switch("Slow zoom on the selected card", "zoom");
                break;
        }
    }

    void Card(string label, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        page.Children.Add(new Border
        {
            Child = grid,
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
        });
    }

    void Number(string label, string key, double fallback, double min, double max, double step)
    {
        var slider = new Slider { Width = 220, Minimum = min, Maximum = max, StepFrequency = step, Value = config.Number(key, fallback) };
        slider.ValueChanged += (_, e) => config.Set(key, e.NewValue);
        Card(label, slider);
    }

    void Switch(string label, string key)
    {
        var toggle = new ToggleSwitch { IsOn = config.Flag(key, true) };
        toggle.Toggled += (_, _) => config.Set(key, toggle.IsOn);
        Card(label, toggle);
    }

    TextBox Box(string key, string fallback, string placeholder)
    {
        var box = new TextBox { Text = config.Text(key, fallback), PlaceholderText = placeholder, Width = 220 };
        box.LostFocus += (_, _) => config.Set(key, box.Text.Trim());
        return box;
    }

    void Folder()
    {
        var button = new Button { Content = "Choose folder" };
        button.Click += async (_, _) =>
        {
            var dialog = new FolderPicker { FileTypeFilter = { "*" } };
            WinRT.Interop.InitializeWithWindow.Initialize(dialog, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await dialog.PickSingleFolderAsync() is { } folder)
            {
                config.Set("folder", folder.Path);
                await picker.Library.ScanAsync();
                Show("General");
            }
        };
        Card("Wallpaper folder: " + config.Folder, button);
    }

    void Hotkey()
    {
        var box = Box("hotkey", "Alt+W", "Alt+W");
        var note = new TextBlock { Text = "Shortcut to open the picker", VerticalAlignment = VerticalAlignment.Center };
        box.LostFocus += (_, _) =>
        {
            if (!picker.RegisterHotkey()) box.Header = "Not available, try another";
            else box.Header = null;
        };
        Card(note.Text, box);
    }

    void Autostart()
    {
        using var read = Registry.CurrentUser.OpenSubKey(RunKey);
        var toggle = new ToggleSwitch { IsOn = read?.GetValue("wallpick") is not null };
        toggle.Toggled += (_, _) =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (toggle.IsOn) key.SetValue("wallpick", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("wallpick", false);
        };
        Card("Start with Windows", toggle);
    }
}
