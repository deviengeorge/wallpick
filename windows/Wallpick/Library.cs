using System.Globalization;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace Wallpick;

public sealed record Wall(string Path, string Name, string Folder, bool Light, Color Accent);

/// <summary>Scans the wallpaper folder. Brightness and accent color are cached per file and date.</summary>
public sealed class Library(Config config)
{
    static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp", ".bmp"];
    static string Index => Path.Combine(Config.CacheDir, "index.tsv");

    public IReadOnlyList<Wall> Walls { get; private set; } = [];
    public event Action? Changed;
    bool scanning;

    public async Task ScanAsync()
    {
        if (scanning) return;
        scanning = true;
        try
        {
            var folder = config.Folder;
            var walls = await Task.Run(() => Scan(folder));
            if (!walls.SequenceEqual(Walls))
            {
                Walls = walls;
                Changed?.Invoke();
            }
        }
        catch (Exception e) { Log.Write(e.ToString()); }
        finally { scanning = false; }
    }

    static async Task<List<Wall>> Scan(string folder)
    {
        Directory.CreateDirectory(Config.CacheDir);
        var cache = new Dictionary<string, string[]>();
        if (File.Exists(Index))
            foreach (var parts in File.ReadAllLines(Index).Select(l => l.Split('\t')).Where(p => p.Length == 4))
                cache[parts[0]] = parts;

        var lines = new List<string>();
        var walls = new List<Wall>();
        if (!Directory.Exists(folder)) return walls;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var path in Directory.EnumerateFiles(folder, "*", options)
                     .Where(p => Extensions.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant()))
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            var stamp = File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture);
            if (!cache.TryGetValue(path, out var parts) || parts[1] != stamp)
            {
                try
                {
                    if (!Complete(path)) throw new InvalidDataException("file is cut off");
                    var (luma, accent) = await Measure(path);
                    parts = [path, stamp, luma.ToString("0", CultureInfo.InvariantCulture), accent];
                }
                catch (Exception e)
                {
                    Log.Write($"damaged image, skipped: {path}: {e.Message}");
                    continue;
                }
            }
            lines.Add(string.Join('\t', parts));
            var parent = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)) ?? "";
            var light = parent.Equals("light", StringComparison.OrdinalIgnoreCase)
                || (!parent.Equals("dark", StringComparison.OrdinalIgnoreCase) && int.Parse(parts[2], CultureInfo.InvariantCulture) >= 128);
            walls.Add(new Wall(path, System.IO.Path.GetFileNameWithoutExtension(path).Replace('-', ' ').Replace('_', ' '),
                parent, light, Parse(parts[3])));
        }
        File.WriteAllLines(Index, lines);
        return walls;
    }

    // Windows decodes cut-off files without complaint (grey bottom half), so check the file structure.
    static bool Complete(string path)
    {
        var d = File.ReadAllBytes(path).AsSpan();
        if (d is [0xFF, 0xD8, ..])
        {
            var i = 2;
            while (i + 3 < d.Length && d[i] == 0xFF)
            {
                if (d[i + 1] == 0xFF) { i++; continue; }
                // skip header segments (an EXIF thumbnail has its own end marker), then look for ours
                if (d[i + 1] == 0xDA) return d[i..].IndexOf([(byte)0xFF, (byte)0xD9]) >= 0;
                i += 2 + (d[i + 2] << 8 | d[i + 3]);
            }
            return false;
        }
        if (d is [0x89, 0x50, 0x4E, 0x47, ..]) return d.LastIndexOf("IEND"u8) >= 0;
        if (d.Length > 12 && d.StartsWith("RIFF"u8)) return BitConverter.ToUInt32(d[4..8]) + 8L <= d.Length;
        return true;
    }

    // Decodes the image, so anything unreadable throws here.
    static async Task<(double Luma, string Accent)> Measure(string path)
    {
        using var file = File.OpenRead(path);
        var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            new BitmapTransform { ScaledWidth = 48, ScaledHeight = 27, InterpolationMode = BitmapInterpolationMode.Fant },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var p = data.DetachPixelData();
        double sum = 0, best = -1, hue = 0, saturation = 0;
        for (var i = 0; i + 3 < p.Length; i += 4)
        {
            double b = p[i] / 255.0, g = p[i + 1] / 255.0, r = p[i + 2] / 255.0;
            sum += 0.299 * r + 0.587 * g + 0.114 * b;
            var max = Math.Max(r, Math.Max(g, b));
            var delta = max - Math.Min(r, Math.Min(g, b));
            if (max <= 0 || delta <= best) continue;
            best = delta;
            saturation = delta / max;
            hue = delta == 0 ? 0 : max == r ? ((g - b) / delta + 6) % 6 : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        }
        return (sum / (p.Length / 4) * 255, Hex(hue * 60, Math.Min(saturation, 0.55)));
    }

    static string Hex(double hue, double saturation) // value is always 1
    {
        byte Channel(double n)
        {
            var k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (1 - saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        }
        return $"#{Channel(5):x2}{Channel(3):x2}{Channel(1):x2}";
    }

    public static Color Parse(string hex)
    {
        var h = hex.TrimStart('#');
        return h.Length == 6 && uint.TryParse(h, NumberStyles.HexNumber, null, out var v)
            ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : Color.FromArgb(255, 255, 255, 255);
    }
}
