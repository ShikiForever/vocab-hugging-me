using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Wpf.Ui.Controls;
using CheckBox = System.Windows.Controls.CheckBox;

namespace VocabHuggingMe.Windows;

public partial class SettingsWindow : FluentWindow
{
    public const string AllStarsFolder = "全部收藏";
    public const string LearnedFolder = "已学";

    private readonly AppConfig _config;
    private readonly VocabService _vocab;
    private readonly Action _onAppearanceChanged;
    private readonly Action _onPlaylistChanged;
    private readonly Action<WordEntry> _onPreviewWord;
    private readonly Action _onNextWord;
    private readonly Action _onExit;
    private bool _initializing = true;

    private List<SearchHit> _currentHits = [];
    private List<WordEntry> _currentMarked = [];
    private readonly Dictionary<string, CheckBox> _bookChecks = [];

    public SettingsWindow(
        AppConfig config,
        VocabService vocab,
        Action onAppearanceChanged,
        Action onPlaylistChanged,
        Action<WordEntry> onPreviewWord,
        Action onNextWord,
        Action onExit)
    {
        _config = config;
        _vocab = vocab;
        _onAppearanceChanged = onAppearanceChanged;
        _onPlaylistChanged = onPlaylistChanged;
        _onPreviewWord = onPreviewWord;
        _onNextWord = onNextWord;
        _onExit = onExit;

        InitializeComponent();
        LoadValues();
        _initializing = false;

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
        SnowCheck.IsChecked = _config.SnowEnabled;
        WhiteTextCheck.IsChecked = _config.WhiteTextInGlass;
        ClickThroughCheck.IsChecked = _config.ClickThrough;
        PauseHoverCheck.IsChecked = _config.PauseOnHover;
        ToolbarCheck.IsChecked = _config.ShowToolbarOnHover;
        PhrasesCheck.IsChecked = _config.ShowPhrases;
        SkipLearnedCheck.IsChecked = _config.SkipLearned;
        IncludeLearnedReviewCheck.IsChecked = _config.IncludeLearnedInReview;

        WordColorBox.Text = _config.WordColor;
        TypeColorBox.Text = _config.TypeColor;
        TransColorBox.Text = _config.TranslationColor;
        PhraseColorBox.Text = _config.PhraseColor;

        IntervalBox.Value = _config.IntervalSeconds;
        WordSizeBox.Value = _config.WordFontSize;
        DetailSizeBox.Value = _config.DetailFontSize;

        RebuildBookCheckboxes();
        RunSearch();
        RefreshMarksView();
    }

    private void RebuildBookCheckboxes()
    {
        BooksCheckPanel.Children.Clear();
        _bookChecks.Clear();
        var active = _config.SelectedBooks.Count > 0
            ? new HashSet<string>(_config.SelectedBooks)
            : new HashSet<string> { _config.SelectedBook };

        foreach (var b in _vocab.Books)
        {
            var cb = new CheckBox
            {
                Content = $"{b.Name} ({b.Words.Count})",
                IsChecked = active.Contains(b.Name),
                Margin = new Thickness(0, 0, 14, 6)
            };
            _bookChecks[b.Name] = cb;
            BooksCheckPanel.Children.Add(cb);
        }
    }

    private void RunSearch()
    {
        var query = SearchBox.Text ?? string.Empty;
        var includePhrases = SearchPhrasesCheck.IsChecked == true;
        _currentHits = SearchService.Search(_vocab.Books, query, includePhrases);
        SearchResultsList.Items.Clear();
        foreach (var h in _currentHits)
        {
            SearchResultsList.Items.Add($"[{h.SourceBook}]  {h.Entry.Word}  —  {h.Summary}");
        }
        SearchCountText.Text = $"{_currentHits.Count} 条";
    }

    private void PopulateMarkedWords()
    {
        MarkedWordsList.Items.Clear();
        _currentMarked.Clear();
        var folder = FolderList.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(folder)) return;

