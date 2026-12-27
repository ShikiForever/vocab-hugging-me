using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using VocabHuggingMe.Models;
using VocabHuggingMe.Windows;

namespace VocabHuggingMe;

public partial class App
{
    QuickPanel? _quick;
    readonly Dictionary<int, Icon> icons = [];
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    Icon StatusIcon(int kind)
    {
        if (icons.TryGetValue(kind, out var icon)) return icon;
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.DrawIcon(icons[0], new Rectangle(0, 0, 32, 32));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.White, 14, 14, 18, 18);
            g.FillEllipse(kind == 1 ? Brushes.SlateGray : Brushes.SeaGreen, 15, 15, 16, 16);
            if (kind == 2) { using Pen pen = new(Color.White, 2); g.DrawLines(pen, new PointF[] { new(18, 23), new(22, 27), new(28, 19) }); }
        }
        var h = bmp.GetHicon();
        try { return icons[kind] = (Icon)Icon.FromHandle(h).Clone(); }
        finally { DestroyIcon(h); }
    }
    string Status => _hidden ? "已隐藏" : _scheduler.Finished ? "本轮完成" : Suspended ? "已暂停" : "播放中";
    void UpdateTrayStatus()
    {
        if (_tray == null) return;
        var c = _settings.Config;
        var source = c.ReviewTarget != "" ? "复习 · " + c.ReviewTarget : string.Join(" + ", c.SelectedBooks);
        if (source.Length > 65) source = source[..62] + "…";
        _tray.Text = $"Vocab Hugging Me\n{Status} · {QuickPanel.OrderText(c.Order)}\n{source}\n今日播放 {_scheduler.Records.Sum(k => (long)k.Value.Today)} 次";
        _tray.Icon = StatusIcon(_hidden ? 1 : _scheduler.Finished ? 2 : 0);
    }
    void SetupTray()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        icons[0] = System.IO.File.Exists(path) ? new Icon(path) : (Icon)SystemIcons.Application.Clone();
        _tray = new NotifyIcon { Text = "Vocab Hugging Me", Icon = icons[0], Visible = true };
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (_settings.Config.ThemeChoice != 0) return;
            Palette.Apply(0);
            if (_settingsWindow != null) { Palette.Caption(_settingsWindow); _settingsWindow.SyncFromTray(); }
        });
        long lastClick = 0;
        _tray.MouseClick += (_, e) =>
        {
            if (_quick != null) return;
            if (_settingsWindow?.OwnedWindows.OfType<Window>().Any(w => w.IsVisible) == true) { _settingsWindow.OwnedWindows.OfType<Window>().LastOrDefault()?.Activate(); return; }
            if (e.Button == MouseButtons.Left)
            {
                var now = Environment.TickCount64;
                if (now - lastClick < SystemInformation.DoubleClickTime) return;
                lastClick = now;
                if (_settingsWindow is { IsVisible: true, WindowState: not WindowState.Minimized } w && (w.IsActive || now - w.LastInactive < 180)) w.Hide();
                else ShowSettings();
            }
            if (e.Button == MouseButtons.Right)
            {
                var panel = new QuickPanel(_settings.Config, _vocab, _scheduler, true, Status);
                _quick = panel; UpdateClock();
                panel.Accept = () => ApplyPanel(panel);
                panel.Closed += (_, _) => { _quick = null; UpdateClock(); if (panel.Command != "exit") UpdateTrayStatus(); };
                panel.Show();
                SetForegroundWindow(new WindowInteropHelper(panel).Handle);
            }
        };
    }
    void ApplyPanel(QuickPanel p)
    {
        var c = _settings.Config;
        var old = SourceChoice.Current(c);
        bool reload = c.Order != p.Order;
        bool redraw = c.Loop != p.Loop || c.SkipLearned != p.Skip || c.Cloze != p.Cloze ||
            c.MaskMode != p.Mask || c.IntervalSeconds != p.Interval || c.HeadOnly != (p.Level == 0) ||
            c.ShowPhrases != (p.Level == 2);
        c.Order = p.Order; c.Loop = p.Loop; c.SkipLearned = p.Skip;
        c.Cloze = p.Cloze; c.MaskMode = p.Mask; c.IntervalSeconds = p.Interval;
        c.HeadOnly = p.Level == 0; c.ShowPhrases = p.Level == 2;
        p.Draft.Commit();
        if (reload || old.Id != SourceChoice.Current(c).Id) SelectPlaylist();
        if (redraw) OnAppearanceChanged(); else _settings.Save();
        _settingsWindow?.SyncFromTray();
        switch (p.Command)
        {
            case "visibility":
                _hidden = !_hidden;
                if (_hidden) { _handles.Hide(); _overlay.Hide(); _hovered = false; _handles.SetToolbarVisible(false); }
                else
                {
                    _overlay.Show(); _handles.Show(); _handles.SyncBounds();
                    if (_scheduler.Current == null && !_scheduler.Finished) Advance(false);
                }
                break;
            case "main": ShowSettings(); break;
            case "records": ShowSettings(); _settingsWindow!.OpenRecords(); break;
            case "exit": Dispatcher.InvokeAsync(ShutdownCleanly); break;
        }
    }
}
