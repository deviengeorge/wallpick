using System.Diagnostics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace Wallpick;

/// <summary>The full screen carousel. Layout matches the Linux version; sizes are for a 1080p screen and scale.</summary>
public sealed class PickerWindow : Window
{
    const int HotkeyId = 1;
    readonly Config config;
    readonly Library library;
    readonly IntPtr hwnd;
    readonly Native.SubclassProc proc; // kept alive for comctl32

    readonly Grid root = new() { Background = new SolidColorBrush(Colors.Transparent), IsTabStop = false };
    readonly CanvasControl backdrop = new() { IsHitTestVisible = false };
    readonly Rectangle dim = new() { Fill = Brush(255, 10, 10, 15), IsHitTestVisible = false };
    readonly Canvas strip = new();
    readonly SelectorBar tabs = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBox search = new() { PlaceholderText = "Search wallpapers", Width = 440, CornerRadius = new CornerRadius(8) };
    readonly TextBlock count = Label(13, 0x99);
    readonly TextBlock hints = Label(13, 0x88);
    readonly TextBlock empty = Label(22, 0x99);
    readonly StackPanel top = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Spacing = 12 };

    readonly Dictionary<int, Card> cards = new();
    readonly Dictionary<int, double> openness = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    List<Wall> walls = [];
    int selected;
    double offset, lastFrame, openedAt, fade, wheel;
    bool shown, applying;
    RectInt32 screen;

    CanvasBitmap? blurred, previous;
    string blurredPath = "";
    double blend = 1;

    public event Action? SettingsRequested;

    static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));
    static TextBlock Label(double size, byte alpha) =>
        new() { FontSize = size, Foreground = Brush(alpha, 255, 255, 255), HorizontalAlignment = HorizontalAlignment.Center };

    public PickerWindow(Config config, Library library)
    {
        this.config = config;
        this.library = library;
        Title = "wallpick";
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        presenter.IsResizable = false;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        int square = 1, noBorder = unchecked((int)0xFFFFFFFE);
        Native.DwmSetWindowAttribute(hwnd, 33, ref square, 4);
        Native.DwmSetWindowAttribute(hwnd, 34, ref noBorder, 4);

        foreach (var name in new[] { "All", "Light", "Dark", "★ Favorites" }) tabs.Items.Add(new SelectorBarItem { Text = name });
        tabs.SelectedItem = tabs.Items[0];
        tabs.SelectionChanged += (_, _) => { Filter(); search.Focus(FocusState.Programmatic); };

        var settings = new Button { Content = new FontIcon { Glyph = "" }, Height = 32 };
        settings.Click += (_, _) => SettingsRequested?.Invoke();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(search);
        row.Children.Add(settings);
        top.Children.Add(tabs);
        top.Children.Add(row);
        top.Children.Add(count);
        hints.Text = "← →  / scroll  browse     ↑ ↓  tabs     ⏎  apply (⇧ this screen)     ctrl+f  favorite     ctrl+r  random     esc  close";
        hints.VerticalAlignment = VerticalAlignment.Bottom;
        empty.VerticalAlignment = VerticalAlignment.Center;

        backdrop.Draw += DrawBackdrop;
        foreach (var element in new UIElement[] { backdrop, dim, strip, empty, top, hints }) root.Children.Add(element);
        root.RequestedTheme = ElementTheme.Dark;
        root.PreviewKeyDown += OnKey;
        root.PointerWheelChanged += OnWheel;
        root.PointerPressed += (_, e) => { if (ReferenceEquals(e.OriginalSource, strip) || ReferenceEquals(e.OriginalSource, root)) HidePicker(); };
        search.TextChanged += (_, _) => Filter();
        Content = root;

        Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated && shown) HidePicker(); };
        library.Changed += () => DispatcherQueue.TryEnqueue(() => { if (shown) Filter(); });

        proc = (h, message, wParam, lParam, id, data) =>
        {
            if (message == 0x0312 && wParam == HotkeyId) DispatcherQueue.TryEnqueue(Toggle);
            return Native.DefSubclassProc(h, message, wParam, lParam);
        };
        Native.SetWindowSubclass(hwnd, proc, 1, 0);
        RegisterHotkey();
    }

    public bool RegisterHotkey()
    {
        Native.UnregisterHotKey(hwnd, HotkeyId);
        var text = config.Text("hotkey", "Alt+W");
        var ok = Native.TryParseHotkey(text, out var modifiers, out var key) && Native.RegisterHotKey(hwnd, HotkeyId, modifiers, key);
        if (!ok) Log.Write("hotkey not registered: " + text);
        return ok;
    }

    public Config Config => config;
    public Library Library => library;

    public void Toggle()
    {
        if (shown) HidePicker();
        else Open();
    }

    void Open()
    {
        Native.GetCursorPos(out var cursor);
        screen = DisplayArea.GetFromPoint(cursor, DisplayAreaFallback.Primary).OuterBounds;
        AppWindow.Move(new PointInt32(screen.X, screen.Y));
        AppWindow.MoveAndResize(screen);

        SystemBackdrop = config.Text("background", "wallpaper") == "desktop" ? new DesktopAcrylicBackdrop() : null;
        backdrop.Visibility = SystemBackdrop is null ? Visibility.Visible : Visibility.Collapsed;
        dim.Opacity = config.Number("dim", 0.5);
        tabs.Visibility = config.Flag("show_tabs", true) ? Visibility.Visible : Visibility.Collapsed;
        hints.Visibility = config.Flag("show_hints", true) ? Visibility.Visible : Visibility.Collapsed;
        search.Opacity = config.Flag("show_search", true) ? 1 : 0;

        shown = true;
        applying = false;
        search.Text = "";
        var current = Native.CurrentWallpaper();
        var match = library.Walls.FirstOrDefault(w => w.Path.Equals(current, StringComparison.OrdinalIgnoreCase));
        var light = match?.Light ?? Application.Current.RequestedTheme == ApplicationTheme.Light;
        tabs.SelectedItem = tabs.Items[light ? 1 : 2];
        if (!library.Walls.Any(w => w.Light == light)) tabs.SelectedItem = tabs.Items[0];
        Filter(match);

        openedAt = lastFrame = clock.Elapsed.TotalSeconds;
        fade = 0;
        root.Opacity = 0;
        CompositionTarget.Rendering -= Frame;
        CompositionTarget.Rendering += Frame;
        AppWindow.Show();
        Activate();
        // WS_POPUP | WS_VISIBLE after showing: the presenter restores a frame style, which leaves a light edge
        Native.SetWindowLong(hwnd, -16, unchecked((int)0x90000000));
        Native.SetWindowLong(hwnd, -20, 0x88); // tool window + topmost: drops the 3D edge styles
        // Windows keeps a few pixels of light frame whatever the style says: make the window bigger
        // than the screen and clip it to the screen, so the frame is never drawn (nor spills sideways).
        const int edge = 4;
        Native.SetWindowPos(hwnd, -1, screen.X - edge, screen.Y - edge, screen.Width + 2 * edge, screen.Height + 2 * edge, 0x0020);
        Native.SetWindowRgn(hwnd, Native.CreateRectRgn(edge, edge, screen.Width + edge, screen.Height + edge), true);
        Native.SetForegroundWindow(hwnd);
        search.Focus(FocusState.Programmatic);
        _ = library.ScanAsync();
    }

    public void HidePicker() => shown = false; // Frame() fades out, then hides

    void Filter(Wall? keep = null)
    {
        keep ??= selected >= 0 && selected < walls.Count ? walls[selected] : null;
        var tab = tabs.Items.IndexOf(tabs.SelectedItem);
        var query = search.Text.Trim();
        walls = library.Walls.Where(w =>
                (tab == 1 ? w.Light : tab == 2 ? !w.Light : tab != 3 || config.Favorites.Contains(w.Path))
                && (query.Length == 0 || (w.Folder + " " + w.Name).Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        selected = Math.Max(keep is null ? 0 : walls.FindIndex(w => w.Path == keep.Path), 0);
        strip.Children.Clear();
        cards.Clear();
        openness.Clear();
        openness[selected] = 1;
        offset = TargetOffset();
        empty.Text = walls.Count > 0 ? "" : tab == 3 && query.Length == 0 ? "No favorites yet. Ctrl+F adds one."
            : library.Walls.Count == 0 ? "No wallpapers in " + config.Folder : "No match";
        Selected();
    }

    void Selected()
    {
        count.Text = walls.Count > 0 ? $"{selected + 1} / {walls.Count}" : "0";
        if (walls.Count > 0 && config.Text("background", "wallpaper") != "desktop") _ = LoadBackdrop(walls[selected].Path);
    }

    void Move(int step)
    {
        if (walls.Count == 0) return;
        selected = Math.Clamp(selected + step, 0, walls.Count - 1);
        Selected();
    }

    static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var control = Down(VirtualKey.Control);
        switch (e.Key)
        {
            case VirtualKey.Escape: HidePicker(); break;
            case VirtualKey.Left: Move(-1); break;
            case VirtualKey.Right: Move(1); break;
            case VirtualKey.Tab: Move(Down(VirtualKey.Shift) ? -1 : 1); break;
            case VirtualKey.Up:
            case VirtualKey.Down:
                var tab = tabs.Items.IndexOf(tabs.SelectedItem) + (e.Key == VirtualKey.Up ? -1 : 1);
                tabs.SelectedItem = tabs.Items[(tab + tabs.Items.Count) % tabs.Items.Count];
                break;
            case VirtualKey.Enter: Apply(Down(VirtualKey.Shift)); break;
            case VirtualKey.F when control && walls.Count > 0:
                config.ToggleFavorite(walls[selected].Path);
                if (cards.TryGetValue(selected, out var card)) card.Refresh(config);
                break;
            case VirtualKey.R when control && walls.Count > 1:
                Move((selected + 1 + Random.Shared.Next(walls.Count - 1)) % walls.Count - selected);
                break;
            default: return;
        }
        e.Handled = true;
    }

    void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(root).Properties;
        wheel += p.IsHorizontalMouseWheel ? -p.MouseWheelDelta : p.MouseWheelDelta;
        for (; wheel <= -120; wheel += 120) Move(1);
        for (; wheel >= 120; wheel -= 120) Move(-1);
        e.Handled = true;
    }

    async void Apply(bool thisScreen)
    {
        if (applying || walls.Count == 0) return;
        applying = true;
        try { await Native.SetWallpaper(walls[selected].Path, thisScreen ? screen : null); }
        catch (Exception ex) { Log.Write(ex.ToString()); }
        HidePicker();
    }

    // ---- animation: one loop eases widths, scroll, intro, zoom and fade ----

    double Scale => root.ActualHeight > 0 ? root.ActualHeight / 1080 : 1;
    double Big => config.Number("card_width", 620) * Scale;
    double Small => config.Number("strip_width", 140) * Scale;
    double Gap => 16 * Scale;
    double TargetOffset() => selected * (Small + Gap) + Big / 2;

    void Frame(object? sender, object e)
    {
        var now = clock.Elapsed.TotalSeconds;
        var dt = Math.Min(now - lastFrame, 0.05);
        lastFrame = now;
        var speed = Math.Max(config.Number("speed", 1), 0.1);
        var ease = 1 - Math.Exp(-dt * 16 * speed);

        fade = Math.Clamp(fade + (shown ? dt : -dt) * speed / 0.16, 0, 1);
        root.Opacity = fade;
        if (!shown && fade <= 0)
        {
            CompositionTarget.Rendering -= Frame;
            AppWindow.Hide();
            return;
        }

        double width = root.ActualWidth, height = root.ActualHeight;
        if (width <= 0) return;
        top.Margin = new Thickness(0, height * 0.06, 0, 0);
        hints.Margin = new Thickness(0, 0, 0, height * 0.12);

        openness.TryAdd(selected, 0);
        foreach (var i in openness.Keys.ToList())
        {
            openness[i] += ((i == selected ? 1 : 0) - openness[i]) * ease;
            if (i != selected && openness[i] < 0.001) openness.Remove(i);
        }
        offset += (TargetOffset() - offset) * ease;
        if (blend < 1)
        {
            blend = Math.Min(blend + dt * speed / 0.25, 1);
            backdrop.Invalidate();
        }

        double big = Big, small = Small, cardHeight = height * config.Number("height", 0.56);
        var slant = config.Number("slant", -0.1);
        var sinceOpen = now - openedAt;
        var visible = new HashSet<int>();
        var reach = (int)(width / (small + Gap)) + 2;
        for (var i = Math.Max(selected - reach, 0); i < Math.Min(selected + reach, walls.Count); i++)
        {
            var open = openness.GetValueOrDefault(i);
            var left = i * (small + Gap) + openness.Where(p => p.Key < i).Sum(p => p.Value * (big - small)) - offset + width / 2;
            var w = small + open * (big - small);
            if (left + w < -big / 2 || left > width + big / 2) continue;
            visible.Add(i);
            if (!cards.TryGetValue(i, out var card))
            {
                card = new Card(walls[i], config, slant);
                var index = i;
                card.Root.PointerPressed += (_, args) =>
                {
                    args.Handled = true;
                    if (index == selected) Apply(Down(VirtualKey.Shift));
                    else Move(index - selected);
                };
                cards[i] = card;
                strip.Children.Add(card.Root);
            }
            var intro = 1.0;
            if (config.Flag("slide_in", true))
            {
                var t = Math.Clamp((sinceOpen - Math.Min(Math.Abs(i - selected), 8) * 0.045 / speed) * speed / 0.42, 0, 1);
                intro = 1 - Math.Pow(1 - t, 5);
            }
            var drift = i == selected && config.Flag("zoom", true) ? 0.045 * (1 - Math.Cos(sinceOpen * speed * Math.PI / 9)) : 0;
            card.Layout(w, cardHeight, open, Scale, drift);
            card.Root.Opacity = intro;
            Canvas.SetLeft(card.Root, left);
            Canvas.SetTop(card.Root, (height - cardHeight) / 2 + (1 - intro) * 90);
        }
        foreach (var i in cards.Keys.Where(k => !visible.Contains(k)).ToList())
        {
            strip.Children.Remove(cards[i].Root);
            cards.Remove(i);
        }
    }

    // ---- blurred preview behind the cards ----

    async Task LoadBackdrop(string path)
    {
        if (path == blurredPath) return;
        blurredPath = path;
        try
        {
            var device = CanvasDevice.GetSharedDevice();
            using var full = await CanvasBitmap.LoadAsync(device, path);
            if (path != blurredPath) return;
            // blur a small copy once, then stretch it: cheap and smooth
            var small = new CanvasRenderTarget(device, 480, 270, 96);
            using (var session = small.CreateDrawingSession())
            {
                var scale = Math.Max(480 / full.Size.Width, 270 / full.Size.Height);
                var w = full.Size.Width * scale;
                var h = full.Size.Height * scale;
                session.DrawImage(full, new Rect((480 - w) / 2, (270 - h) / 2, w, h));
            }
            previous = blurred;
            blurred = small;
            blend = 0;
        }
        catch (Exception e) { Log.Write(e.Message); }
    }

    void DrawBackdrop(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var target = new Rect(0, 0, sender.Size.Width, sender.Size.Height);
        var amount = (float)(config.Number("blur", 0.8) * 12);
        foreach (var (bitmap, opacity) in new[] { (previous, 1.0), (blurred, blend) })
        {
            if (bitmap is null) continue;
            using var effect = new GaussianBlurEffect { Source = bitmap, BlurAmount = amount, BorderMode = EffectBorderMode.Hard };
            args.DrawingSession.DrawImage(effect, target, new Rect(0, 0, 480, 270), (float)opacity);
        }
    }
}
