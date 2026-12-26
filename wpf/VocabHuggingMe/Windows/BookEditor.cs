using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using MessageBox = System.Windows.MessageBox;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace VocabHuggingMe.Windows;

public partial class SettingsWindow
{
    private void ReloadLibrary(string name)
    {
        _vocab.LoadAll(); RebuildBookCombo();
        BookCombo.SelectedItem = name;
        RefreshMarksView(); _onPlaylistChanged(); UpdateNowPlayingLabel();
    }
    sealed class FormPanel
    {
        public readonly Window Dialog;
        readonly StackPanel fields = new();
        public FormPanel(SettingsWindow owner, string title, bool large = false)
        {
            Dialog = new Window
            {
                Owner = owner,
                Title = title,
                Width = large ? 590 : 430,
                Height = large ? Math.Min(760, SystemParameters.WorkArea.Height - 40) : 345,
                MinWidth = 380,
                MinHeight = 260,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Ink("#F8FAFC"),
                FontFamily = owner.FontFamily
            };
            var body = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = "确定", IsDefault = true, Style = (Style)owner.FindResource("PrimaryBtn") };
            ok.Click += (_, _) => { try { Submit(); Dialog.DialogResult = true; } catch (Exception ex) { MessageBox.Show(Dialog, ex.Message, "请检查填写内容"); } };
            footer.Children.Add(new Button { Content = "取消", IsCancel = true, Style = (Style)owner.FindResource("FlatBtn"), Margin = new Thickness(0, 0, 10, 0) });
            footer.Children.Add(ok); DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
            body.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Dialog.Content = body;
        }
        public Action Submit = () => { };
        public TextBlock Hint(string label)
        {
            var caption = Label(label); caption.Margin = new Thickness(0, 8, 0, 5); caption.TextWrapping = TextWrapping.Wrap;
            fields.Children.Add(caption); return caption;
        }
        public TextBox Field(string label, string text = "", bool lines = false)
        {
            Hint(label);
            var box = new TextBox
            {
                Text = text,
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 14,
                FontFamily = VocabularyFont.Family,
                AcceptsReturn = lines,
                MinLines = lines ? 2 : 1,
                TextWrapping = TextWrapping.Wrap
            };
            fields.Children.Add(box); return box;
        }
        public ComboBox Choice(string label, string[] choices)
        {
            Hint(label); var box = new ComboBox { ItemsSource = choices, SelectedIndex = 0, Padding = new Thickness(7) };
            fields.Children.Add(box); return box;
        }
        public bool Show() => Dialog.ShowDialog() == true;
    }
    string AskName(string title, string initial = "", bool create = false)
    {
        var form = new FormPanel(this, title);
        var name = form.Field("词库名称", initial);
        var category = create ? form.Choice("词库类型", Library.Types) : null;
        form.Submit = () =>
        {
            var value = name.Text.Trim();
            if (value.Length == 0 || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || _vocab.Books.Any(b => b.Name.Equals(value, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("请填写未使用的有效名称。");
            if (create) _vocab.Personal!.Save(value, category!.Text, []);
        };
        return form.Show() ? name.Text.Trim() : "";
    }
    private void BookAction(object sender, RoutedEventArgs e)
    {
        try
        {
            string action = ((Button)sender).Tag.ToString()!;
            var personal = _vocab.Personal!;
            if (action == "new")
            {
                var name = AskName("新建词库", create: true);
                if (name != "") { ScopeCombo.SelectedIndex = 0; StatusCombo.SelectedIndex = 0; SearchBox.Clear(); ReloadLibrary(name); }
                return;
            }
            var row = VocabGrid.SelectedItem as VocabRowItem;
            if (action == "copy")
            {
                var rows = GetTargetRows().ToList();
                if (rows.Count == 0) throw new InvalidOperationException("请先选择词条。");
                var targets = _vocab.Books.Where(b => b.Custom && rows.All(r => r.Source != b.Name)).Select(b => b.Name).ToArray();
                if (targets.Length == 0) throw new InvalidOperationException("请先新建一个目标词库。");
                var copy = new FormPanel(this, "复制词条");
                var target = copy.Choice($"将 {rows.Count} 条复制到", targets);
                copy.Hint("副本有独立的收藏、已学和播放记录。");
                if (!copy.Show()) return;
                var dest = _vocab.Books.Single(b => b.Name == target.Text);
                personal.Save(dest.Name, dest.Category, [.. dest.Words, .. rows.Select(r => Library.Copy(r.Entry))]);
                ReloadLibrary(dest.Name); return;
            }
            var selected = action is "add" or "export" ? BookCombo.Text : row?.Source;
            var book = _vocab.Books.FirstOrDefault(b => b.Name == selected) ?? throw new InvalidOperationException("请先选择词库或词条。");
            if (action == "export")
            {
                var dialog = new Microsoft.Win32.SaveFileDialog { FileName = book.Name, Filter = "JSON 词库|*.json|CSV 表格|*.csv", AddExtension = true, OverwritePrompt = true };
                if (dialog.ShowDialog(this) == true)
                {
                    if (_vocab.Books.Any(b => b.Path.Equals(dialog.FileName, StringComparison.OrdinalIgnoreCase))) throw new IOException("请另选位置，避免覆盖原词库。");
                    Library.Export(book, dialog.FileName);
                }
                return;
            }
            var entry = row?.Entry;
            if (action == "restore")
            {
                if (!personal.Edited(entry!)) throw new InvalidOperationException("此词条没有个人修订。");
                if (!Confirm("移除此条个人修订，恢复词库原文？")) return;
                personal.Revise(entry!, null);
            }
            else if (action == "delete")
            {
                var rows = GetTargetRows().ToList();
                if (!book.Custom || rows.Any(r => r.Source != book.Name)) throw new InvalidOperationException("只能删除同一个自定义词库的词条。");
                if (!Confirm($"从「{book.Name}」删除 {rows.Count} 条？历史播放记录会保留。")) return;
                personal.Save(book.Name, book.Category, book.Words.Except(rows.Select(r => r.Entry)).ToList());
            }
            else
            {
                if (action == "add" && !book.Custom) throw new InvalidOperationException("请先新建或选择一个自定义词库。");
                var source = action == "add" ? null : entry;
                var word = EditEntry(book, source);
                if (word == null) return;
                if (book.Custom)
                {
                    var words = book.Words.ToList();
                    if (source == null) words.Add(word); else words[words.IndexOf(source)] = word;
                    personal.Save(book.Name, book.Category, words);
                }
                else personal.Revise(source!, word);
            }
            ReloadLibrary(book.Name);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "词库管理", MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    bool Confirm(string prompt) => MessageBox.Show(this, prompt, "确认操作", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    WordEntry? EditEntry(VocabBook book, WordEntry? source)
    {
        var word = source == null ? new WordEntry { Id = "user-" + Guid.NewGuid().ToString("N"), Kind = book.Category == "日语语法" ? "grammar" : "" } : Library.Copy(source);
        if (source != null) word.Id = source.Id;
        var form = new FormPanel(this, (source == null ? "添加词条" : book.Custom ? "编辑词条" : "个人修订") + " · " + book.Name, true);
        if (!book.Custom) form.Hint("修订仅保存在本机，原词库不变。可用「恢复原文」撤销。");
        bool jp = !word.IsLesson && (book.Category == "日语单词" || book.Name.StartsWith("JLPT-N"));
        var parsed = Regex.Match(word.Word, @"^([一-鿿々ぁ-ゖァ-ヺーˇ〜～]+)(?:（([ぁ-ゖァ-ヺーˇ〜～]+)）)?([⓪①-⑳]*)$");
        jp &= source == null || parsed.Success;
        var head = form.Field(word.IsLesson ? "句型 / 规则" : jp ? "日语单词" : "词条", jp ? parsed.Groups[1].Value.Replace("ˇ", "") : word.Word);
        Func<string> result = () => head.Text.Trim();
        if (jp)
        {
            var kana = form.Field("读音（纯假名词可留空）", parsed.Groups[2].Value.Replace("ˇ", ""));
            var pitch = form.Field("音调（可留空，多项用逗号分隔）", string.Join(",", parsed.Groups[3].Value.Select(c => Practice.Digits.IndexOf(c))));
            result = () => Practice.Japanese(head.Text.Trim(), kana.Text.Trim(), pitch.Text.Trim());
            var preview = form.Hint(""); preview.FontFamily = VocabularyFont.Family; preview.FontSize = 21; preview.Foreground = Ink("#0369A1");
            void Update() { try { preview.Text = result(); } catch (FormatException ex) { preview.Text = ex.Message; } }
            foreach (var input in new[] { head, kana, pitch }) input.TextChanged += (_, _) => Update();
            Update();
        }
        var type = form.Field(word.IsLesson ? "简短接续" : "词性", word.Translations.FirstOrDefault()?.Type ?? "");
        var meaning = form.Field("中文释义", word.Translations.FirstOrDefault()?.Translation ?? "");
        var more = word.Translations.Skip(1).Select((extra, i) => (Type: form.Field($"词性 {i + 2}", extra.Type), Meaning: form.Field($"释义 {i + 2}", extra.Translation))).ToList();
        var examples = form.Field("例句（每行一条）", string.Join("\n", word.Phrases.Select(p => p.Phrase)), true);
        var translations = form.Field("例句翻译（逐行对应）", string.Join("\n", word.Phrases.Select(p => p.Translation)), true);
        var readings = word.IsLesson ? form.Field("例句读音（逐行对应）", string.Join("\n", word.Phrases.Select(p => p.Reading)), true) : null;
        var connection = word.IsLesson ? form.Field("完整接续", word.Connection) : null;
        var explanation = word.IsLesson ? form.Field("说明", word.Explanation, true) : null;
        var note = word.IsLesson ? form.Field("注意", word.Note) : null;
        var related = word.IsLesson ? form.Field("辨析", word.Related) : null;
        form.Submit = () =>
        {
            word.Word = result();
            if (word.Word.Length == 0 || string.IsNullOrWhiteSpace(meaning.Text)) throw new FormatException("请填写词条和释义。");
            if (word.Translations.Count == 0) word.Translations.Add(new());
            word.Translations[0] = new() { Type = type.Text.Trim(), Translation = meaning.Text.Trim() };
            for (int j = 0; j < more.Count; j++)
                word.Translations[j + 1] = new() { Type = more[j].Type.Text.Trim(), Translation = more[j].Meaning.Text.Trim() };
            static string[] Lines(TextBox? box) => (box?.Text ?? "").Replace("\r", "").Split('\n');
            var a = Lines(examples); var b = Lines(translations); var c = Lines(readings);
            if (b.Skip(a.Length).Concat(c.Skip(a.Length)).Any(x => x.Trim() != "")) throw new FormatException("请核对例句、翻译和读音的行数。");
            List<PhraseItem> phrases = [];
            for (int i = 0; i < a.Length; i++)
            {
                var ph = word.Phrases.ElementAtOrDefault(i) ?? new();
                ph.Phrase = a[i].Trim(); ph.Translation = b.ElementAtOrDefault(i)?.Trim() ?? "";
                if (readings != null) ph.Reading = c.ElementAtOrDefault(i)?.Trim() ?? "";
                if (ph.Phrase != "" || ph.Translation != "") phrases.Add(ph);
            }
            word.Phrases = phrases;
            if (word.IsLesson) { word.Connection = connection!.Text; word.Explanation = explanation!.Text; word.Note = note!.Text; word.Related = related!.Text; }
        };
        return form.Show() ? word : null;
    }
}
