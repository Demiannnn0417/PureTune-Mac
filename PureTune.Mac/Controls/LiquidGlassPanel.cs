using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace PureTune.Mac.Controls;

/// <summary>
/// Liquid-glass refraction layer for the floating player pill. Uses classic Skia image filters and
/// layered sampling of an offscreen backdrop snapshot: frosted blur, saturation boost, edge lens
/// magnification rings, animated liquid ripples (High), chromatic fringe, top gloss and rim highlights.
/// (SkSL runtime effects are intentionally avoided because SkiaSharp 2.88's runtime-effect JIT is
/// unreliable on macOS arm64; the classic pipeline below is stable on both CPU and GPU surfaces.)
/// </summary>
public sealed class LiquidGlassPanel : Control
{
    private SKImage? _backdrop;
    private float _originX, _originY, _snapScale = 1f;
    private float _time;
    private bool _hasBackdrop;

    public int Strength { get; set; } = 1; // 1 = Standard, 2 = High
    public float Radius { get; set; } = 24f;

    public void SetBackdrop(byte[] pixels, int pixelWidth, int pixelHeight, float originX, float originY, float snapScale)
    {
        if (pixels.Length < pixelWidth * pixelHeight * 4 || pixelWidth <= 0 || pixelHeight <= 0) return;
        try
        {
            var info = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var bitmap = new SKBitmap(info);
            Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
            var image = SKImage.FromBitmap(bitmap);
            var old = _backdrop;
            _backdrop = image;
            DisposeBackdropDeferred(old);
            _originX = originX;
            _originY = originY;
            _snapScale = Math.Max(0.01f, snapScale);
            _hasBackdrop = true;
            InvalidateVisual();
        }
        catch
        {
            // Keep the previous backdrop / fallback tint.
        }
    }

    public void SetTime(float seconds)
    {
        _time = seconds;
        if (_hasBackdrop) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (!_hasBackdrop || _backdrop == null || Bounds.Width < 2 || Bounds.Height < 2) return;
        context.Custom(new GlassDrawOperation(new Rect(Bounds.Size), _backdrop, Strength, Radius, _time, _originX, _originY, _snapScale));
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        var old = _backdrop;
        _backdrop = null;
        _hasBackdrop = false;
        DisposeBackdropDeferred(old);
    }

    /// <summary>A queued draw operation may still reference the previous Skia image for a frame or two
    /// after a rebuild; defer disposal so the renderer never touches freed native memory.</summary>
    private static void DisposeBackdropDeferred(SKImage? image)
    {
        if (image == null) return;
        DispatcherTimer.RunOnce(() =>
        {
            try { image.Dispose(); } catch { }
        }, TimeSpan.FromMilliseconds(1500));
    }

    private sealed class GlassDrawOperation : ICustomDrawOperation
    {
        private readonly SKImage _image;
        private readonly int _strength;
        private readonly float _radius, _time, _originX, _originY, _snapScale;

        public GlassDrawOperation(Rect bounds, SKImage image, int strength, float radius, float time, float originX, float originY, float snapScale)
        {
            Bounds = bounds;
            _image = image;
            _strength = Math.Clamp(strength, 1, 2);
            _radius = radius;
            _time = time;
            _originX = originX;
            _originY = originY;
            _snapScale = snapScale;
        }

        public Rect Bounds { get; }
        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature leaseFeature) return;
            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            if (canvas == null) return;
            float w = (float)Bounds.Width, h = (float)Bounds.Height;
            if (w < 2 || h < 2) return;
            float high = _strength >= 2 ? 1f : 0f;
            float innerPad = high > 0 ? 1f : 0f;

            var fullRect = new SKRect(0, 0, w, h);
            var clipPath = new SKPath();
            clipPath.AddRoundRect(new SKRoundRect(fullRect, _radius, _radius));
            canvas.Save();
            canvas.ClipPath(clipPath, SKClipOperation.Intersect, true);

            using var satFilter = SKColorFilter.CreateColorMatrix(SaturationMatrix(1.10f + 0.10f * high));
            using var blur = SKImageFilter.CreateBlur(2.8f + 1.7f * high, 2.8f + 1.7f * high);

            // 1) Base frosted backdrop, overscanned so the blur never reveals transparent edges.
            DrawBackdrop(canvas, 1.0f, 0f, 0f, 1.0f, blur, satFilter, fullRect);

