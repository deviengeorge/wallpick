using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Wallpick;

/// <summary>
/// One slanted card: a skewed, rounded, clipped box holding a counter-skewed picture (so it stays
/// straight), shade and border rectangles over it, and upright badge and title on top.
/// </summary>
sealed class Card
{
    public Grid Root { get; } = new();
    readonly Wall wall;
    readonly double slant, radius;
    readonly Grid slab = new();
    readonly Rectangle shade = new(), fadeOut = new(), frame = new() { StrokeThickness = 3 };
    readonly Image picture = new() { Stretch = Stretch.UniformToFill };
    readonly Border window = new();
    readonly RectangleGeometry bounds = new();
    readonly CompositeTransform skew = new(), image = new();
    readonly StackPanel title = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Spacing = 2 };
    readonly TextBlock name = Text("", 26, 0xFF), folder = Text("", 12, 0xBB);
    readonly Border badge = new() { Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(9, 0, 9, 0),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock tone = Text("", 13, 0xFF), star = Text("★", 15, 0xFF);

    static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));
    static TextBlock Text(string text, double size, byte alpha) => new()
    {
        Text = text, FontSize = size, Foreground = Brush(alpha, 255, 255, 255),
        VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
    };

    public Card(Wall wall, Config config, double slant)
    {
        this.wall = wall;
        this.slant = slant;
        radius = config.Number("radius", 14);

        picture.Source = new BitmapImage { DecodePixelHeight = 720, UriSource = new Uri(wall.Path) };
        picture.RenderTransform = image;
        var canvas = new Canvas();
        canvas.Children.Add(picture);
        window.Child = canvas;
        window.CornerRadius = new CornerRadius(radius);
        window.Clip = bounds; // also clips when the radius is 0
        slab.Children.Add(window);
        shade.Fill = Brush(255, 0, 0, 0);
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0.65), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, 0, 0, 0), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xD0, 0, 0, 0), Offset = 1 });
        fadeOut.Fill = gradient;
        var accent = config.Text("accent", "auto");
        frame.Stroke = new SolidColorBrush(accent == "auto" ? wall.Accent : Library.Parse(accent));
        foreach (var rectangle in new[] { shade, fadeOut, frame })
        {
            rectangle.RadiusX = rectangle.RadiusY = radius;
            slab.Children.Add(rectangle);
        }
        slab.RenderTransform = skew;

        badge.Background = wall.Light ? Brush(0xF2, 255, 255, 255) : Brush(0xD9, 16, 16, 20);
        tone.Foreground = wall.Light ? Brush(255, 17, 17, 17) : Brush(255, 255, 255, 255);
        star.Foreground = wall.Light ? Brush(255, 0xD0, 0x8A, 0) : Brush(255, 0xFF, 0xC6, 0x4D);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(tone);
        content.Children.Add(star);
        badge.Child = content;

        folder.Text = wall.Folder.ToUpperInvariant();
        folder.CharacterSpacing = 200;
        name.Text = wall.Name;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Children.Add(folder);
        title.Children.Add(name);

        Root.Children.Add(slab);
        Root.Children.Add(title);
        Root.Children.Add(badge);
        Refresh(config);
    }

    public void Refresh(Config config) =>
        star.Visibility = config.Favorites.Contains(wall.Path) ? Visibility.Visible : Visibility.Collapsed;

    /// <param name="open">0 = closed strip, 1 = open card. Labels follow it, so they never outrun the card.</param>
    public void Layout(double width, double height, double open, double scale, double drift)
    {
        Root.Width = width;
        Root.Height = height;

        var angle = Math.Atan(slant) * 180 / Math.PI;
        skew.SkewX = angle;
        skew.CenterY = height / 2;
        // undo the card's skew on the picture, and overscale so the corners stay covered
        image.SkewX = -angle;
        // wider than the card by the lean, so the corners stay covered
        var wide = width + Math.Abs(slant) * height;
        picture.Width = wide;
        picture.Height = height;
        Canvas.SetLeft(picture, (width - wide) / 2);
        image.CenterX = wide / 2;
        image.CenterY = height / 2;
        image.ScaleX = image.ScaleY = 1 + (1 - open) * 0.08 + drift;
        bounds.Rect = new Rect(0, 0, width, height);

        shade.Opacity = 0.5 * (1 - open);
        fadeOut.Opacity = frame.Opacity = open;

        var labels = Math.Clamp((open - 0.6) / 0.4, 0, 1);
        title.Opacity = labels;
        title.Margin = new Thickness(44 * scale, 0, 0, 10 + 20 * open);
        name.MaxWidth = Math.Max(width - 120 * scale, 0);

        var light = wall.Light;
        tone.Text = (light ? "☀" : "☾") + (open > 0.6 ? (light ? " Light" : " Dark") : "");
        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var badgeWidth = badge.DesiredSize.Width;
        var lean = -slant * (height / 2 - 33); // how far the slant pushes the edge at badge height
        var closed = Math.Max((width - badgeWidth) / 2, 0);
        badge.Margin = new Thickness(Math.Max(lean + (1 - open) * closed + open * 14, 0), 18, 0, 0);
    }
}
