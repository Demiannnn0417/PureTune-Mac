using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CloudLitePlayer.Models;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private void ToggleQueue()
    {
        HideSearchSuggest();
        _isQueueOpen = !_isQueueOpen;
        _queueHost.IsVisible = _isQueueOpen;
        if (_isQueueOpen) RenderQueue();
        else _queueHost.Children.Clear();
        RefreshTopBarButtons();
    }

    private void RenderQueue()
    {
        if (!_isQueueOpen) { _queueHost.Children.Clear(); _queueHost.IsVisible = false; return; }
        _queueHost.Children.Clear();
        _queueHost.IsVisible = true;
        var t = AppTheme.Current;

        var backdrop = new Border { Background = AppTheme.Brush(AppTheme.C("#26000000")) };
        backdrop.PointerPressed += (_, _) => ToggleQueue();
        _queueHost.Children.Add(backdrop);

        var queue = _player.Queue.ToList();
        int currentIndex = -1;
        if (_currentTrack != null)
            currentIndex = queue.FindIndex(x => SameTrack(x, _currentTrack));
        var upcoming = currentIndex >= 0 ? queue.Skip(currentIndex + 1).ToList() : queue.ToList();

        var panel = new Border
        {
            Width = 372,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 76, 14, 112),
            Background = Ui.B(AppTheme.WithAlpha(t.IsDark ? t.Surface : t.Card, 0.97)),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)110 : (byte)54, 40, 16),
            ClipToBounds = true
        };
        // Clicking inside the panel must never hit the dismiss backdrop.
        panel.PointerPressed += (_, e) => e.Handled = true;

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(16, 14, 16, 12) };

        // Header
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Height = 36 };
        var headLeft = Ui.Row(8,
            Ui.Text("播放队列", 17, FontWeight.Bold, Ui.B(t.TextPrimary)),
            Ui.Pill($"{queue.Count} 首", AppTheme.WithAlpha(t.Accent, 0.15), t.Accent, 10.5, 21, 8));
        header.Children.Add(headLeft);
        var clearUpcoming = Ui.IconButton(Icons.Trash, "清空待播歌曲", () =>
        {
            int removed = _player.ClearUpcoming();
            ShowToast(removed > 0 ? $"已清空 {removed} 首待播歌曲" : "没有待播歌曲", 1.8);
            RenderQueue();
        }, 30, 15, t.TextMuted, t.Hover, 9);
        clearUpcoming.IsVisible = upcoming.Count > 0;
        Grid.SetColumn(clearUpcoming, 1);
        header.Children.Add(clearUpcoming);
        var close = Ui.IconButton(Icons.Close, "关闭队列", ToggleQueue, 30, 16, t.TextSecondary, t.Hover, 9);
        Grid.SetColumn(close, 2);
        header.Children.Add(close);
        layout.Children.Add(header);

        // Now playing card
        var nowPlaying = BuildQueueNowPlaying();
        Grid.SetRow(nowPlaying, 1);
        layout.Children.Add(nowPlaying);

        // Upcoming list
        var listHost = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        if (upcoming.Count == 0)
        {
            var emptyStack = new StackPanel
            {
                Orientation = Orientation.Vertical, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            emptyStack.Children.Add(new Border { Width = 58, Height = 58, CornerRadius = new CornerRadius(29), Background = Ui.B(t.Surface), Child = Ui.Icon(Icons.Queue, 26, Ui.B(t.TextMuted)), HorizontalAlignment = HorizontalAlignment.Center });
            emptyStack.Children.Add(Ui.Text("后面没有待播歌曲了", 13.5, FontWeight.Medium, Ui.B(t.TextSecondary)));
            emptyStack.Children.Add(Ui.Text("从任意歌单开始播放，或通过歌曲「更多」菜单添加歌曲到队列。", 12, fg: Ui.B(t.TextMuted), wrap: true, maxLines: 2, align: TextAlignment.Center));
            listHost.Children.Add(new Border { Child = emptyStack });
        }
        else
        {
            var list = new ListBox
            {
                Classes = { "plain" },
                ItemsSource = upcoming,
                ItemTemplate = new FuncDataTemplate<TrackItem>((track, _) => BuildQueueRow(track, upcoming)),
                Padding = new Thickness(0)
            };
            listHost.Children.Add(list);
        }
        Grid.SetRow(listHost, 2);
        layout.Children.Add(listHost);

        panel.Child = layout;
        _queueHost.Children.Add(panel);
    }

    private Control BuildQueueNowPlaying()
    {
        var t = AppTheme.Current;
        var card = new Border
        {
            Background = Ui.B(t.Surface), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(10), Margin = new Thickness(0, 8, 0, 0)
        };
        if (_currentTrack == null)
        {
            card.Child = Ui.Col(4,
                Ui.Text("当前没有播放歌曲", 13, FontWeight.SemiBold),
                Ui.Muted("选择一首歌开始聆听", 11.5));
            return card;
        }
        var cover = Ui.Cover(_currentTrack.ThumbCoverUrl, 48, 10);
        var title = Ui.Text(_currentTrack.Name, 13, FontWeight.SemiBold, Ui.B(t.Accent));
        var artist = Ui.Text(_currentTrack.Artists, 11.5, fg: Ui.B(t.TextSecondary));
        var col = Ui.Col(2, title, artist);
        col.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        grid.Children.Add(cover);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        var state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        state.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Ui.B(t.Accent) });
        state.Children.Add(Ui.Text("正在播放", 11, FontWeight.Medium, Ui.B(t.Accent)));
        Grid.SetColumn(state, 2);
        grid.Children.Add(state);
        card.Child = grid;
        return card;
    }

    private Control BuildQueueRow(TrackItem? track, List<TrackItem> upcoming)
    {
        if (track is null) return new Border { Height = 54, IsHitTestVisible = false };
        var t = AppTheme.Current;
        var border = new Border
        {
            CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 6, 4, 6), Height = 54,
            Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand)
        };
        Ui.OnHover(border, hover => border.Background = hover ? Ui.B(t.Hover) : Brushes.Transparent);
        border.DoubleTapped += (_, _) => _ = StartTrackAsync(track, 0);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        var cover = Ui.Cover(track.ThumbCoverUrl, 36, 8);
        grid.Children.Add(cover);
        var col = Ui.Col(1,
            Ui.Text(track.Name, 13, FontWeight.Medium, Ui.B(t.TextPrimary)),
            Ui.Text(track.Artists, 11, fg: Ui.B(t.TextMuted)));
        col.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var playBtn = Ui.IconButton(Icons.Play, "立即播放", () => _ = StartTrackAsync(track, 0), 28, 14, t.TextSecondary, t.Hover, 8);
        var removeBtn = Ui.IconButton(Icons.Close, "从队列移除", () => RemoveFromQueue(track), 28, 14, t.TextMuted, t.Hover, 8);
        actions.Children.Add(playBtn);
        actions.Children.Add(removeBtn);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);
        border.Child = grid;
        return border;
    }

    private void RemoveFromQueue(TrackItem track)
    {
        var (removed, wasCurrent, next) = _player.RemoveFromQueue(track);
        if (!removed) return;
        ShowToast($"已从队列移除「{track.Name}」", 1.8);
        if (wasCurrent && next != null) _ = StartTrackAsync(next, 0);
    }
}
