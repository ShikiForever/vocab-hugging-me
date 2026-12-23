using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Threading;
using VocabHuggingMe.Services;
using VocabHuggingMe.Windows;

namespace VocabHuggingMe;

public partial class App : System.Windows.Application
{
    private SettingsService _settings = null!;
    private VocabService _vocab = null!;
    private WordScheduler _scheduler = null!;
    private OverlayWindow _overlay = null!;
    private AcrylicOverlayWindow _acrylic = null!;
    private HandlesWindow _handles = null!;
    private SettingsWindow? _settingsWindow;
    private NotifyIcon? _tray;

    private DispatcherTimer _playTimer = null!;
    private DispatcherTimer _hoverTimer = null!;
    private bool _hovered;
    private bool _advanceOnLeave;
    private int _topmostCounter;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _settings = new SettingsService();
        _vocab = new VocabService();
        _vocab.LoadAll();
        _scheduler = new WordScheduler();

        var cfg = _settings.Config;
        if (string.IsNullOrWhiteSpace(cfg.SelectedBook) || _vocab.Books.All(b => b.Name != cfg.SelectedBook))
        {
            cfg.SelectedBook = _vocab.Books[0].Name;
        }

        _overlay = new OverlayWindow(cfg);
        var wa = SystemParameters.WorkArea;
        _overlay.Width = Math.Clamp(cfg.OverlayWidth, 280, wa.Width);
        _overlay.Height = Math.Clamp(cfg.OverlayHeight, 120, wa.Height);
        _overlay.Left = double.IsNaN(cfg.OverlayX) ? (wa.Right - _overlay.Width - 36) : cfg.OverlayX;
        _overlay.Top = double.IsNaN(cfg.OverlayY) ? (wa.Top + 60) : cfg.OverlayY;
        _overlay.Show();

        _acrylic = new AcrylicOverlayWindow(cfg);
        _handles = new HandlesWindow(_overlay, cfg, () => _settings.Save(), SyncAcrylicBounds)
        {
            Owner = _overlay
        };
        _handles.BackRequested += StepBack;
        _handles.ForwardRequested += StepNext;
        _handles.StarRequested += () => ToggleStarFolder("默认收藏");
        _handles.StarFolderRequested += ToggleStarFolder;
        _handles.CreateFolderRequested += CreateAndStarFolder;
        _handles.DoneRequested += ToggleDone;
        _handles.SetFolderProvider(
            () => _settings.Config.Folders,
            f => _scheduler.Current is not null && _settings.Config.IsInFolder(_scheduler.Current.Word, f));
        _handles.Show();
        _handles.SyncBounds();
        ApplyAcrylicVisibility();

