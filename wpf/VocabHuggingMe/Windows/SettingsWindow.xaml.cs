using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace VocabHuggingMe.Windows;

public sealed class VocabRowItem : System.ComponentModel.INotifyPropertyChanged
{
    private long _plays;
    public long Plays
    {
        get => _plays;
        set { if (_plays != value) { _plays = value; PropertyChanged?.Invoke(this, new(nameof(Plays))); } }
    }
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public bool IsChecked { get; set; }
    public string Source { get; init; } = string.Empty;
    public string Headword { get; init; } = string.Empty;
    public string Reading { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Translation { get; init; } = string.Empty;
    public bool IsStarred { get; set; }
    public bool IsLearned { get; set; }
    public string StarGlyph => IsStarred ? "★" : "☆";
    public Brush StarColor => new SolidColorBrush(
        IsStarred ? Color.FromRgb(234, 179, 8) : Color.FromRgb(148, 163, 184));
    public WordEntry Entry { get; init; } = null!;
}

public partial class SettingsWindow : Window
{
    public const string AllStarsFolder = "全部收藏";
    public const string LearnedFolder = "已学";
    private static readonly Regex ReadingRx = new(@"^([^\(（]+?)[\(（]([^\)）]+)[\)）]\s*(.*)$");

    private readonly AppConfig _config;
    private readonly VocabService _vocab;
    private readonly Action _onAppearanceChanged;
    private readonly Action _onPlaylistChanged;
    private readonly Action<WordEntry> _onPreviewWord;
    private readonly Action _onNextWord;
    private readonly Action _onExit;
    private bool _initializing = true;

    private readonly ObservableCollection<VocabRowItem> _rows = [];
    private List<WordEntry> _currentMarked = [];

    public SettingsWindow(
        AppConfig config,
        VocabService vocab,
        WordScheduler scheduler,
        Action onAppearanceChanged,
        Action onPlaylistChanged,
        Action<WordEntry> onPreviewWord,
        Action onNextWord,
        Action onExit)
    {
        _scheduler = scheduler;
        _config = config;
        _vocab = vocab;
        _onAppearanceChanged = onAppearanceChanged;
        _onPlaylistChanged = onPlaylistChanged;
        _onPreviewWord = onPreviewWord;
        _onNextWord = onNextWord;
        _onExit = onExit;

        InitializeComponent();
        HeadColumn.FontFamily = ReadingColumn.FontFamily = VocabularyFont.Family;
        DetailText.FontFamily = MarkedWordsList.FontFamily = VocabularyFont.Family;
        VocabGrid.ItemsSource = _rows;
        LoadValues();
        _initializing = false;
        MainTabs.SelectionChanged += (_, e) => { if (e.Source == MainTabs) { RefreshRecords(); RefreshCounts(); } };
        IsVisibleChanged += (_, _) => { if (IsVisible) { RefreshRecords(); RefreshCounts(); } };
        var midnight = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        midnight.Tick += (_, _) => { if (IsVisible && RecordsTab.IsSelected && _day != DateTime.Today) RefreshRecords(); };
        midnight.Start();

        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
    }

    public void RefreshMarksView()
    {
        var prev = FolderList.SelectedItem?.ToString();
        FolderList.Items.Clear();
        FolderList.Items.Add(AllStarsFolder);
        FolderList.Items.Add(LearnedFolder);
        foreach (var f in _config.Folders) FolderList.Items.Add(f);
        if (prev is not null && FolderList.Items.Contains(prev)) FolderList.SelectedItem = prev;
        else FolderList.SelectedIndex = 0;
        PopulateMarkedWords();
        PopulateVocabGrid();
        RefreshRecords();
    }

