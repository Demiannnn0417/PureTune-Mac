using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using PureTune.Mac.Controls;
using CloudLitePlayer.Models;
using Path = Avalonia.Controls.Shapes.Path;

namespace PureTune.Mac;

public static class Ui
{
    public static ThemePalette T => AppTheme.Current;
    public static IBrush B(Color c) => new SolidColorBrush(c);

    public static TextBlock Text(string text, double size = 13, FontWeight? weight = null, IBrush? fg = null,
        bool wrap = false, int maxLines = 1, TextAlignment align = TextAlignment.Left, double? lineHeight = null)
    {
        var tb = new TextBlock
        {
            Text = text ?? string.Empty,
            FontSize = size,
            FontWeight = weight ?? FontWeight.Normal,
            Foreground = fg ?? B(T.TextPrimary),
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            TextAlignment = align,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (maxLines > 0) tb.MaxLines = maxLines;
        if (lineHeight.HasValue) tb.LineHeight = lineHeight.Value;
        return tb;
    }

    public static TextBlock Muted(string text, double size = 12, bool wrap = false, int maxLines = 1, FontWeight? weight = null, double? lineHeight = null) =>
        Text(text, size, weight, B(T.TextSecondary), wrap, maxLines, lineHeight: lineHeight);

    public static Path Icon(string data, double size = 18, IBrush? fill = null)
    {
        return new Path
        {
            Data = Geometry.Parse(data),
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Fill = fill ?? B(T.TextPrimary),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    public static StackPanel Row(double spacing, params Control?[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
            if (child != null) panel.Children.Add(child);
        return panel;
    }

    public static StackPanel Col(double spacing, params Control?[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        foreach (var child in children)
            if (child != null) panel.Children.Add(child);
        return panel;
    }

    public static Border Spacer(double width = 0, double height = 0, bool expand = false)
    {
        var b = new Border { Width = width, Height = height, Background = Brushes.Transparent };
        if (expand) b.HorizontalAlignment = HorizontalAlignment.Stretch;
        return b;
    }

    public static Control Flexible(Control child)
    {
        child.HorizontalAlignment = HorizontalAlignment.Stretch;
        return child;
    }

    public static Button Btn(Control content, Action click, string kind = "secondary", string? tip = null,
        double? width = null, double? height = null, IBrush? bg = null, IBrush? fg = null, double radius = 12,
        Thickness? padding = null, double fontSize = 13, bool bold = false)
    {
        var btn = new Button
        {
            Content = content,
            Classes = { kind },
            Background = bg ?? Brushes.Transparent,
            Foreground = fg ?? B(T.TextPrimary),
            Padding = padding ?? new Thickness(14, 8),
            CornerRadius = new CornerRadius(radius),
            FontSize = fontSize,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Medium,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (width.HasValue) btn.Width = width.Value;
        if (height.HasValue) btn.Height = height.Value;
        if (tip != null) ToolTip.SetTip(btn, tip);
        btn.Click += (_, _) => click();
        return btn;
    }

    public static Button LabeledButton(string label, string? icon, Action click, bool primary = false,
        string? tip = null, double height = 38, double? width = null)
    {
        var fg = primary ? B(T.OnAccent) : B(T.TextPrimary);
        var content = Row(7,
            icon != null ? Icon(icon, 17, fg) : null,
            Text(label, 13, FontWeight.SemiBold, fg));
        var btn = Btn(content, click, primary ? "primary" : "secondary",
            bg: primary ? B(T.Accent) : B(T.Card),
            fg: fg, radius: height / 2, padding: new Thickness(18, 0), height: height, width: width, tip: tip);
        btn.BorderBrush = primary ? Brushes.Transparent : B(T.Border);
        btn.BorderThickness = new Thickness(1);
        return btn;
    }

    public static Button IconButton(string icon, string tip, Action click, double size = 34, double iconSize = 18,
        Color? fg = null, Color? bg = null, double radius = 10)
    {
        // Callers pass the palette's Hover colour for inactive icon buttons. Keep those transparent at
        // rest so long track lists stay calm; active states (AccentSoft / custom) remain persistent.
        bool hoverOnly = bg.HasValue && bg.Value == T.Hover;
        var btn = Btn(Icon(icon, iconSize, B(fg ?? T.TextSecondary)), click, "icon",
            bg: bg.HasValue && !hoverOnly ? B(bg.Value) : Brushes.Transparent, radius: radius,
            padding: new Thickness(0), width: size, height: size, tip: tip);
        return btn;
    }

    /// <summary>Recolours nested text/icon content inside a button (used when active pill state flips).</summary>
    public static void RecolorContent(Control? root, IBrush brush)
    {
        switch (root)
        {
            case null: return;
            case TextBlock tb: tb.Foreground = brush; return;
            case Path path: path.Fill = brush; return;
            case Panel panel:
                foreach (var child in panel.Children) RecolorContent(child, brush);
                return;
            case Decorator decorator when decorator.Child is Control c:
                RecolorContent(c, brush);
                return;
            case ContentControl cc when cc.Content is Control inner:
                RecolorContent(inner, brush);
                return;
        }
    }

    public static Border Card(Control? child = null, Thickness? padding = null, double radius = 18,
        IBrush? bg = null, IBrush? border = null, double borderThickness = 1)
    {
        var b = new Border
        {
            Background = bg ?? B(T.Card),
            BorderBrush = border ?? B(T.Border),
            BorderThickness = new Thickness(borderThickness),
            CornerRadius = new CornerRadius(radius),
            Padding = padding ?? new Thickness(16),
            ClipToBounds = true,
            Child = child
        };
        return b;
    }

    public static Border Pill(string text, Color bg, Color fg, double fontSize = 10, double height = 20, double padX = 8)
    {
        return new Border
        {
            Background = B(bg),
            CornerRadius = new CornerRadius(height / 2),
            Padding = new Thickness(padX, 0),
            Height = height,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = FontWeight.SemiBold,
                Foreground = B(fg),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
    }

    public static Border Cover(string? url, double size, double radius = 12, string placeholderIcon = Icons.Note)
    {
        var placeholder = new Grid
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(T.IsDark ? AppTheme.C("#2F3140") : AppTheme.C("#F3D9D6"), 0),
                    new GradientStop(T.IsDark ? AppTheme.C("#1C1D26") : AppTheme.C("#E6C7C4"), 1)
                }
            },
            Children =
            {
                Icon(placeholderIcon, Math.Max(14, size * 0.32), AppTheme.Brush(T.IsDark ? AppTheme.C("#88FFFFFF") : AppTheme.C("#88FFFFFF")))
            }
        };
        Grid.SetRowSpan(placeholder, 2);
        var img = new AsyncImage
        {
            // DecodeSize must be assigned before SourceUrl, because setting SourceUrl starts loading.
            DecodeSize = size >= 500 ? 800 : size >= 220 ? 400 : size >= 100 ? 300 : 150,
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            SourceUrl = string.IsNullOrWhiteSpace(url) ? null : url
        };
        var grid = new Grid { Children = { placeholder, img } };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            ClipToBounds = true,
            Background = B(T.Surface),
            Child = grid,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
    }

    public static Border ToggleSwitch(bool initial, Action<bool> changed)
    {
        bool state = initial;
        var knob = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
            Background = Brushes.White,
            HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0)
        };
        var track = new Border
        {
            Width = 42, Height = 24, CornerRadius = new CornerRadius(12),
            Background = state ? B(T.Accent) : B(T.Track),
            Child = knob,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        track.PointerPressed += (_, e) =>
        {
            state = !state;
            track.Background = state ? B(T.Accent) : B(T.Track);
            knob.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            changed(state);
            e.Handled = true;
        };
        return track;
    }

    public static Border SettingRow(string title, string subtitle, Control control)
    {
        var text = Col(2,
            Text(title, 13.5, FontWeight.Medium, B(T.TextPrimary)),
            Muted(subtitle, 11.5, wrap: true, maxLines: 2));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 9) };
        grid.Children.Add(text);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        text.Margin = new Thickness(0, 0, 18, 0);
        return new Border { Child = grid };
    }

    public static void OnHover(Control control, Action<bool> changed)
    {
        control.PointerEntered += (_, _) => changed(true);
        control.PointerExited += (_, _) => changed(false);
    }

    public static BoxShadows Shadow(byte alpha = 34, double blur = 28, double y = 10, double spread = 0, double x = 0)
    {
        return new BoxShadows(new BoxShadow
        {
            Blur = blur,
            OffsetX = x,
            OffsetY = y,
            Spread = spread,
            Color = Color.FromArgb(alpha, 0, 0, 0)
        });
    }

    public static MenuFlyout Flyout(params MenuItem[] items)
    {
        var flyout = new MenuFlyout();
        foreach (var item in items) flyout.Items.Add(item);
        return flyout;
    }

    public static MenuItem Menu(string header, Action click, string? icon = null, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    public static Border Separator(double marginY = 8) => new()
    {
        Height = 1,
        Background = B(T.Border),
        Margin = new Thickness(0, marginY),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    public static Slider ModernSlider(double min, double max, double value, Action<double> changed, double width = 120)
    {
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Width = width,
            Height = 24,
            VerticalAlignment = VerticalAlignment.Center
        };
        slider.ValueChanged += (_, e) => changed(e.NewValue);
        return slider;
    }

    public static Control SectionTitle(string title, string? subtitle = null, Control? trailing = null)
    {
        var left = Col(2, Text(title, 19, FontWeight.Bold, B(T.TextPrimary)),
            subtitle != null ? Muted(subtitle, 12) : null);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 6, 0, 12) };
        grid.Children.Add(left);
        if (trailing != null)
        {
            Grid.SetColumn(trailing, 1);
            trailing.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(trailing);
        }
        return grid;
    }

    public static string FormatCount(long n)
    {
        if (n >= 100_000_000) return $"{n / 100_000_000.0:0.#}亿";
        if (n >= 10_000) return $"{n / 10_000.0:0.#}万";
        return n > 0 ? n.ToString() : string.Empty;
    }

    public static string FormatDuration(long ms)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}" : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public static string FormatDuration(TimeSpan ts) => FormatDuration((long)ts.TotalMilliseconds);

    public static string FormatTotalDuration(IEnumerable<TrackItem> tracks)
    {
        long ms = 0;
        foreach (var t in tracks) ms += Math.Max(0, t.DurationMs);
        var ts = TimeSpan.FromMilliseconds(ms);
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours} 小时 {ts.Minutes} 分钟";
        return $"{ts.Minutes} 分钟";
    }
}