        _playTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(2, cfg.IntervalSeconds)) };
        _playTimer.Tick += (_, _) =>
        {
            if (!_hovered || !cfg.PauseOnHover) StepNext();
        };

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _hoverTimer.Tick += (_, _) => PollHover();
        _hoverTimer.Start();

        SetupTray();
        ReloadCurrentBook();
        _playTimer.Start();
    }

    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开设置", null, (_, _) => ShowSettings());
        menu.Items.Add("下一个单词", null, (_, _) => StepNext());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出程序", null, (_, _) => ShutdownCleanly());

        var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        System.Drawing.Icon trayIcon = System.IO.File.Exists(iconPath)
            ? new System.Drawing.Icon(iconPath)
            : SystemIcons.Application;

        _tray = new NotifyIcon
        {
            Text = "Vocab Hugging Me (WPF)",
            Icon = trayIcon,
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => ShowSettings();
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(
                _settings.Config,
                _vocab,
                OnAppearanceChanged,
                ReloadCurrentBook,
                PreviewWord,
                StepNext,
                ShutdownCleanly);
        }
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void SyncAcrylicBounds()
    {
        if (_acrylic is null || _overlay is null) return;
        double inset = _overlay.TopInset;
        _acrylic.Left = _overlay.Left;
        _acrylic.Top = _overlay.Top + inset;
        _acrylic.Width = Math.Max(100, _overlay.Width);
        _acrylic.Height = Math.Max(60, _overlay.Height - inset);
    }

    private void ApplyAcrylicVisibility()
    {
        if (_settings.Config.Style == Models.OverlayVisualStyle.Win11Acrylic)
        {
            SyncAcrylicBounds();
            _acrylic.ApplyTint();
            _acrylic.ApplyClickThrough(_settings.Config.ClickThrough);
            if (!_acrylic.IsVisible) _acrylic.Show();
            // Keep overlay snow & handles ABOVE the hardware Acrylic window.
            _overlay.Topmost = false;
            _overlay.Topmost = true;
            _handles.Topmost = false;
            _handles.Topmost = true;
        }
        else if (_acrylic.IsVisible)
        {
            _acrylic.Hide();
        }
    }

    private void OnAppearanceChanged()
    {
        var cfg = _settings.Config;
        _playTimer.Interval = TimeSpan.FromSeconds(Math.Max(2, cfg.IntervalSeconds));
        _overlay.ApplyClickThrough(cfg.ClickThrough);
        _overlay.ApplyStyle();
        _handles.SyncBounds();
        ApplyAcrylicVisibility();
        if (_scheduler.Current is not null)
        {
            _overlay.RenderWord(_scheduler.Current);
            _acrylic.RenderWord(_scheduler.Current);
        }
        _settings.Save();
    }

    private void PreviewWord(Models.WordEntry entry)
    {
        _overlay.RenderWord(entry);
        _acrylic.RenderWord(entry);
        SyncButtonStates();
    }

    private void ReloadCurrentBook()
    {
        var cfg = _settings.Config;
        List<Models.WordEntry> pool;

        if (!string.IsNullOrWhiteSpace(cfg.ReviewTarget))
        {
            var allByWord = _vocab.Books.SelectMany(b => b.Words)
                .GroupBy(w => w.Word)
                .ToDictionary(g => g.Key, g => g.First());
            IEnumerable<string> keys = cfg.ReviewTarget switch
            {
                SettingsWindow.LearnedFolder => cfg.LearnedWords,
                SettingsWindow.AllStarsFolder => cfg.StarredWords.Union(cfg.FolderMarks.Keys),
                _ => cfg.FolderMarks.Where(kv => kv.Value.Contains(cfg.ReviewTarget)).Select(kv => kv.Key)
            };
            pool = keys.Where(k => allByWord.ContainsKey(k))
                .Where(k => cfg.ReviewTarget == SettingsWindow.LearnedFolder || cfg.IncludeLearnedInReview || !cfg.LearnedWords.Contains(k))
                .Select(k => allByWord[k])
                .ToList();
        }
        else if (cfg.SelectedBooks.Count > 1)
        {
            pool = _vocab.Books.Where(b => cfg.SelectedBooks.Contains(b.Name))
                .SelectMany(b => b.Words)
                .GroupBy(w => w.Word)
                .Select(g => g.First())
                .ToList();
        }
        else
        {
            var target = cfg.SelectedBooks.FirstOrDefault() ?? cfg.SelectedBook;
            var book = _vocab.Books.FirstOrDefault(b => b.Name == target) ?? _vocab.Books[0];
            pool = book.Words;
        }

        _scheduler.SetPool(pool, cfg.Order, string.IsNullOrWhiteSpace(cfg.ReviewTarget) && cfg.SkipLearned, cfg.LearnedWords);
        StepNext();
        _settings.Save();
    }

    private void StepNext()
    {
        _advanceOnLeave = false;
        var next = _scheduler.Next(_settings.Config.Order);
        if (next is null) return;
        _overlay.RenderWord(next);
        _acrylic.RenderWord(next);
        SyncButtonStates();
        RestartPlayTimer();
    }

    private void StepBack()
    {
        _advanceOnLeave = false;
        var prev = _scheduler.Previous();
        if (prev is null) return;
        _overlay.RenderWord(prev);
        _acrylic.RenderWord(prev);
        SyncButtonStates();
        RestartPlayTimer();
    }

    private void ToggleStarFolder(string folder)
    {
        var cur = _scheduler.Current;
        if (cur is null) return;
        bool had = _settings.Config.IsInFolder(cur.Word, folder);
        _settings.Config.ToggleFolder(cur.Word, folder);
        _settings.Save();
        SyncButtonStates();
        _settingsWindow?.RefreshMarksView();
        _handles.ShowToast(had ? "已移出" : $"已收藏({folder})", () =>
        {
            _settings.Config.ToggleFolder(cur.Word, folder);
            _settings.Save();
            SyncButtonStates();
            _settingsWindow?.RefreshMarksView();
        });
    }

    private void CreateAndStarFolder(string name)
    {
        var cfg = _settings.Config;
        if (!cfg.Folders.Contains(name)) cfg.Folders.Add(name);
        ToggleStarFolder(name);
    }

    private void ToggleDone()
    {
        var cur = _scheduler.Current;
        if (cur is null) return;
        var learned = _settings.Config.LearnedWords;
        bool was = learned.Contains(cur.Word);
        if (was) learned.Remove(cur.Word);
        else learned.Add(cur.Word);
        _settings.Save();
        SyncButtonStates();
        _advanceOnLeave = !was;
        _handles.ShowToast(was ? "已恢复" : "已学", () =>
        {
            _advanceOnLeave = false;
            if (was) learned.Add(cur.Word);
            else learned.Remove(cur.Word);
            _settings.Save();
            SyncButtonStates();
        });
        if (!_settings.Config.PauseOnHover && _advanceOnLeave) StepNext();
    }

    private void SyncButtonStates()
    {
        var cur = _scheduler.Current;
        bool starred = cur is not null && _settings.Config.IsStarred(cur.Word);
        bool learned = cur is not null && _settings.Config.LearnedWords.Contains(cur.Word);
        _handles.UpdateButtonStates(_scheduler.CanGoBack, starred, learned);
    }

    private void RestartPlayTimer()
    {
        _playTimer.Stop();
        if (!_hovered || !_settings.Config.PauseOnHover) _playTimer.Start();
    }

    private void PollHover()
    {
        if (++_topmostCounter >= 20)
        {
            _topmostCounter = 0;
            if (_overlay.IsVisible)
            {
                if (_settings.Config.Style == Models.OverlayVisualStyle.Win11Acrylic && _acrylic.IsVisible)
                    Win32Native.EnsureTopmost(new System.Windows.Interop.WindowInteropHelper(_acrylic).Handle);
                Win32Native.EnsureTopmost(new System.Windows.Interop.WindowInteropHelper(_overlay).Handle);
                Win32Native.EnsureTopmost(new System.Windows.Interop.WindowInteropHelper(_handles).Handle);
            }
        }
        if (!Win32Native.GetCursorPos(out var pt)) return;
        var source = PresentationSource.FromVisual(_overlay);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        double lx = pt.X / dpiX;
        double ly = pt.Y / dpiY;

        bool hit = _handles.IsMenuOpen ||
                   (_overlay.IsVisible &&
                    lx >= _overlay.Left && lx <= _overlay.Left + _overlay.Width &&
                    ly >= _overlay.Top && ly <= _overlay.Top + _overlay.Height);

        if (hit != _hovered)
        {
            _hovered = hit;
            _handles.SetToolbarVisible(hit);
            if (hit && _settings.Config.PauseOnHover)
            {
                _playTimer.Stop();
            }
            else if (!hit)
            {
                if (_advanceOnLeave) StepNext();
                else RestartPlayTimer();
            }
        }
    }

    private void ShutdownCleanly()
    {
        _hoverTimer.Stop();
        _playTimer.Stop();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _settings.Save();
        Shutdown();
    }
}
