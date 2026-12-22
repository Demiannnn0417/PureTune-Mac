using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using CloudLitePlayer.Models;

namespace PureTune.Mac;

public sealed record ThemePalette(
    string Key, string Name, string Tagline, bool IsDark,
    Color Bg1, Color Bg2, Color Sidebar1, Color Sidebar2, Color TopBar,
    Color Surface, Color Surface2, Color Card, Color CardHover,
    Color TextPrimary, Color TextSecondary, Color TextMuted,
    Color Accent, Color AccentHover, Color AccentSoft, Color OnAccent,
    Color Border, Color Hover, Color InputBg, Color Track, Color TrackFill,
    Color PlayerBg, Color ChipBg, Color Danger, Color Good,
    Color Swatch1, Color Swatch2);

public static class AppTheme
{
    public static readonly IReadOnlyList<string> Order = new[]
    {
        "AppleMusic", "AppleMusicDark", "Spotify", "SpotifyLight", "Dynamic", "WarmSand"
    };

    public static ThemePalette Current { get; private set; } = null!;
    public static AmbientPalette Palette { get; private set; } = new();
    public static event Action? Changed;

    static AppTheme()
    {
        // Static fields initialise in textual order; assign after the palette singletons exist.
        Current = AppleMusic;
    }

    public static Color C(string hex) => Color.Parse(hex);

    private static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    public static Color WithAlpha(Color c, double opacity) => Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Color FromRgb(RgbColor c) => Color.FromRgb(c.R, c.G, c.B);
    public static IBrush Brush(Color c) => new SolidColorBrush(c);
    public static IBrush Brush(Color c, double opacity) => new SolidColorBrush(WithAlpha(c, opacity));

    // Apple Music inspired light theme: clean white / system gray surfaces with Apple Music red.
    public static readonly ThemePalette AppleMusic = new(
        "AppleMusic", "Apple Music 浅色", "纯白通透 · 苹果音乐红", false,
        C("#FAFAFC"), C("#F2F2F7"), C("#FFFFFF"), C("#F4F4F7"), C("#CCFAFAFC"),
        C("#F2F2F7"), C("#F7F7FA"), C("#FFFFFF"), C("#F5F5F7"),
        C("#1C1C1E"), C("#636366"), C("#8E8E93"),
        C("#FA2D48"), C("#FF4863"), C("#1FFA2D48"), C("#FFFFFF"),
        C("#1F3C3C43"), C("#0F3C3C43"), C("#F2F2F7"), C("#E5E5EA"), C("#D1D1D6"),
        C("#F7FFFFFF"), C("#F2F2F7"), C("#FF3B30"), C("#34C759"),
        C("#FA2D48"), C("#FF6482"));

    // Apple Music inspired dark theme: true black canvas, #1C1C1E cards and Apple Music red.
    public static readonly ThemePalette AppleMusicDark = new(
        "AppleMusicDark", "Apple Music 深色", "深空黑胶 · 苹果音乐红", true,
        C("#0C0C0E"), C("#000000"), C("#161618"), C("#0C0C0E"), C("#CC0C0C0E"),
        C("#CC1C1C1E"), C("#992C2C2E"), C("#F21C1C1E"), C("#FA2C2C2E"),
        C("#F5F5F7"), C("#AEAEB2"), C("#7C7C82"),
        C("#FA2D48"), C("#FF4F68"), C("#2BFA2D48"), C("#FFFFFF"),
        C("#1FFFFFFF"), C("#17FFFFFF"), C("#F21C1C1E"), C("#2C2C2E"), C("#3A3A3C"),
        C("#F01C1C1E"), C("#2C2C2E"), C("#FF453A"), C("#32D74B"),
        C("#FA2D48"), C("#FF6482"));