    private void LoadValues()
    {
        foreach (ComboBoxItem item in StyleCombo.Items)
            if (item.Tag?.ToString() == _config.Style.ToString())
            { StyleCombo.SelectedItem = item; break; }

        foreach (ComboBoxItem item in OrderCombo.Items)
            if (item.Tag?.ToString() == _config.Order.ToString())
            { OrderCombo.SelectedItem = item; break; }

        TintSlider.Value = _config.GlassTintPercent;
        TintLabel.Text = $"{_config.GlassTintPercent}%";
        NearReflectionCheck.IsChecked = _config.NearReflection;
        NearReflectionCheck.IsEnabled = _config.Style == OverlayVisualStyle.CrystalGlass;
        SnowCheck.IsChecked = _config.SnowEnabled;
        WhiteTextCheck.IsChecked = _config.WhiteTextInGlass;
        ClickThroughCheck.IsChecked = _config.ClickThrough;
        PauseHoverCheck.IsChecked = _config.PauseOnHover;
        ToolbarCheck.IsChecked = _config.ShowToolbarOnHover;
        LockCheck.IsChecked = _config.AutoPause;
        LoopCheck.IsChecked = _config.Loop;
        CountsCheck.IsChecked = _config.ShowCounts;
        ContentLevel.SelectedIndex = _config.HeadOnly ? 0 : _config.ShowPhrases ? 2 : 1;
        MixWeight.SelectedIndex = _config.EqualMix ? 1 : 0;
        MaskChoice.SelectedIndex = _config.MaskMode;
        RevealSlider.Value = _config.Reveal;
        ClozeCheck.IsChecked = _config.Cloze;
        UpdatePractice();
        SkipLearnedCheck.IsChecked = _config.SkipLearned;
        IncludeLearnedReviewCheck.IsChecked = _config.IncludeLearnedInReview;
        _config.StartWithWindows = StartupService.IsEnabled();
        StartupCheck.IsChecked = _config.StartWithWindows;

        WordColorBox.Text = _config.WordColor;
        TypeColorBox.Text = _config.TypeColor;
        TransColorBox.Text = _config.TranslationColor;
        PhraseColorBox.Text = _config.PhraseColor;

        IntervalBox.Text = _config.IntervalSeconds.ToString();
        WordSizeBox.Text = _config.WordFontSize.ToString();
        DetailSizeBox.Text = _config.DetailFontSize.ToString();

        RebuildBookCombo();
        UpdateNowPlayingLabel();
        PopulateVocabGrid();
        RefreshMarksView();
    }

    private void RebuildBookCombo()
    {
        var prev = BookCombo.SelectedItem?.ToString();
        BookCombo.Items.Clear();
        foreach (var b in _vocab.Books) BookCombo.Items.Add(b.Name);
        if (prev is not null && BookCombo.Items.Contains(prev)) BookCombo.SelectedItem = prev;
        else if (BookCombo.Items.Contains(_config.SelectedBook)) BookCombo.SelectedItem = _config.SelectedBook;
        else if (BookCombo.Items.Count > 0) BookCombo.SelectedIndex = 0;
    }

    private void UpdateNowPlayingLabel()
    {
        NowPlayingLabel.ToolTip = string.Join(" + ", _config.SelectedBooks);
        if (!string.IsNullOrWhiteSpace(_config.ReviewTarget))
            NowPlayingLabel.Text = $"正在复习  {_config.ReviewTarget}";
        else if (_config.SelectedBooks.Count > 1)
            NowPlayingLabel.Text = $"正在混合播放  {_config.SelectedBooks.Count} 个词库";
        else
            NowPlayingLabel.Text = $"正在播放  {_config.SelectedBook}";
    }

    private static (string head, string reading) SplitWordAndReading(string raw)
    {
        var m = ReadingRx.Match(raw.Trim());
        if (!m.Success) return (raw.Trim(), string.Empty);
        var head = m.Groups[1].Value.Trim();
        if (Regex.IsMatch(head, @"^[ァ-ヿーˇ]+$") && !Regex.IsMatch(m.Groups[2].Value, @"^[ぁ-ゖァ-ヿーˇ]+$"))
        {
            // A loanword's parenthesis holds its source spelling, not its kana.
            return ($"{head.Replace("ˇ", "")}（{m.Groups[2].Value}）", head + m.Groups[3].Value.Trim());
        }
        var reading = (m.Groups[2].Value + m.Groups[3].Value).Trim();
        return (head, reading);
    }

