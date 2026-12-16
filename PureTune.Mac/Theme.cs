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
    Color Accent, Color AccentHover, Color AccentSoft,
    Color Border, Color Hover, Color InputBg, Color Track, Color TrackFill,
    Color PlayerBg, Color ChipBg, Color Danger, Color Good,
    Color Swatch1, Color Swatch2);

public static class AppTheme
{
    public static readonly IReadOnlyList<string> Order = new[]
    {
        "RosePaper", "Porcelain", "WarmSand", "Carbon", "PureBlack", "Dynamic"
    };

    public static ThemePalette Current { get; private set; } = null!;
    public static AmbientPalette Palette { get; private set; } = new();
    public static event Action? Changed;

    static AppTheme()
    {
        // Static fields initialise in textual order; assign after the palette singletons exist.
        Current = RosePaper;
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

    public static readonly ThemePalette RosePaper = new(
        "RosePaper", "雅致红白", "绯红浅白 · 默认", false,
        C("#FBF5F3"), C("#F3E3E0"), C("#F8ECEA"), C("#F1DFDC"), C("#CCF9EFED"),
        C("#D9FFFFFF"), C("#B8FFFFFF"), C("#E6FFFFFF"), C("#F2FFFFFF"),
        C("#241C1E"), C("#77696D"), C("#A59599"),
        C("#F5284A"), C("#FF4A68"), C("#1FF5284A"),
        C("#1A2B1B1E"), C("#12000000"), C("#A6FFFFFF"), C("#24000000"), C("#C43B3336"),
        C("#F7FFFFFF"), C("#14000000"), C("#E5484D"), C("#2FA36B"),
        C("#F5284A"), C("#FF9A6B"));

    public static readonly ThemePalette Porcelain = new(
        "Porcelain", "极简纯白", "干净通透 · 日光", false,
        C("#F7F8FA"), C("#ECEEF3"), C("#F3F4F7"), C("#E9EBF0"), C("#D9F7F8FA"),
        C("#E6FFFFFF"), C("#CCFFFFFF"), C("#F7FFFFFF"), C("#FFFFFF"),
        C("#18191D"), C("#686C77"), C("#9B9FAA"),
        C("#F5284A"), C("#FF4664"), C("#18F5284A"),
        C("#16202028"), C("#0F000000"), C("#B3FFFFFF"), C("#1F000000"), C("#BF343840"),
        C("#FAFFFFFF"), C("#11000000"), C("#E5484D"), C("#2FA36B"),
        C("#F5284A"), C("#6B8AFD"));

    public static readonly ThemePalette WarmSand = new(
        "WarmSand", "暖纸素白", "温柔纸感 · 暖调", false,
        C("#F8F2E7"), C("#EADDC7"), C("#F4EBDD"), C("#E8DBC6"), C("#CCF6EFE3"),
        C("#D9FFFBF2"), C("#B8FFFBF2"), C("#EEFFFCF5"), C("#F7FFFDF8"),
        C("#2E261B"), C("#7A6C59"), C("#A69784"),
        C("#D9572B"), C("#EB6D3E"), C("#1FD9572B"),
        C("#1F3A2C18"), C("#12000000"), C("#A6FFFBF3"), C("#243A2C18"), C("#C2554632"),
        C("#F9FFFCF5"), C("#153A2C18"), C("#D9534F"), C("#3C9A68"),
        C("#D9572B"), C("#E9B44C"));

    public static readonly ThemePalette Carbon = new(
        "Carbon", "石墨深灰", "沉稳护眼 · 暗色", true,
        C("#181A20"), C("#111217"), C("#16181E"), C("#101116"), C("#CC15171D"),
        C("#CC20232B"), C("#99262A33"), C("#E6252831"), C("#F22C303B"),
        C("#F4F5F7"), C("#A8ADBA"), C("#707688"),
        C("#FF4D6D"), C("#FF6B86"), C("#29FF4D6D"),
        C("#1FFFFFFF"), C("#17FFFFFF"), C("#661C1F27"), C("#26FFFFFF"), C("#DCEBECF2"),
        C("#EE1E2129"), C("#17FFFFFF"), C("#FF5C5C"), C("#45C486"),
        C("#FF4D6D"), C("#8B7CFF"));

    public static readonly ThemePalette PureBlack = new(
        "PureBlack", "纯粹极黑", "OLED 极黑 · 极致", true,
        C("#050507"), C("#000000"), C("#09090C"), C("#040405"), C("#E6050507"),
        C("#D9101015"), C("#9914141B"), C("#EB15151C"), C("#F523242E"),
        C("#F5F5F7"), C("#A1A1AA"), C("#676773"),
        C("#FF375F"), C("#FF5578"), C("#2BFF375F"),
        C("#1AFFFFFF"), C("#19FFFFFF"), C("#80111117"), C("#2EFFFFFF"), C("#F0F0F5"),
        C("#F00D0D11"), C("#1AFFFFFF"), C("#FF5C5C"), C("#45C486"),
        C("#FF375F"), C("#5E7BFF"));

    public static readonly ThemePalette DynamicFallback = new(
        "Dynamic", "流光沉浸", "随封面流动", true,
        C("#15131D"), C("#0B0B11"), C("#111018"), C("#0B0B11"), C("#CC0F0E16"),
        C("#CC1A1824"), C("#99232130"), C("#E621202E"), C("#F22B293B"),
        C("#F6F4FA"), C("#B7B1C8"), C("#817B95"),
        C("#FF5C7A"), C("#FF7E96"), C("#2BFF5C7A"),
        C("#22FFFFFF"), C("#18FFFFFF"), C("#6615141E"), C("#2AFFFFFF"), C("#E4E0F0"),
        C("#F015141E"), C("#1AFFFFFF"), C("#FF6B7C"), C("#58D69A"),
        C("#FF5C7A"), C("#7E7CFF"));

    public static void Apply(string? key, AmbientPalette? palette = null)
    {
        if (palette != null) Palette = palette;
        key ??= "RosePaper";
        Current = key.ToLowerInvariant() switch
        {
            "porcelain" => Porcelain,
            "warmsand" => WarmSand,
            "carbon" => Carbon,
            "pureblack" => PureBlack,
            "dynamic" => BuildDynamic(Palette),
            _ => RosePaper
        };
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