    // Spotify inspired dark theme: #121212 canvas, #181818 cards, Spotify green accent.
    public static readonly ThemePalette Spotify = new(
        "Spotify", "Spotify 暗夜", "经典黑绿 · 声场沉浸", true,
        C("#121212"), C("#0B0B0B"), C("#000000"), C("#070707"), C("#CC121212"),
        C("#CC181818"), C("#99282828"), C("#F2181818"), C("#FF282828"),
        C("#FFFFFF"), C("#B3B3B3"), C("#7A7A7A"),
        C("#1DB954"), C("#1ED760"), C("#1FFFFFFF"), C("#000000"),
        C("#1AFFFFFF"), C("#17FFFFFF"), C("#F2242424"), C("#3E3E3E"), C("#5A5A5A"),
        C("#F0181818"), C("#282828"), C("#F15E6C"), C("#1DB954"),
        C("#1DB954"), C("#1ED760"));

    // Spotify inspired light theme: warm paper white with a deeper forest green for readable contrast.
    public static readonly ThemePalette SpotifyLight = new(
        "SpotifyLight", "Spotify 浅色", "柔白纸感 · 森林绿意", false,
        C("#F8F8F5"), C("#EDEDE8"), C("#FFFFFF"), C("#F3F3EF"), C("#CCF8F8F5"),
        C("#F1F1EC"), C("#FFFFFF"), C("#FFFFFF"), C("#F4F4F0"),
        C("#121212"), C("#5A5A5A"), C("#868686"),
        C("#0F8A3E"), C("#16A34A"), C("#12000000"), C("#FFFFFF"),
        C("#1F000000"), C("#0F000000"), C("#F1F1EC"), C("#E2E2DC"), C("#CFCFC8"),
        C("#F7FFFFFF"), C("#F1F1EC"), C("#E5484D"), C("#1DB954"),
        C("#1DB954"), C("#0F8A3E"));

    public static readonly ThemePalette WarmSand = new(
        "WarmSand", "暖纸素白", "温柔纸感 · 暖调", false,
        C("#F8F2E7"), C("#EADDC7"), C("#F4EBDD"), C("#E8DBC6"), C("#CCF6EFE3"),
        C("#D9FFFBF2"), C("#B8FFFBF2"), C("#EEFFFCF5"), C("#F7FFFDF8"),
        C("#2E261B"), C("#7A6C59"), C("#A69784"),
        C("#D9572B"), C("#EB6D3E"), C("#1FD9572B"), C("#FFFFFF"),
        C("#1F3A2C18"), C("#12000000"), C("#A6FFFBF3"), C("#243A2C18"), C("#C2554632"),
        C("#F9FFFCF5"), C("#153A2C18"), C("#D9534F"), C("#3C9A68"),
        C("#D9572B"), C("#E9B44C"));

    public static readonly ThemePalette DynamicFallback = new(
        "Dynamic", "流光沉浸", "随封面流动", true,
        C("#15131D"), C("#0B0B11"), C("#111018"), C("#0B0B11"), C("#CC0F0E16"),
        C("#CC1A1824"), C("#99232130"), C("#E621202E"), C("#F22B293B"),
        C("#F6F4FA"), C("#B7B1C8"), C("#817B95"),
        C("#FF5C7A"), C("#FF7E96"), C("#2BFF5C7A"), C("#FFFFFF"),
        C("#22FFFFFF"), C("#18FFFFFF"), C("#6615141E"), C("#2AFFFFFF"), C("#E4E0F0"),
        C("#F015141E"), C("#1AFFFFFF"), C("#FF6B7C"), C("#58D69A"),
        C("#FF5C7A"), C("#7E7CFF"));

    /// <summary>Maps legacy theme keys (and unknown values) to the current Spotify / Apple Music inspired catalogue.</summary>
    public static string NormalizeKey(string? key) => (key ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "porcelain" or "rosepaper" or "applemusic" => "AppleMusic",
        "carbon" or "applemusicdark" => "AppleMusicDark",
        "pureblack" or "spotify" => "Spotify",
        "spotifylight" => "SpotifyLight",
        "warmsand" => "WarmSand",
        "dynamic" => "Dynamic",
        _ => "AppleMusic"
    };