    private void PopulateVocabGrid()
    {
        _rows.Clear();
        var scopeTag = (ScopeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "current";
        var statusTag = (StatusCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "all";
        var query = SearchBox.Text ?? string.Empty;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;

        IEnumerable<VocabBook> targetBooks;
        if (scopeTag == "all")
        {
            targetBooks = _vocab.Books;
        }
        else
        {
            var selected = BookCombo.SelectedItem?.ToString() ?? _config.SelectedBook;
            targetBooks = _vocab.Books.Where(b => b.Name == selected);
        }

        var kind = scopeTag == "all" ? "mixed" : targetBooks.FirstOrDefault()?.Words.FirstOrDefault()?.Kind;
        bool lesson = kind is "grammar" or "conjugation";
        HeadColumn.Header = kind switch { "grammar" => "语法", "conjugation" => "变形", "mixed" => "词条", _ => "单词" };
        HeadColumn.Width = lesson ? 210 : 160;
        ReadingColumn.Visibility = lesson ? Visibility.Collapsed : Visibility.Visible;
        TypeColumn.Header = kind switch { "grammar" => "接续", "conjugation" => "词尾 / 规则", "mixed" => "词性 / 接续", _ => "词性" };
        TypeColumn.Width = lesson ? 150 : 105;
        DetailPanel.Header = lesson ? $"{HeadColumn.Header}详情" : "词条详情";
        DetailText.Text = "选择上方任意词条查看详情";
        var hits = SearchService.Search(targetBooks, query, SearchPhrasesCheck.IsChecked == true, maxResults: int.MaxValue);
        foreach (var h in hits)
        {
            bool starred = _config.IsStarred(h.Entry.StudyKey);
            bool learned = _config.LearnedWords.Contains(h.Entry.StudyKey);
            if (statusTag == "unlearned" && learned) continue;
            if (statusTag == "learned" && !learned) continue;
            if (statusTag == "starred" && !starred) continue;

            var ledger = _scheduler.Stats(h.SourceBook);
            bool seen = ledger.Seen(h.Entry.Key, _config.Order);
            long count = ledger.Plays(h.Entry.Key);
            if (statusTag == "pending" && (seen || learned) || statusTag == "seen" && !seen ||
               statusTag == "unseen" && seen || statusTag == "never" && count > 0) continue;
            var (head, reading) = h.Entry.IsLesson ? (h.Entry.Word, "") : SplitWordAndReading(h.Entry.Word);
            var firstTr = h.Entry.Translations.FirstOrDefault();
            var transText = string.Join("；", h.Entry.Translations.Select(t => t.Translation));
            _rows.Add(new VocabRowItem
            {
                Plays = count,
                Source = h.SourceBook,
                Headword = head,
                Reading = reading,
                Type = firstTr?.Type ?? string.Empty,
                Translation = transText,
                IsStarred = starred,
                IsLearned = learned,
                Entry = h.Entry
            });
        }
        WordCountText.Text = $"{_rows.Count} 条";
    }

    private void PopulateMarkedWords()
    {
        MarkedWordsList.Items.Clear();
        _currentMarked.Clear();
        var folder = FolderList.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(folder)) return;

        var allWords = _vocab.Books.SelectMany(b => b.Words)
            .GroupBy(w => w.StudyKey)
            .ToDictionary(g => g.Key, g => g.First());

        IEnumerable<string> keys = folder switch
        {
            LearnedFolder => _config.LearnedWords,
            AllStarsFolder => _config.StarredWords.Union(_config.FolderMarks.Keys),
            _ => _config.FolderMarks.Where(kv => kv.Value.Contains(folder)).Select(kv => kv.Key)
        };

        foreach (var k in keys)
        {
            if (!allWords.TryGetValue(k, out var entry)) continue;
            if (folder != LearnedFolder && !_config.IncludeLearnedInReview && _config.LearnedWords.Contains(k)) continue;
            _currentMarked.Add(entry);
            var tr = entry.Translations.FirstOrDefault()?.Translation ?? string.Empty;
            var tag = _config.LearnedWords.Contains(k) ? " [已学]" : "";
            MarkedWordsList.Items.Add($"{entry.Word}{tag}  —  {tr}");
        }
    }

    private void BookCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_initializing) PopulateVocabGrid();
    }

