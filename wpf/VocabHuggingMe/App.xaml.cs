using System.Drawing;
using System.Threading;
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
    private HandlesWindow _handles = null!;
    private SettingsWindow? _settingsWindow;
    private NotifyIcon? _tray;
    private Mutex? _instanceMutex;
    private bool _ownsMutex;

    private DispatcherTimer _playTimer = null!;
    private DispatcherTimer _hoverTimer = null!;
    private Models.WordEntry? _preview;
    private Models.WordEntry? Displayed => _preview ?? _scheduler.Current;
    private bool _hovered;
    private bool _advanceOnLeave;
    private int _topmostCounter;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceMutex = new Mutex(initiallyOwned: true, @"Local\VocabHuggingMe_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }
        _ownsMutex = true;

        base.OnStartup(e);

        _settings = new SettingsService();
        if (_settings.Config.StartWithWindows)
        {
            StartupService.SetEnabled(true);
        }
        else
        {
            StartupService.SyncExecutablePathIfEnabled();
        }
        _db = new LocalStore(_settings.DataDirectory);
        _vocab = new VocabService { Personal = new Library(_db, _settings.Config) };
        _vocab.LoadAll();
        _scheduler = new WordScheduler(_db, _settings.Config);
        _knownLearned = new(_settings.Config.LearnedWords);
        _skip = _settings.Config.SkipLearned; _loop = _settings.Config.Loop;

        var cfg = _settings.Config;
        if (string.IsNullOrWhiteSpace(cfg.SelectedBook) || _vocab.Books.All(b => b.Name != cfg.SelectedBook))
        {
            cfg.SelectedBook = _vocab.Books[0].Name;
        }

        if (e.Args.Contains("--neco")) { cfg.NecoEnabled = true; cfg.CompanionEnabled = false; }
        _overlay = new OverlayWindow(cfg);
        var wa = SystemParameters.WorkArea;
        _overlay.Width = Math.Clamp(cfg.OverlayWidth, 280, wa.Width);
        _overlay.Height = Math.Clamp(cfg.OverlayHeight, 120, wa.Height);
        _overlay.Left = double.IsNaN(cfg.OverlayX) ? (wa.Right - _overlay.Width - 36) : cfg.OverlayX;
        _overlay.Top = double.IsNaN(cfg.OverlayY) ? (wa.Top + 60) : cfg.OverlayY;
        cfg.OverlayX = _overlay.Left; cfg.OverlayY = _overlay.Top;
        if (cfg.NecoEnabled) _overlay.ApplyStyle();
        _overlay.Show();

        _handles = new HandlesWindow(_overlay, cfg, () => _settings.Save())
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
            f => Displayed is not null && _settings.Config.IsInFolder(Displayed.StudyKey, f));
        _handles.Show();
        _handles.SyncBounds();

        _playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _playTimer.Tick += (_, _) => TickPlayback();
        Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _hoverTimer.Tick += (_, _) => PollHover();
        _hoverTimer.Start();

        SetupTray();
        ReloadCurrentBook();
        UpdateTrayStatus();
        _playTimer.Start();
        if (e.Args.Contains("--main")) ShowSettings();
        if (e.Args.Contains("--records"))
        {
            ShowSettings();
            _settingsWindow!.OpenRecords();
        }
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(
                _settings.Config,
                _vocab,
                _scheduler,
                OnAppearanceChanged,
                SelectPlaylist,
                PreviewWord,
                StepNext,
                ShutdownCleanly);
            _settingsWindow.SaveLayout = _settings.Save;
        }
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnAppearanceChanged()
    {
        var cfg = _settings.Config;
        if (cfg.LearnedWords.Any(k=>!_knownLearned.Contains(k))) _overlay.MarkLearnedAnimation();
        bool learnedChanged = !_knownLearned.SetEquals(cfg.LearnedWords);
        SyncLearning();
        if (cfg.ReviewTarget.Length > 0 || _scheduler.Sources.Any(b => b.Name.StartsWith(WordScheduler.Review))) RefreshReview();
        else if (learnedChanged || _skip != cfg.SkipLearned || _loop != cfg.Loop) _scheduler.Refresh();
        _skip = cfg.SkipLearned; _loop = cfg.Loop;
        if (cfg.MaskMode != 2) _maskMode = cfg.MaskMode;
        if (cfg.Cloze && _hovered) _revealed = true;
        _overlay.ApplyClickThrough(cfg.ClickThrough);
        _overlay.ApplyStyle();
        _handles.SyncBounds();
        Draw();
        UpdateClock();
        _settings.Save();
    }

    private void PreviewWord(Models.WordEntry entry)
    {
        _preview = entry;
        RestartPlayTimer();
    }

    private LocalStore _db = null!;
    private HashSet<string> _knownLearned = [];
    private bool _skip, _loop;
    private void RefreshReview()
    {
        var cfg = _settings.Config;
        if (cfg.ReviewTarget.Length == 0)
        {
            if (_scheduler.Sources.Any(b => b.Name.StartsWith(WordScheduler.Review))) ReloadCurrentBook();
            else _scheduler.Refresh();
            return;
        }
        var review = WordScheduler.ReviewBook(cfg.ReviewTarget, _vocab, cfg);
        if (_scheduler.Sources.Count == 1 && _scheduler.Sources[0].Name == review.Name)
        {
            _scheduler.Sources[0] = review;
            _scheduler.Refresh();
        }
        else ReloadCurrentBook();
    }
    private bool _hidden, _locked, _asleep, _revealed;
    private readonly System.Diagnostics.Stopwatch _elapsed = new();
    private int _maskMode;
    private bool Suspended => _hidden || (_settings.Config.AutoPause && (_locked || _asleep));
    private bool Paused => Suspended || _quick != null || (_hovered && (_settings.Config.PauseOnHover || _settings.Config.Cloze));
    private void SessionChanged(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _locked = true;
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) _locked = false;
            UpdateClock();
        });
    }
    private void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) _asleep = true;
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) _asleep = false;
            UpdateClock();
        });
    }
    private void SyncLearning()
    {
        var learned = _settings.Config.LearnedWords;
        _scheduler.Unlearn(_vocab.Books, _knownLearned.Except(learned).ToHashSet());
        _knownLearned = new(learned);
        SyncButtonStates();
    }
    private void SelectPlaylist()
    {
        ReloadCurrentBook();
    }
    private void ReloadCurrentBook()
    {
        var cfg = _settings.Config;
        List<Models.VocabBook> books;
        if (cfg.ReviewTarget.Length > 0) books = [WordScheduler.ReviewBook(cfg.ReviewTarget, _vocab, cfg)];
        else
        {
            books = _vocab.Books.Where(b => cfg.SelectedBooks.Contains(b.Name)).ToList();
            if (books.Count == 0) books = [_vocab.Books.FirstOrDefault(b => b.Name == cfg.SelectedBook) ?? _vocab.Books[0]];
        }
        _preview = null;
        if (cfg.ReviewTarget == "") cfg.SelectedBooks = books.Select(b => b.Name).ToList();
        Models.SourceChoice.Remember(cfg);
        _scheduler.SetBooks(books);
        if (_scheduler.Current != null) RestartPlayTimer();
        else if (!Suspended) Advance(false);
        else _overlay.RenderWord(new() { Word = "暂停播放" });
        _settings.Save();
    }
    private void TickPlayback()
    {
        if (Paused || _scheduler.Finished) return;
        var cfg = _settings.Config;
        double portion = _elapsed.Elapsed.TotalSeconds / Math.Max(2, cfg.IntervalSeconds);
        if (_scheduler.Current == null || portion >= 1) Advance(false);
        else if (cfg.Cloze && !_revealed && portion >= cfg.Reveal / 100d) { _revealed = true; Draw(); }
    }
    private void Draw()
    {
        if (Displayed is not { } word) return;
        var cfg = _settings.Config;
        _overlay.RenderWord(_preview == null && cfg.Cloze && !_revealed ? Practice.Mask(word, _maskMode) : word);
    }
    private void StepNext() => Advance(true);
    private void Advance(bool manual)
    {
        if (Suspended) return;
        _advanceOnLeave = false;
        var next = _scheduler.Next(manual);
        _preview = null;
        if (next == null)
        {
            _revealed = true;
            if (_scheduler.Current != null) _handles.ShowToast("本轮完成", () => StepNext(), "继续");
            if (_scheduler.Current == null) _overlay.RenderWord(new() { Word = "暂无可播放词条" });
            else Draw();
            UpdateClock(); SyncButtonStates(); return;
        }
        RestartPlayTimer();
        _settingsWindow?.PlaybackUpdated(next);
    }
    private void StepBack()
    {
        if (_scheduler.Previous() == null) return;
        _advanceOnLeave = false; _preview = null;
        RestartPlayTimer();
    }

    private void ToggleStarFolder(string folder)
    {
        var cur = Displayed;
        if (cur is null) return;
        bool had = _settings.Config.IsInFolder(cur.StudyKey, folder);
        _settings.Config.ToggleFolder(cur.StudyKey, folder);
        if (_settings.Config.ReviewTarget.Length > 0) RefreshReview();
        _settings.Save();
        SyncButtonStates();
        _settingsWindow?.RefreshMarksView();
        _handles.ShowToast(had ? "已移出" : $"已收藏({folder})", () =>
        {
            _settings.Config.ToggleFolder(cur.StudyKey, folder);
            if (_settings.Config.ReviewTarget.Length > 0) RefreshReview();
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
        var cur = Displayed;
        if (cur is null) return;
        var learned = _settings.Config.LearnedWords;
        bool was = learned.Contains(cur.StudyKey);
        if (was) learned.Remove(cur.StudyKey);
        else { learned.Add(cur.StudyKey); _overlay.MarkLearnedAnimation(); }
        _settings.Save();
        SyncButtonStates();
        _settingsWindow?.RefreshMarksView();
        _advanceOnLeave = !was;
        SyncLearning();
        RefreshReview();
        _handles.ShowToast(was ? "已恢复" : "已学", () =>
        {
            _advanceOnLeave = false;
            if (was) learned.Add(cur.StudyKey);
            else learned.Remove(cur.StudyKey);
            SyncLearning(); RefreshReview();
            _settingsWindow?.RefreshMarksView();
            _settings.Save();
            SyncButtonStates();
        });
        if (!Paused && _advanceOnLeave) Advance(false);
    }

    private void SyncButtonStates()
    {
        var cur = Displayed;
        bool starred = cur is not null && _settings.Config.IsStarred(cur.StudyKey);
        bool learned = cur is not null && _settings.Config.LearnedWords.Contains(cur.StudyKey);
        _handles.UpdateButtonStates(_scheduler.CanGoBack, starred, learned);
    }

    private void UpdateClock()
    {
        if (Paused || _scheduler.Finished) _elapsed.Stop();
        else _elapsed.Start();
    }
    private void RestartPlayTimer()
    {
        _elapsed.Reset();
        _revealed = _hovered;
        _maskMode = _settings.Config.MaskMode == 2 ? Random.Shared.Next(2) : _settings.Config.MaskMode;
        UpdateClock(); Draw(); SyncButtonStates();
    }

    private void PollHover()
    {
        if (++_topmostCounter >= 20)
        {
            _topmostCounter = 0;
            UpdateTrayStatus();
            if (_overlay.IsVisible)
            {
                Win32Native.EnsureTopmost(new System.Windows.Interop.WindowInteropHelper(_overlay).Handle);
                Win32Native.EnsureTopmost(new System.Windows.Interop.WindowInteropHelper(_handles).Handle);
            }
        }
        if (!Win32Native.GetCursorPos(out var pt)) return;
        _overlay.TrackRim(new System.Windows.Point(pt.X, pt.Y));
        var source = PresentationSource.FromVisual(_overlay);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        double lx = pt.X / dpiX;
        double ly = pt.Y / dpiY;

        bool hit = _handles.IsMenuOpen ||
                   (_overlay.IsVisible &&
                    lx >= _overlay.Left && lx <= _overlay.Left + _overlay.Width &&
                    ly >= _overlay.Top && ly <= _overlay.Top + _overlay.Height &&
                    _overlay.InHoverArea(lx - _overlay.Left, ly - _overlay.Top));
        _overlay.SensePointer(new System.Windows.Point(pt.X,pt.Y),hit);

        if (hit != _hovered)
        {
            _hovered = hit;
            _handles.SetToolbarVisible(hit);
            if (hit && _settings.Config.Cloze) { _revealed = true; Draw(); }
            if (!hit && _advanceOnLeave && !Paused) Advance(false);
            UpdateClock();
        }
    }

    private void ShutdownCleanly()
    {
        _settingsWindow?.CaptureLayout();
        _hoverTimer.Stop();
        _playTimer.Stop();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            foreach (var icon in icons.Values) icon.Dispose();
        }
        _settings.Save();
        ReleaseMutex();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseMutex();
        Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
        _db?.Dispose();
        base.OnExit(e);
    }

    private void ReleaseMutex()
    {
        if (_instanceMutex is null) return;
        try
        {
            if (_ownsMutex)
            {
                _instanceMutex.ReleaseMutex();
                _ownsMutex = false;
            }
        }
        catch (ApplicationException)
        {
        }
        _instanceMutex.Dispose();
        _instanceMutex = null;
    }
}