            // 2) Edge lens rings: the closer to the rim, the more the backdrop is magnified/refracted.
            int rings = 5;
            float ringW = 6.5f + 1.0f * high;
            using (var ringPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High, ImageFilter = blur, ColorFilter = satFilter })
            {
                for (int i = 0; i < rings; i++)
                {
                    var outer = InsetRoundRect(fullRect, _radius, i * ringW);
                    var inner = InsetRoundRect(fullRect, _radius, (i + 1) * ringW);
                    if (inner.Width <= 2 || inner.Height <= 2) break;
                    using var ring = new SKPath { FillType = SKPathFillType.EvenOdd };
                    ring.AddRoundRect(new SKRoundRect(outer, Math.Max(0, _radius - i * ringW), Math.Max(0, _radius - i * ringW)));
                    ring.AddRoundRect(new SKRoundRect(inner, Math.Max(0, _radius - (i + 1) * ringW), Math.Max(0, _radius - (i + 1) * ringW)));
                    float zoom = 1.0f + 0.030f * (rings - i) * (0.72f + 0.34f * high);
                    float ripple = high > 0 ? MathF.Sin(_time * 1.35f + i * 0.9f) * 1.6f : 0f;
                    float shiftX = high > 0 ? MathF.Sin(_time * 0.72f + i * 0.6f) * 1.8f : 0f;
                    canvas.Save();
                    canvas.ClipPath(ring, SKClipOperation.Intersect, true);
                    DrawBackdrop(canvas, zoom, ripple, shiftX, 1.0f, blur, satFilter, fullRect);
                    canvas.Restore();
                }
            }

            // 3) High quality: chromatic fringe + moving liquid ripple bands on the outer rim.
            if (high > 0)
            {
                using var rimClip = new SKPath { FillType = SKPathFillType.EvenOdd };
                var outerClip = InsetRoundRect(fullRect, _radius, 0);
                var innerClip = InsetRoundRect(fullRect, _radius, 15f);
                rimClip.AddRoundRect(new SKRoundRect(outerClip, _radius, _radius));
                rimClip.AddRoundRect(new SKRoundRect(innerClip, Math.Max(0, _radius - 15), Math.Max(0, _radius - 15)));
                canvas.Save();
                canvas.ClipPath(rimClip, SKClipOperation.Intersect, true);

                float fringe = 2.2f + 0.8f * MathF.Sin(_time * 1.8f);
                using var redFilter = SKColorFilter.CreateColorMatrix(new float[]
                {
                    1.35f, 0, 0, 0, 0.02f,  0, 0.10f, 0, 0, 0,  0, 0, 0.12f, 0, 0,  0, 0, 0, 1, 0
                });
                using var blueFilter = SKColorFilter.CreateColorMatrix(new float[]
                {
                    0.10f, 0, 0, 0, 0,  0, 0.16f, 0, 0, 0,  0, 0, 1.38f, 0, 0.03f,  0, 0, 0, 1, 0
                });
                DrawBackdrop(canvas, 1.045f + 0.015f * MathF.Sin(_time * 1.1f), 0, -fringe, 0.38f, blur, redFilter, fullRect);
                DrawBackdrop(canvas, 1.045f + 0.015f * MathF.Cos(_time * 1.2f), 0, fringe, 0.38f, blur, blueFilter, fullRect);

                // Moving liquid sheen wave along the rim.
                float waveY = h * (0.5f + 0.32f * MathF.Sin(_time * 0.62f));
                using var waveShader = SKShader.CreateLinearGradient(
                    new SKPoint(0, waveY - h * 0.22f), new SKPoint(w, waveY + h * 0.10f),
                    new[] { new SKColor(255, 255, 255, 0), new SKColor(255, 255, 255, (byte)(MathF.Sin(_time * 1.3f) > 0 ? 34 : 22)), new SKColor(255, 255, 255, 0) },
                    new float[] { 0f, 0.5f, 1f }, SKShaderTileMode.Clamp);
                using var wavePaint = new SKPaint { Shader = waveShader, IsAntialias = true, BlendMode = SKBlendMode.Screen };
                canvas.DrawRect(fullRect, wavePaint);
                canvas.Restore();
            }

            // 4) Glass sheen: diagonal specular band, top gloss and rim strokes.
            float bandX = w * (0.18f + 0.06f * MathF.Sin(_time * 0.55f) * high);
            using (var bandPath = new SKPath())
            {
                bandPath.MoveTo(bandX, -10);
                bandPath.LineTo(bandX + w * 0.16f, -10);
                bandPath.LineTo(bandX + w * 0.34f, h + 10);
                bandPath.LineTo(bandX + w * 0.18f, h + 10);
                bandPath.Close();
                using var bandShader = SKShader.CreateLinearGradient(
                    new SKPoint(bandX, 0), new SKPoint(bandX + w * 0.24f, 0),
                    new[] { new SKColor(255, 255, 255, 0), new SKColor(255, 255, 255, (byte)(high > 0 ? 26 : 18)), new SKColor(255, 255, 255, 0) },
                    new float[] { 0f, 0.5f, 1f }, SKShaderTileMode.Clamp);
                using var bandPaint = new SKPaint { Shader = bandShader, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 7f) };
                canvas.DrawPath(bandPath, bandPaint);
            }

            using (var glossShader = SKShader.CreateLinearGradient(
                       new SKPoint(0, 0), new SKPoint(0, h * 0.72f),
                       new[] { new SKColor(255, 255, 255, (byte)(high > 0 ? 40 : 30)), new SKColor(255, 255, 255, 8), new SKColor(255, 255, 255, 0) },
                       new float[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp))
            using (var glossPaint = new SKPaint { Shader = glossShader, IsAntialias = true })
            {
                canvas.DrawRect(new SKRect(0, 0, w, h * 0.72f), glossPaint);
            }

            // Outer bright rim (strongest on top edge).
            var rimRect = InsetRoundRect(fullRect, _radius, 0.8f);
            var topLeft = new SKPoint(0, 0);
            var bottomRight = new SKPoint(w, h);
            using (var rimShader = SKShader.CreateLinearGradient(
                       topLeft, bottomRight,
                       new[] { new SKColor(255, 255, 255, 138), new SKColor(255, 255, 255, 46), new SKColor(255, 255, 255, 80) },
                       new float[] { 0f, 0.5f, 1f }, SKShaderTileMode.Clamp))
            using (var rimPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.25f, IsAntialias = true, Shader = rimShader })
            {
                canvas.DrawRoundRect(new SKRoundRect(rimRect, Math.Max(0, _radius - 0.8f), Math.Max(0, _radius - 0.8f)), rimPaint);
            }
            // Soft inner highlight line near the top edge.
            var innerRim = InsetRoundRect(fullRect, _radius, 2.6f);
            using (var innerShader = SKShader.CreateLinearGradient(
                       new SKPoint(0, 0), new SKPoint(0, h * 0.5f),
                       new[] { new SKColor(255, 255, 255, 64), new SKColor(255, 255, 255, 0) },
                       null, SKShaderTileMode.Clamp))
            using (var innerPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f, IsAntialias = true, Shader = innerShader })
            {
                canvas.DrawRoundRect(new SKRoundRect(innerRim, Math.Max(0, _radius - 2.6f), Math.Max(0, _radius - 2.6f)), innerPaint);
            }

            canvas.Restore();
            clipPath.Dispose();
            _ = innerPad;
        }

        /// <summary>Draws the backdrop snapshot mapped into the pill, magnified by zoom around the centre.</summary>
        private void DrawBackdrop(SKCanvas canvas, float zoom, float offsetY, float offsetX, float alpha,
            SKImageFilter blur, SKColorFilter colorFilter, SKRect dstRect)
        {
            try
            {
                float cx = (float)Bounds.Width * 0.5f, cy = (float)Bounds.Height * 0.5f;
                float s = _snapScale / Math.Max(0.05f, zoom);
                float tx = _originX + _snapScale * (cx - cx / zoom + offsetX);
                float ty = _originY + _snapScale * (cy - cy / zoom + offsetY);
                var matrix = SKMatrix.CreateScaleTranslation(s, s, tx, ty);
                using var shader = SKShader.CreateImage(_image, SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, matrix);
                if (shader == null) return;
                using var paint = new SKPaint
                {
                    Shader = shader,
                    IsAntialias = true,
                    FilterQuality = SKFilterQuality.High,
                    ImageFilter = blur,
                    ColorFilter = colorFilter,
                    Color = SKColors.White.WithAlpha((byte)Math.Clamp(alpha * 255, 0, 255))
                };
                canvas.DrawRect(dstRect, paint);
            }
            catch
            {
                // Ignore individual layered draws if a backend rejects a filter combination.
            }
        }

        private static SKRect InsetRoundRect(SKRect rect, float radius, float inset)
        {
            return new SKRect(rect.Left + inset, rect.Top + inset, rect.Right - inset, rect.Bottom - inset);
        }

        private static float[] SaturationMatrix(float s)
        {
            const float lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
            float a = 1f - s;
            return new[]
            {
                a * lr + s, a * lg, a * lb, 0f, 0.008f,
                a * lr, a * lg + s, a * lb, 0f, 0.008f,
                a * lr, a * lg, a * lb + s, 0f, 0.010f,
                0f, 0f, 0f, 1f, 0f
            };
        }

        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }
    }
}
