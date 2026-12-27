using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using VocabHuggingMe.Services;
using Wpf.Ui.Appearance;
using Screen = System.Windows.Forms.Screen;

namespace VocabHuggingMe.Windows;

static class Palette
{
    static readonly Dictionary<string, string> darkMap = new()
    {
        ["#FFFFFF"] = "#24272C",
        ["#F8FAFC"] = "#191B20",
        ["#F1F5F9"] = "#343942",
        ["#E2E8F0"] = "#3C414A",
        ["#CBD5E1"] = "#515969",
        ["#64748B"] = "#AFBAC9",
        ["#475569"] = "#CDD5E0",
        ["#334155"] = "#D7DFE8",
        ["#0F172A"] = "#F5F7FC",
        ["#1E293B"] = "#F1F5FA",
        ["#0369A1"] = "#82CEFF",
        ["#047857"] = "#74E1BE",
        ["#15803D"] = "#74E1BE",
        ["#6D28D9"] = "#CCAEFF",
        ["#DCFCE7"] = "#183B33",
        ["#E0F2FE"] = "#15354B",
        ["#EDE9FE"] = "#362957"
    };
    public static bool Dark { get; private set; }
    public static SolidColorBrush Brush(string hex) => new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Dark ? darkMap.GetValueOrDefault(hex, hex) : hex));
    public static void Apply(int mode)
    {
        bool previous = Dark;
        Dark = mode == 2 || mode == 0 && Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        // The overlay starts first and is WPF's MainWindow. ApplicationThemeManager.Apply
        // would overwrite its transparent background with the opaque application brush.
        if (previous == Dark && System.Windows.Application.Current.Resources.Contains("InkFFFFFF")) return;
        var resources = System.Windows.Application.Current.Resources;
        var dictionaries = resources.MergedDictionaries;
        var theme = Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        for (int i = 0; i < dictionaries.Count; i++)
        {
            if (dictionaries[i] is not Wpf.Ui.Markup.ThemesDictionary) continue;
            dictionaries[i] = new Wpf.Ui.Markup.ThemesDictionary { Theme = theme };
            break;
        }
        foreach (var key in darkMap.Keys) resources["Ink" + key[1..]] = Brush(key);
    }
    public static void Caption(Window w)
    {
        int dark = Dark ? 1 : 0;
        Win32Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref dark, 4);
    }
}

static class Placement
{
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out Rect r);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int X, Y, R, B; }
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, int flags);
    public static int[] Read(nint h) => GetWindowRect(h, out var r) ? [r.X, r.Y, r.R - r.X, r.B - r.Y] : [];
    public static void Place(nint h, System.Drawing.Rectangle area, int x, int y, int width, int height)
    {
        var w = Math.Min(width, area.Width); var t = Math.Min(height, area.Height);
        SetWindowPos(h, 0, Math.Clamp(x, area.Left, area.Right - w), Math.Clamp(y, area.Top, area.Bottom - t), w, t, 0x14);
    }
}
public partial class SettingsWindow
{
    public Action? SaveLayout;
    public long LastInactive;
    public void SyncFromTray()
    {
        _initializing = true;
        foreach (ComboBoxItem item in OrderCombo.Items) if (item.Tag?.ToString() == _config.Order.ToString()) OrderCombo.SelectedItem = item;
        IntervalBox.Text = _config.IntervalSeconds.ToString();
        LoopCheck.IsChecked = _config.Loop; SkipLearnedCheck.IsChecked = _config.SkipLearned;
        MaskChoice.SelectedIndex = _config.MaskMode; ClozeCheck.IsChecked = _config.Cloze;
        ContentLevel.SelectedIndex = _config.HeadOnly ? 0 : _config.ShowPhrases ? 2 : 1;
        _initializing = false;
        UpdatePractice(); UpdateNowPlayingLabel(); RefreshRecords(); RefreshCounts();
    }
    void SetupLayout()
    {
        ThemeChoice.SelectedIndex = _config.ThemeChoice;
        Palette.Apply(_config.ThemeChoice);
        ThemeChoice.SelectionChanged += (_, _) =>
        {
            _config.ThemeChoice = ThemeChoice.SelectedIndex;
            Palette.Apply(_config.ThemeChoice); Palette.Caption(this); RefreshRecords(); SaveLayout?.Invoke();
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.InvokeAsync(EnsureVisible);
        MainTabs.SelectedIndex = Math.Clamp(_config.LastTab, 0, 4);
        Deactivated += (_, _) => LastInactive = Environment.TickCount64;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += (_, _) => { timer.Stop(); CaptureLayout(); };
        void Changed() { if (IsLoaded && IsVisible) { timer.Stop(); timer.Start(); } }
        LocationChanged += (_, _) => Changed(); SizeChanged += (_, _) => Changed();
        IsVisibleChanged += (_, _) => { if (!IsVisible) CaptureLayout(); else EnsureVisible(); };
        Loaded += (_, _) =>
        {
            Palette.Caption(this);
            if (_config.WindowPixels is [var x, var y, var w, var t] && w > 0 && t > 0)
            {
                var area = (Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _config.DisplayName) ?? Screen.PrimaryScreen!).WorkingArea;
                Placement.Place(new WindowInteropHelper(this).Handle, area, x, y, w, t);
            }
            EnsureVisible();
        };
    }
    void EnsureVisible()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || WindowState != WindowState.Normal) return;
        var a = Screen.FromHandle(h).WorkingArea;
        var scale = VisualTreeHelper.GetDpi(this);
        MinWidth = Math.Min(780, a.Width / scale.DpiScaleX);
        MinHeight = Math.Min(520, a.Height / scale.DpiScaleY);
        if (Placement.Read(h) is [var x, var y, var w, var t]) Placement.Place(h, a, x, y, w, t);
    }
    public void CaptureLayout()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || WindowState != WindowState.Normal) return;
        _config.WindowPixels = Placement.Read(h);
        _config.DisplayName = Screen.FromHandle(h).DeviceName;
        SaveLayout?.Invoke();
    }
}
