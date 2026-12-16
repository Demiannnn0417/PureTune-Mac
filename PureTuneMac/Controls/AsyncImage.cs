using Avalonia;
using Avalonia.Controls;
using PureTune.Mac.Services;

namespace PureTune.Mac.Controls;

/// <summary>An Image control that asynchronously loads a remote/embedded cover URL with caching.</summary>
public sealed class AsyncImage : Image
{
    public static readonly StyledProperty<string?> SourceUrlProperty =
        AvaloniaProperty.Register<AsyncImage, string?>(nameof(SourceUrl));

    public string? SourceUrl
    {
        get => GetValue(SourceUrlProperty);
        set => SetValue(SourceUrlProperty, value);
    }

    public int DecodeSize { get; set; } = 300;

    private CancellationTokenSource? _cts;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceUrlProperty)
            _ = LoadAsync(change.GetNewValue<string?>());
    }

    private async Task LoadAsync(string? url)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        if (string.IsNullOrWhiteSpace(url))
        {
            Source = null;
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        var bmp = await CoverService.Shared.GetAsync(url, DecodeSize, cts.Token);
        if (!cts.IsCancellationRequested && string.Equals(SourceUrl, url, StringComparison.Ordinal))
            Source = bmp;
    }
}
