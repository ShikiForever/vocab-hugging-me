using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Button = System.Windows.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using ColorConverter = System.Windows.Media.ColorConverter;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace VocabHuggingMe.Windows;

public partial class SettingsWindow
{
    private readonly WordScheduler _scheduler;
    public void OpenRecords() => MainTabs.SelectedItem = RecordsTab;
    private DateTime _day;
    readonly HashSet<string> expanded = [];
    private void UpdatePractice()
    {
        RevealLabel.Text = $"{_config.Reveal}%  ·  {Math.Max(2, _config.IntervalSeconds) * _config.Reveal / 100d:0.#} 秒后";
        PracticeOptions.Visibility = _config.Cloze ? Visibility.Visible : Visibility.Collapsed;
        PlaysColumn.Visibility = _config.ShowCounts ? Visibility.Visible : Visibility.Collapsed;
    }
    private void PracticeChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _config.AutoPause = LockCheck.IsChecked == true;
        _config.Loop = LoopCheck.IsChecked == true;
        _config.ShowCounts = CountsCheck.IsChecked == true;
        _config.HeadOnly = ContentLevel.SelectedIndex == 0;
        _config.ShowPhrases = ContentLevel.SelectedIndex == 2;
        _config.EqualMix = MixWeight.SelectedIndex == 1;
        _config.Cloze = ClozeCheck.IsChecked == true;
        _config.MaskMode = MaskChoice.SelectedIndex;
        _config.Reveal = (int)RevealSlider.Value;
        UpdatePractice(); _onAppearanceChanged();
    }
    private void RefreshCounts()
    {
        if (!BooksTab.IsSelected) return;
        foreach (var r in _rows) r.Plays = _scheduler.Stats(r.Source).Plays(r.Entry.Key);

    }
    public void PlaybackUpdated(WordEntry entry)
    {
        if (!IsVisible) return;
        RefreshRecords();
        if (!BooksTab.IsSelected) return;
        var row = _rows.FirstOrDefault(r => r.Entry == entry);
        if (row != null)
        {
            row.Plays = _scheduler.Stats(row.Source).Plays(entry.Key);
            if (row == VocabGrid.SelectedItem) VocabGrid_SelectionChanged(this, null!);

        }
        if (StatusCombo.SelectedIndex >= 4 && !_rows.Any(x => x.IsChecked) && !VocabGrid.IsKeyboardFocusWithin) PopulateVocabGrid();
    }
    private void ClearRecords(object sender, RoutedEventArgs e) => Reset(null, false);
    private void Reset(string? scope, bool round)
    {
        var prompt = round ? $"重新开始「{scope}」当前模式的本轮播放？累计次数和完整轮数将保留。" :
            scope == null ? "清空所有词库和复习列表的播放记录？" : $"清空「{scope}」所有模式的播放记录？";
        if (MessageBox.Show(this, prompt + "\n不会改动收藏、已学和个人修订。", "确认重置", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _scheduler.Reset(scope, round);
        _onPlaylistChanged(); RefreshRecords(); PopulateVocabGrid();
    }
    void RecordsChanged(object sender, RoutedEventArgs e) => RefreshRecords();
    static SolidColorBrush Ink(string hex) => new((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
    static TextBlock Label(string text, string color = "#334155", double size = 13) => new()
    { Text = text, Foreground = Ink(color), FontSize = size, VerticalAlignment = VerticalAlignment.Center };
    void RefreshRecords()
    {
        if (_initializing || !RecordsTab.IsSelected) return;
        _day = DateTime.Today;
        TodayValue.Text = _scheduler.Records.Sum(k => (long)k.Value.Today).ToString("N0");
        TotalValue.Text = _scheduler.Records.Sum(k => k.Value.Count).ToString("N0");
        KnownValue.Text = _config.LearnedWords.Count.ToString("N0");
        var mode = _config.Order;
        ModeCaption.Text = $"{(OrderCombo.SelectedItem as ComboBoxItem)?.Content}  ·  进度按本轮去重，累计次数包含复习。展开词库查看明细。";
        RecordList.Children.Clear();
        var books = _vocab.Books.ToList();
        var reviews = _scheduler.Records.Where(k => k.Value.Count > 0).Select(k => k.Key).Concat(_scheduler.Sources.Select(b => b.Name)).Distinct().ToList();
        foreach (var name in reviews)
        {
            if (name.StartsWith(WordScheduler.Review))
                books.Add(WordScheduler.ReviewBook(name[WordScheduler.Review.Length..], _vocab, _config));
            if (name.StartsWith(WordScheduler.Full) && books.FirstOrDefault(b => b.Name == name[WordScheduler.Full.Length..]) is { } src)
                books.Add(new() { Name = name, Words = src.Words });
        }
        var visible = books.Where(b => b.Name.Contains(RecordSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (AllRecords.IsChecked == true || _scheduler.Sources.Any(x => x.Name == b.Name) || _scheduler.Stats(b.Name).Count > 0));
        foreach (var book in RecentFirst.IsChecked == true ? visible.OrderByDescending(b => _scheduler.Stats(b.Name).Last) : visible.OrderBy(b => b.Name))
        {
            var name = book.Name;
            bool review = name.StartsWith(WordScheduler.Review) || name.StartsWith(WordScheduler.Full);
            var ledger = _scheduler.Stats(name);
            var state = ledger.Round(mode);
            var total = book.Words.Count;
            int learned = 0, played = 0, stars = 0;
            foreach (var w in book.Words)
            {
                if (!review && _config.LearnedWords.Contains(w.StudyKey)) learned++;
                else if (ledger.Seen(WordScheduler.ItemKey(name, w), mode)) played++;
                if (_config.IsStarred(w.StudyKey)) stars++;
            }
            int done = learned + played;
            var title = new StackPanel { Margin = new Thickness(8, 4, 0, 4) };
            var dock = new DockPanel();
            var count = Label($"{done:N0} / {total:N0}    ·    {(double)done / Math.Max(total, 1):P1}     {state.Rounds} 轮", "#0369A1");
            DockPanel.SetDock(count, Dock.Right); dock.Children.Add(count);
            var heading = Label(name, "#0F172A", 15); heading.FontWeight = FontWeights.SemiBold;
            heading.TextTrimming = TextTrimming.CharacterEllipsis; dock.Children.Add(heading);
            title.Children.Add(dock);
            var bar = new Grid { Height = 7, Margin = new Thickness(0, 10, 0, 8), Background = Ink("#E2E8F0") };
            foreach (var (n, color) in new[] { (learned, "#16A34A"), (played, "#2584E8"), (total - done, "#E2E8F0") })
            {
                if (n <= 0) continue;
                var segment = new Border { Background = Ink(color) };
                Grid.SetColumn(segment, bar.ColumnDefinitions.Count);
                bar.ColumnDefinitions.Add(new() { Width = new GridLength(n, GridUnitType.Star) }); bar.Children.Add(segment);
            }
            title.Children.Add(bar);
            var legend = new StackPanel { Orientation = Orientation.Horizontal };
            if (!review) legend.Children.Add(Label($"已学 {learned:N0}      ", "#15803D"));
            legend.Children.Add(Label($"已播放 {played:N0}      ", "#0369A1"));
            legend.Children.Add(Label($"待播放 {total - done:N0}", "#64748B"));
            title.Children.Add(legend);
            var details = new StackPanel { Margin = new Thickness(10, 8, 0, 4) };
            var last = ledger.Count == 0 ? "暂无" : ledger.Last.ToString("yyyy-MM-dd HH:mm");
            details.Children.Add(Label($"累计 {ledger.Count:N0} 次      今日 {ledger.Today:N0} 次      收藏 {stars:N0} 条      最近播放 {last}"));
            var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            void Add(string caption, Action action)
            {
                var button = new Button { Content = caption, Style = (Style)FindResource("FlatBtn"), Margin = new Thickness(0, 0, 8, 3) };
                button.Click += (_, _) => action(); buttons.Children.Add(button);
            }
            Add("继续播放", () =>
            {
                if (name.StartsWith(WordScheduler.Review)) _config.ReviewTarget = name[WordScheduler.Review.Length..];
                else
                {
                    var target = review ? name[WordScheduler.Full.Length..] : name;
                    _config.ReviewTarget = ""; _config.SelectedBook = target; _config.SelectedBooks = [target];
                    BookCombo.SelectedItem = target;
                }
                _onPlaylistChanged(); UpdateNowPlayingLabel(); RefreshRecords();
            });
            if (!review) Add("查看待播放词条", () =>
            {
                MainTabs.SelectedItem = BooksTab; ScopeCombo.SelectedIndex = 0; BookCombo.SelectedItem = name;
                SearchBox.Clear(); StatusCombo.SelectedIndex = 4; PopulateVocabGrid();
            });
            Add("重新开始本轮", () => Reset(name, true));
            Add("清空记录", () => Reset(name, false));
            details.Children.Add(buttons);
            var fold = new Expander { Header = title, Content = details, IsExpanded = expanded.Contains(name), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            fold.SizeChanged += (_, _) => title.Width = Math.Max(100, fold.ActualWidth - 52);
            fold.Expanded += (_, _) => expanded.Add(name); fold.Collapsed += (_, _) => expanded.Remove(name);
            RecordList.Children.Add(new Border
            {
                Background = Ink("#FFFFFF"),
                BorderBrush = Ink("#E2E8F0"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 8, 10),
                CornerRadius = new CornerRadius(9),
                Child = fold
            });
        }
        if (RecordList.Children.Count == 0) RecordList.Children.Add(Label("暂无匹配记录，可勾选「显示全部」查看其他词库。"));
    }
}
