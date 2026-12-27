using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VocabHuggingMe.Services;
using VocabHuggingMe.Models;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using FontFamily = System.Windows.Media.FontFamily;
using Screen = System.Windows.Forms.Screen;
using Key = System.Windows.Input.Key;

namespace VocabHuggingMe.Windows;

public partial class QuickPanel : Window
{
    public readonly MixDraft Draft;
    readonly bool tray;
    readonly AppConfig cfg;
    readonly WordScheduler scheduler;
    readonly VocabService vocab;
    public Action? Accept;
    public string Command = "";
    public PlaybackOrder Order;
    public bool Loop, Skip, Cloze;
    public int Interval, Level, Mask;
    readonly StackPanel menu = new(), body = new(), library = new();
    readonly ScrollViewer scroll = new(), bookScroll = new();
    readonly TextBlock notice = Text("", "#0369A1", 12);
    readonly TextBox search = new() { Margin = new Thickness(5), Padding = new Thickness(9, 6, 9, 6), ToolTip = "搜索词库名称" };
    readonly HashSet<string> collapsed = [];
    readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(155) };
    string page = "", pending = "";
    bool closing, discard;
    readonly System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
    System.Drawing.Rectangle area;
    bool left, compact;
    double scale;
    public QuickPanel(AppConfig config, VocabService service, WordScheduler engine, bool isTray, string status = "播放中")
    {
        cfg = config; vocab = service; scheduler = engine; tray = isTray;
        Draft = new(cfg, vocab.Books); Order = cfg.Order; Loop = cfg.Loop; Skip = cfg.SkipLearned; Cloze = cfg.Cloze;
        Interval = cfg.IntervalSeconds; Level = cfg.HeadOnly ? 0 : cfg.ShowPhrases ? 2 : 1; Mask = cfg.MaskMode;
        Palette.Apply(cfg.ThemeChoice);
        InitializeComponent();
        library.Margin = new Thickness(0, 0, 10, 0); body.Margin = new Thickness(0, 0, 10, 0); scroll.Content = body; bookScroll.Content = library;
        scroll.VerticalScrollBarVisibility = bookScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        search.TextChanged += (_, _) => { bookScroll.ScrollToTop(); Books(); };
        notice.Margin = new Thickness(8, 4, 6, 4);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(true); } };
        Closing += (_, _) => { delay.Stop(); if (!closing) discard = !tray; closing = true; };
        Closed += (_, _) => { if (!discard) Accept?.Invoke(); };
        if (tray)
        {
            this.status = status;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Shell.Background = Palette.Brush(Palette.Dark ? "#D023262D" : "#DAF8FAFD");
            var viewer = new ScrollViewer { Content = menu, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Main.Children.Add(viewer); Side.Visibility = Visibility.Collapsed;
            Width = 270;
            Menu();
            Height = MenuHeight();
            area = Screen.FromPoint(cursor).WorkingArea;
            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Placement.Place(h, area, cursor.X, cursor.Y, 270, (int)Math.Ceiling(Height));
                HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
                byte tint = Palette.Dark ? (byte)35 : (byte)246;
                Win32Native.ApplyAlwaysOnAcrylic(h, 160, tint, tint, tint);
                Palette.Caption(this);
                Position();
            };
            Loaded += (_, _) => { Position(); Activate(); };
            Deactivated += (_, _) => Finish();
            delay.Tick += (_, _) => { delay.Stop(); if (!closing) OpenPage(pending); };
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Draft.Review = "";
            Shell.Background = Palette.Brush("#F8FAFC"); Main.Width = 345;
            TopRow(Main, Heading("选择词库"));
            SearchHeader(Main); Main.Children.Add(bookScroll);
            Books(); OpenPage("混播比例");
        }
    }
    void Finish(bool cancel = false)
    {
        if (closing) return;
        if (!cancel) flushInput?.Invoke();
        closing = true; discard = cancel; Close();
    }
    double MenuHeight()
    {
        // Measure the unscrolled column so the last entry gets just the normal shell inset.
        menu.Measure(new System.Windows.Size(Main.Width, double.PositiveInfinity));
        return menu.DesiredSize.Height + Shell.Padding.Top + Shell.Padding.Bottom
            + Shell.BorderThickness.Top + Shell.BorderThickness.Bottom;
    }
    void Position()
    {
        scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int Px(double d) => (int)Math.Round(d * scale);
        compact = area.Width < Px(646);
        int w = Px(270), ext = page == "" ? 0 : Px(376);
        int x = Math.Clamp(cursor.X - w / 2, area.Left, Math.Max(area.Left, area.Right - w));
        left = x - area.Left > area.Right - x - w;
        DockPanel.SetDock(Main, left ? Dock.Right : Dock.Left);
        Main.Visibility = compact && page != "" ? Visibility.Collapsed : Visibility.Visible;
        if (compact && page != "") { w = ext; ext = 0; }
        int height = (int)Math.Ceiling(MenuHeight() * scale);
        Placement.Place(new WindowInteropHelper(this).Handle, area, x - (left ? ext : 0), cursor.Y - height, w + ext, height);
    }

    static TextBlock Text(string s, string color = "#1E293B", double size = 13) => new()
    {
        Text = s,
        Foreground = Palette.Brush(color),
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    static TextBlock Heading(string s)
    {
        var t = Text(s, "#0F172A", 15); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(9, 9, 6, 7); return t;
    }
    static void TopRow(DockPanel p, UIElement child, Dock dock = Dock.Top) { DockPanel.SetDock(child, dock); p.Children.Add(child); }
    static Button Btn(object content, Action run)
    {
        var b = new Button { Content = content, MinHeight = 30 };
        b.Click += (_, _) => run(); return b;
    }
    static Button Chip(string s, Action run, bool active = false)
    {
        var b = Btn(Text(s, active ? "#0369A1" : "#475569", 12), run);
        b.Padding = new Thickness(7, 4, 7, 4);
        if (active) b.Background = Palette.Brush("#E0F2FE");
        return b;
    }
    static void Line(StackPanel p) => p.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 5, 8, 5), Background = Palette.Brush("#E2E8F0") });
    static StackPanel Row() => new() { Orientation = Orientation.Horizontal };
    static TextBlock Glyph(string glyph)
    {
        var icon = Text(glyph, "#475569", 15); icon.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); icon.Width = 27; return icon;
    }
    readonly string status = "";
    public static string OrderText(PlaybackOrder order) => order switch { PlaybackOrder.Sequential => "顺序播放", PlaybackOrder.Random => "完全随机", _ => "随机不重复" };
    void Menu()
    {
        menu.Children.Clear();
        menu.Children.Add(Heading("Vocab Hugging Me"));
        void Caption(string s, string color = "#64748B")
        {
            var t = Text(s, color, 12); t.Margin = new Thickness(10, 0, 5, 3); t.ToolTip = s; menu.Children.Add(t);
        }
        Caption($"{status}   ·   {OrderText(Order)}   ·   {Interval} 秒");
        var shares = Draft.Percentages();
        if (Draft.Review != "") Caption("复习 · " + Draft.Review, "#0369A1");
        else
        {
            foreach (var name in Draft.Names.Take(3)) Caption($"{name}     {shares[name] / 10d:0.#}%", "#0369A1");
            if (Draft.Names.Count > 3) Caption($"另有 {Draft.Names.Count - 3} 本");
        }
        Line(menu);
        void Entry(string glyph, string name, string cmd = "")
        {
            var row = new DockPanel();
            TopRow(row, Glyph(glyph), Dock.Left);
            if (cmd == "") TopRow(row, Text("›", "#64748B", 17), Dock.Right);
            row.Children.Add(Text(name));
            var b = Btn(row, () => { delay.Stop(); if (cmd == "") OpenPage(name); else { Command = cmd; Finish(); } });
            b.Height = 34;
            if (page == name) b.Background = Palette.Brush("#E0F2FE");
            b.MouseEnter += (_, _) => { delay.Stop(); if (cmd == "" && name != page) { pending = name; delay.Start(); } };
            b.MouseLeave += (_, _) => delay.Stop();
            menu.Children.Add(b);
        }
        Entry("\uE8F1", "切换词库");
        if (Draft.Names.Count > 1 && Draft.Review == "") Entry("\uE9E9", "混播比例");
        Entry("\uE734", "收藏夹复习"); Line(menu);
        Entry("\uE8AB", "播放方式"); Entry("\uE823", "播放间隔"); Entry("\uE890", "显示内容"); Entry("\uE70F", "挖空复习"); Line(menu);
        Entry(status == "已隐藏" ? "" : "\uE73E", "显示悬浮窗", "visibility"); Entry("\uE81C", "播放记录", "records"); Entry("\uE80F", "打开主界面", "main");
        Line(menu); Entry("\uE7E8", "退出程序", "exit");
        if (tray && IsLoaded) Position();
    }

    void SearchHeader(DockPanel parent)
    {
        var row = new DockPanel();
        TopRow(row, Heading("搜索"), Dock.Left); row.Children.Add(search); TopRow(parent, row);
    }
    void OpenPage(string name)
    {
        if (closing) return;
        flushInput?.Invoke(); flushInput = null;
        bool changed = page != name;
        page = name;
        if (tray) Menu();
        Side.Visibility = page == "" ? Visibility.Collapsed : Visibility.Visible;
        if (notice.Parent is DockPanel oldFooter) oldFooter.Children.Remove(notice);
        if (tray && search.Parent is DockPanel oldHeader) oldHeader.Children.Remove(search);
        Side.Children.Clear(); body.Children.Clear(); notice.Text = "";
        if (page == "") return;
        var head = new DockPanel();
        if (compact) TopRow(head, Chip("‹ 返回", () => OpenPage("")), Dock.Left);
        head.Children.Add(Heading(name)); TopRow(Side, head);
        var footer = new DockPanel { Margin = new Thickness(0, 5, 0, 3) };
        TopRow(footer, Chip("  应用  ", () => Finish(), true), Dock.Right);
        TopRow(footer, Chip("取消", () => Finish(true)), Dock.Right);
        footer.Children.Add(notice); TopRow(Side, footer, Dock.Bottom);
        if (name == "切换词库")
        {
            SearchHeader(Side); Side.Children.Add(bookScroll); Books();
            if (changed) bookScroll.ScrollToTop();
            return;
        }
        Side.Children.Add(scroll); if (changed) scroll.ScrollToTop();
        void Option(string label, bool on, Action act)
        {
            var row = new DockPanel(); TopRow(row, Glyph(on ? "\uE73E" : ""), Dock.Left); row.Children.Add(Text(label));
            body.Children.Add(Btn(row, () => { act(); OpenPage(name); }));
        }
        void Choices(string[] labels, int index, Action<int> act)
        {
            foreach (var i in Enumerable.Range(0, labels.Length)) Option(labels[i], i == index, () => act(i));
        }
        switch (name)
        {
            case "混播比例": Mix(); break;
            case "播放方式":
                Choices(["顺序播放", "完全随机", "随机不重复"], (int)Order, i => Order = (PlaybackOrder)i); Line(body);
                Option("循环播放", Loop, () => Loop = !Loop); Option("跳过已学", Skip, () => Skip = !Skip); break;
            case "播放间隔":
                foreach (var n in new[] { 3, 5, 8, 10, 15, 20, 30 }) Option(n + " 秒", Interval == n, () => Interval = n);
                Line(body); var row = Row(); var input = new TextBox { Text = Interval.ToString(), Width = 75, Margin = new Thickness(10, 0, 8, 0) };
                row.Children.Add(input); row.Children.Add(Text("秒   ·   2 至 120 秒"));
                void Update()
                {
                    if (int.TryParse(input.Text, out int n) && n >= 2 && n <= 120) { Interval = n; Menu(); notice.Text = ""; } else notice.Text = "请输入 2 至 120";
                }
                input.TextChanged += (_, _) => Update();
                row.Children.Add(Chip("确定", () => { Update(); if (notice.Text == "") OpenPage(page); }));
                body.Children.Add(row); break;
            case "显示内容": Choices(["仅词条", "词条和释义", "完整版（含例句）"], Level, i => Level = i); break;
            case "挖空复习":
                Option("启用挖空复习", Cloze, () => Cloze = !Cloze); Line(body);
                body.Children.Add(Heading("日语单词"));
                Choices(["隐藏对应假名", "隐藏汉字", "随机二选一"], Mask, i => Mask = i); break;
            case "收藏夹复习":
                Option("返回普通播放", Draft.Review == "", () => Draft.Review = ""); Line(body);
                foreach (var target in new[] { "全部收藏" }.Concat(cfg.Folders).Append("已学").Distinct())
                {
                    int count = WordScheduler.ReviewBook(target, vocab, cfg).Words.Count;
                    Option($"{target}    {count:N0}", Draft.Review == target, () => Draft.Review = target);
                    body.Children[^1].IsEnabled = count > 0;
                }
                break;
        }
    }
    static int Category(string name) => name.Length >= 7 && name.StartsWith("JLPT-N") ? name.EndsWith("语法") ? 1 : 0 :
        name == "日语基础变形" ? 2 : name.EndsWith("-顺序") ? 3 : 4;
    void Books()
    {
        library.Children.Clear();
        notice.Text = $"已选 {Draft.Names.Count} 本";
        void Select(IEnumerable<string> names, string review = "")
        {
            try
            {
                Draft.Select(names); Draft.Review = review; Books();
                if (tray) Menu(); else OpenPage("混播比例");
            }
            catch (InvalidOperationException e) { notice.Text = e.Message; notice.ToolTip = e.Message; }
        }
        var query = search.Text.Trim();
        if (tray && query == "")
        {
            var recent = cfg.RecentSources.Where(s => s.Id != new SourceChoice(Draft.Names, Draft.Review).Id &&
                (s.Review != "" ? WordScheduler.ReviewBook(s.Review, vocab, cfg).Words.Count > 0 : s.Books.Count > 0 && s.Books.All(k => Draft.Sizes.GetValueOrDefault(k) > 0))).Take(5).ToList();
            if (recent.Count > 0) library.Children.Add(Heading("最近播放"));
            foreach (var s in recent)
            {

                string summary = "复习 · " + s.Review;
                if (s.Review == "")
                {
                    var pr = MixProfile.Get(cfg, s.Books);
                    var split = pr.Mode == 2 ? pr.Shares : MixProfile.Divide(s.Books, 1000, k => pr.Mode == 1 ? 1 : Draft.Sizes[k]);
                    summary = string.Join("  +  ", s.Books.Select(k => s.Books.Count == 1 ? k : $"{k} {split[k] / 10d:0.#}%"));
                }
                var b = Btn(Text(summary), () => Select(s.Review == "" ? s.Books : Draft.Names, s.Review));
                b.ToolTip = summary; library.Children.Add(b);
            }
        }
        string[] titles = ["日语单词", "日语语法", "日语基础变形", "英语词库", "自定义词库"];
        foreach (var group in Draft.Books.Where(b => b.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).GroupBy(b => b.Custom ? 4 : Category(b.Name)).OrderBy(g => g.Key))
        {
            var title = titles[group.Key]; var keys = group.Select(b => b.Name).ToList();
            bool hide = collapsed.Contains(title) && query == "";
            var header = new DockPanel();
            TopRow(header, Chip("清空", () => Select(Draft.Names.Except(keys))), Dock.Right);
            TopRow(header, Chip("全选", () => Select(Draft.Names.Union(keys))), Dock.Right);
            header.Children.Add(Btn(Text((hide ? "▸  " : "▾  ") + title, "#0369A1"), () => { if (!collapsed.Add(title)) collapsed.Remove(title); Books(); }));
            Line(library); library.Children.Add(header);
            if (hide) continue;
            foreach (var book in group.OrderBy(b => group.Key < 2 ? -b.Name[6] : 0))
            {
                var k = book.Name; var stats = scheduler.Stats(k);
                int total = book.Words.Count;
                int done = book.Words.Count(w => cfg.LearnedWords.Contains(w.StudyKey) || stats.Seen(w.Key, Order));
                bool picked = Draft.Review == "" && Draft.Names.Contains(k);
                var row = new DockPanel();
                var only = Chip("仅此", () => Select([k])); only.Opacity = 0;
                row.MouseEnter += (_, _) => only.Opacity = 1; row.MouseLeave += (_, _) => only.Opacity = 0;
                only.IsKeyboardFocusedChanged += (_, _) => only.Opacity = only.IsKeyboardFocused || row.IsMouseOver ? 1 : 0;
                TopRow(row, only, Dock.Right);
                var lines = new StackPanel();
                var info = new DockPanel();
                TopRow(info, Text($"{done}/{total}", "#64748B", 11), Dock.Right);
                info.Children.Add(Text((picked ? "☑  " : "☐  ") + k, picked ? "#0369A1" : "#334155"));
                lines.Children.Add(info);
                var track = new Grid { Height = 3, Margin = new Thickness(19, 5, 0, 1), Background = Palette.Brush("#E2E8F0") };
                track.ColumnDefinitions.Add(new() { Width = new GridLength(done, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new() { Width = new GridLength(Math.Max(0, total - done), GridUnitType.Star) });
                track.Children.Add(new Border { Background = Palette.Brush("#2584E8"), CornerRadius = new CornerRadius(2) });
                lines.Children.Add(track);
                var btn = Btn(lines, () => Select(picked ? Draft.Names.Except([k]) : Draft.Review != "" ? [k] : Draft.Names.Append(k)));
                btn.ToolTip = $"{k} · 本轮已播和已学去重 {done} / {total}";
                row.Children.Add(btn); row.IsEnabled = total > 0; library.Children.Add(row);
            }
        }
        if (library.Children.Count == 0) library.Children.Add(Heading("没有匹配的词库"));
    }

    Action? flushInput;
    void Mix()
    {
        var profile = Draft.Profile;
        var modes = Row();
        string[] names = ["按词条数", "均分", "自定义"];
        foreach (int i in Enumerable.Range(0, 3)) modes.Children.Add(Chip("  " + names[i] + "  ", () => { Draft.SetMode(i); OpenPage(page); if (tray) Menu(); }, profile.Mode == i));
        body.Children.Add(modes); Line(body);
        bool manual = profile.Mode == 2;
        var fields = new Dictionary<string, (Slider slider, TextBox input)>();
        var values = Draft.Percentages();
        bool updating = false;
        void Sync()
        {
            updating = true;
            foreach (var (key, pair) in fields)
            {
                pair.slider.Value = values[key];
                pair.input.Text = (values[key] / 10d).ToString("0.#");
            }
            updating = false;
            notice.Text = $"{Draft.Names.Count} 本   ·   合计 {values.Values.Sum() / 10d:0.#}%";
            if (tray) Menu();
        }
        foreach (var key in Draft.Names)
        {
            bool locked = profile.Locked.Contains(key);
            var header = new DockPanel();
            if (manual)
            {
                var toggle = Chip(locked ? "解锁" : "锁定", () =>
                {
                    if (!locked && profile.Locked.Count >= Draft.Names.Count - 1) { notice.Text = "至少保留一个未锁定项"; return; }
                    if (!profile.Locked.Remove(key)) profile.Locked.Add(key); OpenPage(page);
                }, locked);
                TopRow(header, toggle, Dock.Right);
            }
            TopRow(header, Text(" %   "), Dock.Right);
            var input = new TextBox { Width = 66, Padding = new Thickness(5, 3, 5, 3), IsReadOnly = !manual || locked, VerticalContentAlignment = VerticalAlignment.Center };
            TopRow(header, input, Dock.Right);
            var label = Text(key); label.ToolTip = key; label.Margin = new Thickness(9, 0, 5, 0);
            header.Children.Add(label); body.Children.Add(header);
            var slider = new Slider { Minimum = 1, Maximum = 1000, IsEnabled = manual && !locked, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(10, 4, 10, 12) };
            fields[key] = (slider, input); body.Children.Add(slider);
            void Set(int value)
            {
                if (updating || !manual || locked) return;
                bool ok = profile.Set(key, value); Sync();
                if (!ok) notice.Text = "请先解锁其他词库";
                else if (value != values[key]) notice.Text = "已按可分配比例调整";
            }
            slider.ValueChanged += (_, _) => Set((int)slider.Value);
            void Parse()
            {
                if (decimal.TryParse(input.Text, out var n) && n > 0 && n <= 100) Set((int)Math.Round(n * 10));
                else { Sync(); notice.Text = "请输入 0.1 至 100"; }
            }
            void Flush() { if (!updating && input.Text != (values[key] / 10d).ToString("0.#")) Parse(); }
            input.GotKeyboardFocus += (_, _) => flushInput = Flush;
            input.LostKeyboardFocus += (_, _) => { Flush(); flushInput = null; };
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Parse(); e.Handled = true; } };
        }
        Sync();
        if (tray && compact) body.Children.Add(Chip("继续选择词库", () => OpenPage("切换词库")));
        if (Draft.Names.Count == 1) body.Children.Add(Heading("再选一本即可混播"));
    }
}
