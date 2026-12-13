using System.Globalization;

namespace Wallpick;

/// <summary>Same "key = value" file as the Linux version, in %APPDATA%\wallpick\config.</summary>
public sealed class Config
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "wallpick");
    public static readonly string CacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wallpick");
    static string File_ => Path.Combine(Dir, "config");
    static string FavFile => Path.Combine(Dir, "favorites");

    readonly Dictionary<string, string> values = new();
    public HashSet<string> Favorites { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static Config Load()
    {
        var c = new Config();
        Directory.CreateDirectory(Dir);
        if (System.IO.File.Exists(File_))
            foreach (var line in System.IO.File.ReadAllLines(File_))
            {
                var eq = line.IndexOf('=');
                if (eq < 0 || line.TrimStart().StartsWith('#')) continue;
                var value = line[(eq + 1)..].Trim();
                var comment = value.IndexOf(" #", StringComparison.Ordinal);
                if (comment >= 0) value = value[..comment].Trim();
                c.values[line[..eq].Trim()] = value;
            }
        if (System.IO.File.Exists(FavFile))
            foreach (var line in System.IO.File.ReadAllLines(FavFile))
                if (line.Length > 0) c.Favorites.Add(line);
        return c;
    }

    public string Text(string key, string fallback) => values.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;
    public double Number(string key, double fallback) =>
        double.TryParse(Text(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    public bool Flag(string key, bool fallback) => Text(key, fallback ? "true" : "false") == "true";

    public string Folder => Text("folder", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "wallpapers"));

    public void Set(string key, object value)
    {
        values[key] = value switch
        {
            bool b => b ? "true" : "false",
            double d => d.ToString("0.###", CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        System.IO.File.WriteAllLines(File_, values.Select(p => $"{p.Key} = {p.Value}"));
    }

    public void ToggleFavorite(string path)
    {
        if (!Favorites.Remove(path)) Favorites.Add(path);
        System.IO.File.WriteAllLines(FavFile, Favorites);
    }
}
