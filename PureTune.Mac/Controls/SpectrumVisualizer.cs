using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PureTune.Mac.Controls;

/// <summary>
/// Soft spectrum + wave visualizer driven by the live BASS FFT data of the always-on mixer.
/// Rendered with Avalonia primitives so it works in both the real window and the headless harness.
/// </summary>
public sealed class SpectrumVisualizer : Control
{
    private const int HalfBars = 24;
    private const int PointCount = 48;

    private readonly double[] _levels = new double[HalfBars];
    private readonly double[] _wave = new double[PointCount];
    private readonly double[] _waveBack = new double[PointCount];
    private double _phase;
    private Color _primary = Color.Parse("#FF5C7A");
    private Color _secondary = Color.Parse("#7E7CFF");
    private bool _configured;

    public int DecodeSize { get; set; } = 20;

    public void SetColors(Color primary, Color secondary)
    {
        _primary = primary;
        _secondary = secondary;
        InvalidateVisual();
    }

    public void Update(float[]? fft, bool hasFft)
    {
        DecodeSize = Math.Max(1, DecodeSize);
        double dt = 0.05;
        _phase += dt * (hasFft ? 1.3 : 0.45);
        double attack = 1.0 - Math.Exp(-7.0 * dt);
        double decay = 1.0 - Math.Exp(-3.0 * dt);

        for (int i = 0; i < HalfBars; i++)
        {
            double t = HalfBars <= 1 ? 0 : (double)i / (HalfBars - 1);
            double target;
            if (hasFft && fft != null)
            {
                int bin0 = Math.Clamp((int)(1 + Math.Pow(t, 1.45) * 68), 1, 118);
                int bin1 = Math.Clamp(bin0 + 3, bin0, 122);
                double sum = 0;
                for (int b = bin0; b <= bin1 && b < fft.Length; b++) sum += fft[b];
                double mag = sum / Math.Max(1, bin1 - bin0 + 1);
                // dB-normalised energy with a small high-frequency tilt so upper bands stay lively.
                double db = 20.0 * Math.Log10(Math.Max(mag, 1e-7)) + 88.0 + t * 16.0;
                double energy = Math.Pow(Math.Clamp(db / 88.0, 0.0, 1.0), 0.8);
                target = Math.Clamp(0.06 + energy * 0.94, 0.0, 1.0);
            }
            else
            {
                target = 0.10 + 0.06 * (0.5 + 0.5 * Math.Sin(_phase + t * Math.PI * 2.2));
            }
            double prev = _levels[i];
            _levels[i] = prev + (target - prev) * (target > prev ? attack : decay);
        }

        // Smooth wave envelopes from the same levels.
        for (int i = 0; i < PointCount; i++)
        {
            double t = (double)i / (PointCount - 1);
            double window = Math.Pow(Math.Sin(Math.PI * t), 0.78);
            double d = Math.Abs(t * 2.0 - 1.0);
            double level = _levels[(int)Math.Round(d * (HalfBars - 1))];
            double swell = 0.62 + 0.38 * Math.Sin(_phase * 1.25 + t * Math.PI * 3.0);
            double swellBack = 0.62 + 0.38 * Math.Cos(_phase * 0.95 - t * Math.PI * 2.3 + 0.7);
            double targetFront = (0.10 + level * 0.86 * swell) * window;
            double targetBack = (0.14 + level * 0.95 * swellBack) * window;
            _wave[i] += (targetFront - _wave[i]) * (targetFront > _wave[i] ? attack : decay);
            _waveBack[i] += (targetBack - _waveBack[i]) * (targetBack > _waveBack[i] ? attack : decay);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 1; i < PointCount - 1; i++)
            {
                _wave[i] = (_wave[i - 1] + _wave[i] * 2 + _wave[i + 1]) * 0.25;
                _waveBack[i] = (_waveBack[i - 1] + _waveBack[i] * 2 + _waveBack[i + 1]) * 0.25;
            }
        }
        _configured = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 10 || h < 10) return;
        if (!_configured) Update(null, false);
        var accentBrush = new SolidColorBrush(_primary);
        var secondaryBrush = new SolidColorBrush(_secondary);

        // Back wave (soft, wide) drawn behind the bars.
        DrawWave(context, w, h, _waveBack, Color.FromArgb(54, _secondary.R, _secondary.G, _secondary.B), 0.72, fill: true);
        DrawWave(context, w, h, _wave, Color.FromArgb(32, _primary.R, _primary.G, _primary.B), 0.9, fill: true);

        // Symmetric rounded bars, low frequencies in the centre and highs toward both edges.
        double barWidth = 3.2, gap = 2.6;
        double totalWidth = HalfBars * 2 * barWidth + (HalfBars * 2 - 1) * gap;
        double startX = (w - totalWidth) / 2;
        double maxH = h * 0.66;
        double baseline = h - 2;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < HalfBars; i++)
            {
                int signedIndex = side < 0 ? HalfBars - 1 - i : HalfBars + i;
                double x = startX + signedIndex * (barWidth + gap);
                double level = Math.Clamp(_levels[i], 0, 1);
                double barH = Math.Max(3.0, 3.0 + level * maxH);
                byte alpha = (byte)Math.Clamp(34 + level * 165, 34, 205);
                var brush = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(alpha, _primary.R, _primary.G, _primary.B), 0),
                        new GradientStop(Color.FromArgb((byte)(alpha * 0.52), _secondary.R, _secondary.G, _secondary.B), 0.72),
                        new GradientStop(Color.FromArgb(0, _secondary.R, _secondary.G, _secondary.B), 1)
                    }
                };
                context.DrawRectangle(brush, null, new Rect(x, baseline - barH, barWidth, barH), barWidth / 2, barWidth / 2);
            }
        }

        // Front wave line.
        DrawWaveLine(context, w, h, _wave, Color.FromArgb(130, 255, 255, 255), 1.25);
        _ = accentBrush; _ = secondaryBrush;
    }

    private static void DrawWave(DrawingContext context, double w, double h, double[] levels, Color color, double amplitude, bool fill)
    {
        if (!fill) return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            double baseY = h - 2;
            g.BeginFigure(new Point(0, baseY), true);
            for (int i = 0; i < PointCount; i++)
            {
                double x = w * i / (PointCount - 1);
                double y = baseY - levels[i] * h * 0.56 * amplitude;
                g.LineTo(new Point(x, y));
            }
            g.LineTo(new Point(w, baseY));
            g.EndFigure(true);
        }
        context.DrawGeometry(new SolidColorBrush(color), null, geometry);
    }

    private static void DrawWaveLine(DrawingContext context, double w, double h, double[] levels, Color color, double thickness)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            double baseY = h - 2;
            g.BeginFigure(new Point(0, baseY - levels[0] * h * 0.5), false);
            for (int i = 1; i < PointCount; i++)
            {
                double x = w * i / (PointCount - 1);
                double y = baseY - levels[i] * h * 0.5;
                g.LineTo(new Point(x, y));
            }
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(new SolidColorBrush(color), thickness), geometry);
    }
}
