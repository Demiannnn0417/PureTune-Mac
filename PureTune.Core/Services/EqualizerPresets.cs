namespace CloudLitePlayer.Services;

/// <summary>7-band graphic equalizer presets (BASS DX8 ParamEQ) and custom gain helpers.</summary>
public static class EqualizerPresets
{
    public const int BandCount = 7;
    public static readonly string[] BandLabels = { "80 Hz", "200 Hz", "500 Hz", "1 kHz", "2.5 kHz", "6 kHz", "12 kHz" };
    public static readonly float[] BandCenters = { 80f, 200f, 500f, 1000f, 2500f, 6000f, 12000f };
    public const float MinGain = -12f;
    public const float MaxGain = 12f;

    public static readonly IReadOnlyList<(string Key, string Name, float[] Gains)> All = new[]
    {
        ("Off", "关闭", new float[] { 0, 0, 0, 0, 0, 0, 0 }),
        ("Pop", "流行", new float[] { 0, 1, 2, 2.5f, 1.5f, 0.5f, 0 }),
        ("Rock", "摇滚", new float[] { 4, 2.5f, -1, -2, 0.5f, 2.5f, 3.5f }),
        ("Classical", "古典", new float[] { 3, 1.5f, 0, 0, -0.5f, 1.5f, 3 }),
        ("Jazz", "爵士", new float[] { 3, 1.5f, 0.5f, 1, 2, 1.5f, 2 }),
        ("Vocal", "人声", new float[] { -2, -1, 1.5f, 3.5f, 3.5f, 1.5f, -1 }),
        ("Bass", "低音增强", new float[] { 5.5f, 3.5f, 1.5f, 0, -0.5f, -1, -1 }),
        ("Custom", "自定义", new float[] { 0, 0, 0, 0, 0, 0, 0 })
    };

    public static float[] GetGains(string? preset, IReadOnlyList<double>? custom = null)
    {
        string key = (preset ?? "Off").Trim();
        var presetEntry = All.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        var gains = new float[BandCount];
        if (presetEntry.Key != null && !presetEntry.Key.Equals("Custom", StringComparison.OrdinalIgnoreCase))
            Array.Copy(presetEntry.Gains, gains, BandCount);
        else if (custom != null)
        {
            for (int i = 0; i < BandCount && i < custom.Count; i++)
                gains[i] = (float)Math.Clamp(custom[i], MinGain, MaxGain);
        }
        return gains;
    }

    public static bool IsFlat(float[] gains) => gains.All(g => Math.Abs(g) < 0.01f);

    public static string DisplayName(string? preset)
    {
        string key = (preset ?? "Off").Trim();
        var entry = All.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return entry.Key == null ? "关闭" : entry.Name;
    }
}