        var allWords = _vocab.Books.SelectMany(b => b.Words)
            .GroupBy(w => w.Word)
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

    private void StyleCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (StyleCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<OverlayVisualStyle>(item.Tag?.ToString(), out var st))
        {
            _config.Style = st;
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
        _config.SnowEnabled = SnowCheck.IsChecked == true;
        _config.WhiteTextInGlass = WhiteTextCheck.IsChecked == true;
        _config.ClickThrough = ClickThroughCheck.IsChecked == true;
        _config.PauseOnHover = PauseHoverCheck.IsChecked == true;
        _config.ShowToolbarOnHover = ToolbarCheck.IsChecked == true;
        _config.ShowPhrases = PhrasesCheck.IsChecked == true;
        _config.SkipLearned = SkipLearnedCheck.IsChecked == true;
        _config.IncludeLearnedInReview = IncludeLearnedReviewCheck.IsChecked == true;
        _onAppearanceChanged();
        PopulateMarkedWords();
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

    private void IntervalBox_Changed(object sender, NumberBoxValueChangedEventArgs e)
    {
        if (_initializing || !e.NewValue.HasValue) return;
        _config.IntervalSeconds = Math.Clamp((int)Math.Round(e.NewValue.Value), 2, 120);
        _onAppearanceChanged();
    }

    private void FontBox_Changed(object sender, NumberBoxValueChangedEventArgs e)
    {
        if (_initializing) return;
        if (WordSizeBox.Value.HasValue) _config.WordFontSize = Math.Clamp((int)Math.Round(WordSizeBox.Value.Value), 14, 64);
        if (DetailSizeBox.Value.HasValue) _config.DetailFontSize = Math.Clamp((int)Math.Round(DetailSizeBox.Value.Value), 11, 40);
        _onAppearanceChanged();
    }

    private void ReloadBooksBtn_Click(object sender, RoutedEventArgs e)
    {
        _vocab.LoadAll();
        RebuildBookCheckboxes();
        RunSearch();
    }

    private void PlaySelectedBooksBtn_Click(object sender, RoutedEventArgs e)
    {
        var picked = _bookChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (picked.Count == 0 && _vocab.Books.Count > 0) picked.Add(_vocab.Books[0].Name);
        _config.SelectedBooks = picked;
        _config.SelectedBook = picked.FirstOrDefault() ?? string.Empty;
        _config.ReviewTarget = string.Empty;
        _onPlaylistChanged();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_initializing) RunSearch();
    }

    private void SearchFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initializing) RunSearch();
    }

    private void SearchResultsList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        int i = SearchResultsList.SelectedIndex;
        if (i >= 0 && i < _currentHits.Count) _onPreviewWord(_currentHits[i].Entry);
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
        RefreshMarksView();
    }

    private void StartReviewBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderList.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(folder)) return;
        _config.ReviewTarget = folder;
        _onPlaylistChanged();
    }

    private void RemoveFromFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        int idx = MarkedWordsList.SelectedIndex;
        var folder = FolderList.SelectedItem?.ToString();
        if (idx < 0 || idx >= _currentMarked.Count || string.IsNullOrEmpty(folder)) return;
        var word = _currentMarked[idx].Word;
        if (folder == LearnedFolder) _config.LearnedWords.Remove(word);
        else if (folder == AllStarsFolder)
        {
            _config.FolderMarks.Remove(word);
            _config.StarredWords.Remove(word);
        }
        else _config.ToggleFolder(word, folder);
        _onAppearanceChanged();
        PopulateMarkedWords();
    }

    private void MarkedWordsList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        int idx = MarkedWordsList.SelectedIndex;
        if (idx >= 0 && idx < _currentMarked.Count) _onPreviewWord(_currentMarked[idx]);
    }

    private void NextBtn_Click(object sender, RoutedEventArgs e) => _onNextWord();
    private void ExitBtn_Click(object sender, RoutedEventArgs e) => _onExit();
}