    private void StartPlayBookBtn_Click(object sender, RoutedEventArgs e)
    {
        var name = BookCombo.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(name)) return;
        _config.SelectedBook = name;
        _config.SelectedBooks = [name];
        _config.ReviewTarget = string.Empty;
        UpdateNowPlayingLabel();
        _onPlaylistChanged();
    }

    private void MixPlayBtn_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "选择混合播放词库",
            Width = 340,
            Height = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize
        };
        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = "勾选要混合播放的词库：", Margin = new Thickness(0, 0, 0, 10), FontWeight = FontWeights.SemiBold });
        var checks = new Dictionary<string, System.Windows.Controls.CheckBox>();
        var currentSet = _config.SelectedBooks.Count > 0 ? new HashSet<string>(_config.SelectedBooks) : new HashSet<string> { _config.SelectedBook };
        var listPanel = new StackPanel();
        foreach (var b in _vocab.Books)
        {
            var cb = new System.Windows.Controls.CheckBox
            {
                Content = $"{b.Name}（{b.Words.Count} 条）",
                IsChecked = currentSet.Contains(b.Name),
                Margin = new Thickness(0, 0, 0, 6)
            };
            checks[b.Name] = cb;
            listPanel.Children.Add(cb);
        }
        sp.Children.Add(new ScrollViewer { Height = 210, Content = listPanel });
        var ok = new Button { Content = "开始混合播放", Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        ok.Click += (_, _) =>
        {
            var picked = checks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
            if (picked.Count == 0 && _vocab.Books.Count > 0) picked.Add(_vocab.Books[0].Name);
            _config.SelectedBooks = picked;
            _config.SelectedBook = picked.FirstOrDefault() ?? string.Empty;
            _config.ReviewTarget = string.Empty;
            UpdateNowPlayingLabel();
            _onPlaylistChanged();
            win.Close();
        };
        sp.Children.Add(ok);
        win.Content = sp;
        win.ShowDialog();
    }

    private void ImportBookBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON 词库 (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var data = Library.Read(dlg.FileName);
            var name = Path.GetFileNameWithoutExtension(dlg.FileName);
            if (_vocab.Books.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                name = AskName("导入为独立词库", name + " 副本");
                if (name == "") return;
            }
            _vocab.Personal!.Save(name, data.Category, data.Words);
            ReloadLibrary(name);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"导入失败：{ex.Message}", "导入词库", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ReloadBooksBtn_Click(object sender, RoutedEventArgs e)
    {
        ReloadLibrary(BookCombo.Text);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_initializing) PopulateVocabGrid();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initializing) PopulateVocabGrid();
    }

    private void VocabGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VocabGrid.SelectedItem is not VocabRowItem row) return;
        var entry = row.Entry;
        var lines = new List<string> { $"{entry.Word}  ·  {row.Source}  ·  播放 {_scheduler.Stats(row.Source).Plays(entry.Key)} 次{(_vocab.Personal!.Edited(entry) ? "  ·  个人修订" : "")}" };
        foreach (var tr in entry.Translations)
            lines.Add(string.IsNullOrWhiteSpace(tr.Type) ? tr.Translation : $"{tr.Type}  {tr.Translation}");
        DetailScroll.ScrollToTop();
        if (entry.IsLesson)
        {
            lines.Add((entry.Kind == "grammar" ? "接续　" : "规则　") + entry.Connection);
            lines.Add("说明　" + entry.Explanation);
            int n = 0;
            foreach (var ph in entry.Phrases)
            {
                lines.Add($"\n{++n}.  {ph.Phrase}　{ph.Translation}");
                if (!string.IsNullOrWhiteSpace(ph.Reading)) lines.Add("　 " + ph.Reading);
            }
            if (entry.Note.Length > 0) lines.Add("\n注意　" + entry.Note);
            if (entry.Related.Length > 0) lines.Add("辨析　" + entry.Related);
        }
        else foreach (var ph in entry.Phrases.Take(2))
                lines.Add(string.IsNullOrWhiteSpace(ph.Translation) ? ph.Phrase : $"{ph.Phrase}    {ph.Translation}");
        DetailText.Text = string.Join("\n", lines);
    }

    private void VocabGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (VocabGrid.SelectedItem is VocabRowItem row) _onPreviewWord(row.Entry);
    }

    private void RowStar_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not VocabRowItem row) return;
        _config.ToggleFolder(row.Entry.StudyKey, "默认收藏");
        _onAppearanceChanged();
        PopulateVocabGrid();
        PopulateMarkedWords();
    }

    private void RowLearned_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.CheckBox)?.DataContext is not VocabRowItem row) return;
        if (_config.LearnedWords.Contains(row.Entry.StudyKey)) _config.LearnedWords.Remove(row.Entry.StudyKey);
        else _config.LearnedWords.Add(row.Entry.StudyKey);
        _onAppearanceChanged();
        PopulateVocabGrid();
        PopulateMarkedWords();
    }

    private IEnumerable<VocabRowItem> GetTargetRows()
    {
        var checkedRows = _rows.Where(r => r.IsChecked).ToList();
        if (checkedRows.Count > 0) return checkedRows;
        return VocabGrid.SelectedItem is VocabRowItem single ? [single] : [];
    }

    private void BatchStarBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in GetTargetRows())
            if (!_config.IsInFolder(r.Entry.StudyKey, "默认收藏")) _config.ToggleFolder(r.Entry.StudyKey, "默认收藏");
        _onAppearanceChanged();
        PopulateVocabGrid();
        PopulateMarkedWords();
    }

    private void BatchLearnedBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in GetTargetRows()) _config.LearnedWords.Add(r.Entry.StudyKey);
        _onAppearanceChanged();
        PopulateVocabGrid();
        PopulateMarkedWords();
    }

    private void BatchUnlearnBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in GetTargetRows()) _config.LearnedWords.Remove(r.Entry.StudyKey);
        _onAppearanceChanged();
        PopulateVocabGrid();
        PopulateMarkedWords();
    }

    private void StyleCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (StyleCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<OverlayVisualStyle>(item.Tag?.ToString(), out var st))
        {
            _config.Style = st;
            NearReflectionCheck.IsEnabled = st == OverlayVisualStyle.CrystalGlass;
            _onAppearanceChanged();
        }
    }

    private void OrderCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (OrderCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<PlaybackOrder>(item.Tag?.ToString(), out var ord))
        {
            _config.Order = ord;
            _onPlaylistChanged();
            PopulateVocabGrid();
        }
    }

    private void TintSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing) return;
        _config.GlassTintPercent = (int)Math.Round(e.NewValue);
        TintLabel.Text = $"{_config.GlassTintPercent}%";
        _onAppearanceChanged();
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _config.NearReflection = NearReflectionCheck.IsChecked == true;
        _config.SnowEnabled = SnowCheck.IsChecked == true;
        _config.WhiteTextInGlass = WhiteTextCheck.IsChecked == true;
        _config.ClickThrough = ClickThroughCheck.IsChecked == true;
        _config.PauseOnHover = PauseHoverCheck.IsChecked == true;
        _config.ShowToolbarOnHover = ToolbarCheck.IsChecked == true;

        _config.SkipLearned = SkipLearnedCheck.IsChecked == true;
        _config.IncludeLearnedInReview = IncludeLearnedReviewCheck.IsChecked == true;
        _onAppearanceChanged();
        PopulateMarkedWords();
    }

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool wantEnabled = StartupCheck.IsChecked == true;
        if (StartupService.SetEnabled(wantEnabled))
        {
            _config.StartWithWindows = wantEnabled;
            _onAppearanceChanged();
        }
        else
        {
            _initializing = true;
            StartupCheck.IsChecked = StartupService.IsEnabled();
            _initializing = false;
            MessageBox.Show(this, "无法写入 Windows 启动项，请检查权限或安全软件设置。", "设置失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ColorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _config.WordColor = WordColorBox.Text.Trim();
        _config.TypeColor = TypeColorBox.Text.Trim();
        _config.TranslationColor = TransColorBox.Text.Trim();
        _config.PhraseColor = PhraseColorBox.Text.Trim();
        _onAppearanceChanged();
    }

    private void IntervalBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (int.TryParse(IntervalBox.Text.Trim(), out int val))
        {
            _config.IntervalSeconds = Math.Clamp(val, 2, 120);
            IntervalBox.Text = _config.IntervalSeconds.ToString();
            UpdatePractice();
            _onAppearanceChanged();
        }
    }

    private void FontBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (int.TryParse(WordSizeBox.Text.Trim(), out int ws))
            _config.WordFontSize = Math.Clamp(ws, 14, 64);
        if (int.TryParse(DetailSizeBox.Text.Trim(), out int ds))
            _config.DetailFontSize = Math.Clamp(ds, 11, 40);
        WordSizeBox.Text = _config.WordFontSize.ToString();
        DetailSizeBox.Text = _config.DetailFontSize.ToString();
        _onAppearanceChanged();
    }

    private void FolderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initializing) PopulateMarkedWords();
    }

    private void NewFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new FolderInputDialog();
        if (dlg.ShowDialog() != true) return;
        var name = dlg.FolderName.Trim();
        if (string.IsNullOrEmpty(name) || _config.Folders.Contains(name) || name == AllStarsFolder || name == LearnedFolder) return;
        _config.Folders.Add(name);
        _onAppearanceChanged();
        RefreshMarksView();
        FolderList.SelectedItem = name;
    }

    private void DeleteFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderList.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(folder) || folder == "默认收藏" || folder == AllStarsFolder || folder == LearnedFolder) return;
        _config.Folders.Remove(folder);
        foreach (var kv in _config.FolderMarks.ToList())
        {
            kv.Value.Remove(folder);
            if (kv.Value.Count == 0)
            {
                _config.FolderMarks.Remove(kv.Key);
                _config.StarredWords.Remove(kv.Key);
            }
        }
        if (_config.ReviewTarget == folder) _config.ReviewTarget = string.Empty;
        _onAppearanceChanged();
        UpdateNowPlayingLabel();
        RefreshMarksView();
    }

    private void StartReviewBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderList.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(folder)) return;
        _config.ReviewTarget = folder;
        UpdateNowPlayingLabel();
        _onPlaylistChanged();
    }

    private void RemoveFromFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        int idx = MarkedWordsList.SelectedIndex;
        var folder = FolderList.SelectedItem?.ToString();
        if (idx < 0 || idx >= _currentMarked.Count || string.IsNullOrEmpty(folder)) return;
        var word = _currentMarked[idx].StudyKey;
        if (folder == LearnedFolder) _config.LearnedWords.Remove(word);
        else if (folder == AllStarsFolder)
        {
            _config.FolderMarks.Remove(word);
            _config.StarredWords.Remove(word);
        }
        else _config.ToggleFolder(word, folder);
        _onAppearanceChanged();
        PopulateMarkedWords();
        PopulateVocabGrid();
    }

    private void MarkedWordsList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        int idx = MarkedWordsList.SelectedIndex;
        if (idx >= 0 && idx < _currentMarked.Count) _onPreviewWord(_currentMarked[idx]);
    }

    private void ExitBtn_Click(object sender, RoutedEventArgs e) => _onExit();
}