    public static string ResolveAutoTheme(string? family, bool systemDark)
    {
        bool spotify = string.Equals(family, "Spotify", StringComparison.OrdinalIgnoreCase);
        if (spotify) return systemDark ? "Spotify" : "SpotifyLight";
        return systemDark ? "AppleMusicDark" : "AppleMusic";
    }

    public static string NormalizeAutoFamily(string? family) =>
        string.Equals(family, "Spotify", StringComparison.OrdinalIgnoreCase) ? "Spotify" : "AppleMusic";

    public static ThemePalette Preview(string key) => NormalizeKey(key) switch
    {
        "AppleMusicDark" => AppleMusicDark,
        "Spotify" => Spotify,
        "SpotifyLight" => SpotifyLight,
        "WarmSand" => WarmSand,
        "Dynamic" => Current.Key == "Dynamic" ? Current : DynamicFallback,
        _ => AppleMusic
    };

    public static void Apply(string? key, AmbientPalette? palette = null, string? customAccent = null)
    {
        if (palette != null) Palette = palette;
        Current = NormalizeKey(key) switch
        {
            "AppleMusicDark" => AppleMusicDark,
            "Spotify" => Spotify,
            "SpotifyLight" => SpotifyLight,
            "WarmSand" => WarmSand,
            "Dynamic" => BuildDynamic(Palette),
            _ => AppleMusic
        };
        if (!string.IsNullOrWhiteSpace(customAccent))
        {
            try
            {
                Color accent = Color.Parse(customAccent.Trim());
                double luminance = (0.2126 * accent.R + 0.7152 * accent.G + 0.0722 * accent.B) / 255.0;
                Color onAccent = luminance > 0.52 ? C("#0B0B0D") : Colors.White;
                Current = Current with
                {
                    Accent = Color.FromArgb(255, accent.R, accent.G, accent.B),
                    AccentHover = Lighten(accent, 0.16),
                    AccentSoft = WithAlpha(accent, 0.18),
                    OnAccent = onAccent,
                    Swatch1 = accent
                };
            }
            catch { }
        }
        // Keep popups, flyouts and default control chrome in sync with our custom palette.
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = Current.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        Changed?.Invoke();
    }

    private static ThemePalette BuildDynamic(AmbientPalette palette)
    {
        Color p = FromRgb(palette.Primary);
        Color s = FromRgb(palette.Secondary);
        Color a = FromRgb(palette.Accent);
        Color deep = FromRgb(palette.DeepBase);
        Color bg1 = Mix(deep, p, 0.32);
        Color bg2 = Mix(deep, s, 0.22);
        Color accent = Lighten(a, 0.22);
        Color accent2 = Lighten(p, 0.26);
        return DynamicFallback with
        {
            Bg1 = bg1, Bg2 = bg2,
            Sidebar1 = Mix(bg1, Colors.Black, 0.16), Sidebar2 = Mix(bg2, Colors.Black, 0.18),
            TopBar = WithAlpha(bg1, 0.82),
            Surface = WithAlpha(Lighten(p, 0.10), 0.20),
            Surface2 = WithAlpha(Lighten(s, 0.10), 0.16),
            Card = WithAlpha(Lighten(p, 0.12), 0.26),
            CardHover = WithAlpha(Lighten(p, 0.18), 0.34),
            InputBg = WithAlpha(Mix(deep, Colors.Black, 0.1), 0.55),
            PlayerBg = WithAlpha(Mix(bg1, Colors.Black, 0.05), 0.86),
            Accent = accent, AccentHover = Lighten(accent, 0.15), AccentSoft = WithAlpha(accent, 0.20),
            Swatch1 = p, Swatch2 = a
        };
    }

    public static Color Lighten(Color c, double amount)
    {
        return Color.FromArgb(c.A,
            (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255),
            (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255),
            (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255));
    }

    public static Color Darken(Color c, double amount)
    {
        return Color.FromArgb(c.A,
            (byte)Math.Clamp(c.R * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.G * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.B * (1 - amount), 0, 255));
    }
}
