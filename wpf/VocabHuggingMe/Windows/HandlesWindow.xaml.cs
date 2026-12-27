using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace VocabHuggingMe.Windows;

public partial class HandlesWindow : Window
{
    private readonly OverlayWindow _overlay;
    private readonly AppConfig _config;
    private readonly Action _onSave;
    private readonly Action? _onBoundsChanged;
    private readonly DispatcherTimer _toastTimer;

    private bool _draggingMove;
    private Point _dragStartScreen;
    private double _dragStartLeft, _dragStartTop;

    private bool _draggingResize;
    private Point _resizeStartScreen;
    private double _resizeStartW, _resizeStartH;

    private Action? _undoAction;

    public event Action? BackRequested;
    public event Action? ForwardRequested;
    public event Action? StarRequested;
    public event Action? DoneRequested;
    public event Action<string>? StarFolderRequested;
    public event Action<string>? CreateFolderRequested;
    private Func<List<string>>? _getFolders;
    private Func<string, bool>? _isInFolder;
    private bool _menuOpen;

    public bool IsMenuOpen => _menuOpen;

    public void SetFolderProvider(Func<List<string>> getFolders, Func<string, bool> isInFolder)
    {
        _getFolders = getFolders;
        _isInFolder = isInFolder;
    }

    public HandlesWindow(OverlayWindow overlay, AppConfig config, Action onSave, Action? onBoundsChanged = null)
    {
        _overlay = overlay;
        _config = config;
        _onSave = onSave;
        _onBoundsChanged = onBoundsChanged;
        InitializeComponent();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _toastTimer.Tick += (_, _) => HideToast();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.HideFromTaskbar(hwnd, noActivate: true);
        };
    }

    public void SyncBounds()
    {
        Left = _overlay.Left;
        Top = _overlay.Top;
        Width = _overlay.Width;
        Height = _overlay.Height;
        double topInset = _overlay.TopInset;
        RightColumn.Margin = new Thickness(0, topInset + 6, 22, 0);
        ToastPill.Margin = new Thickness(0, topInset + 40, 60, 0);
        ResizeHandle.Margin = new Thickness(0, 0, 14, 16);
        _onBoundsChanged?.Invoke();
    }

    public void SetToolbarVisible(bool visible)
    {
        ToolbarPill.Visibility = visible && _config.ShowToolbarOnHover ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) HideToast();
    }

    public void UpdateButtonStates(bool canBack, bool starred, bool learned)
    {
        BackBtn.IsEnabled = canBack;
        FavBtn.Content = starred ? "★" : "☆";
        FavBtn.Foreground = new SolidColorBrush(starred ? Color.FromRgb(250, 204, 69) : Colors.White);
        DoneBtn.Foreground = new SolidColorBrush(learned ? Color.FromRgb(74, 222, 128) : Colors.White);
    }

    public void ShowToast(string message, Action undoAction,string actionText="撤销")
    {
        UndoBtn.Content=actionText;
        _undoAction = undoAction;
        ToastText.Text = message;
        ToastPill.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        _undoAction = null;
        ToastPill.Visibility = Visibility.Collapsed;
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
    private void ForwardBtn_Click(object sender, RoutedEventArgs e) => ForwardRequested?.Invoke();
    private void FavBtn_Click(object sender, RoutedEventArgs e) => StarRequested?.Invoke();

    private void FavBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        var folders = _getFolders?.Invoke() ?? ["默认收藏"];
        var menu = new System.Windows.Controls.ContextMenu();
        foreach (var f in folders)
        {
            var mi = new System.Windows.Controls.MenuItem
            {
                Header = f,
                IsCheckable = true,
                IsChecked = _isInFolder?.Invoke(f) == true
            };
            var folderName = f;
            mi.Click += (_, _) => StarFolderRequested?.Invoke(folderName);
            menu.Items.Add(mi);
        }
        menu.Items.Add(new System.Windows.Controls.Separator());
        var addItem = new System.Windows.Controls.MenuItem { Header = "＋ 新建收藏夹" };
        addItem.Click += (_, _) =>
        {
            var dlg = new FolderInputDialog();
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
            {
                CreateFolderRequested?.Invoke(dlg.FolderName.Trim());
            }
        };
        menu.Items.Add(addItem);
        menu.Opened += (_, _) => _menuOpen = true;
        menu.Closed += (_, _) => _menuOpen = false;
        menu.PlacementTarget = FavBtn;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Left;
        menu.IsOpen = true;
        e.Handled = true;
    }
    private void DoneBtn_Click(object sender, RoutedEventArgs e) => DoneRequested?.Invoke();

    private void UndoBtn_Click(object sender, RoutedEventArgs e)
    {
        var act = _undoAction;
        HideToast();
        act?.Invoke();
    }

    private void MoveHandle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingMove = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = _overlay.Left;
        _dragStartTop = _overlay.Top;
        MoveHandle.CaptureMouse();
        e.Handled = true;
    }

    private void MoveHandle_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_draggingMove) return;
        var cur = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        double nextLeft = _dragStartLeft + (cur.X - _dragStartScreen.X) / dpiX;
        double nextTop = _dragStartTop + (cur.Y - _dragStartScreen.Y) / dpiY;
        _overlay.Left = nextLeft;
        _overlay.Top = nextTop;
        _config.OverlayX = nextLeft;
        _config.OverlayY = nextTop + _overlay.NecoLift;
        SyncBounds();
    }

    private void MoveHandle_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingMove) return;
        _draggingMove = false;
        MoveHandle.ReleaseMouseCapture();
        _onSave();
        e.Handled = true;
    }

    private void ResizeHandle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingResize = true;
        _resizeStartScreen = PointToScreen(e.GetPosition(this));
        _resizeStartW = _overlay.Width;
        _resizeStartH = _overlay.Height - _overlay.CompanionExtra;
        ResizeHandle.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeHandle_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_draggingResize) return;
        var cur = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        double nw = Math.Max(280, _resizeStartW + (cur.X - _resizeStartScreen.X) / dpiX);
        double nh = Math.Max(120, _resizeStartH + (cur.Y - _resizeStartScreen.Y) / dpiY);
        _overlay.Width = nw;
        _overlay.Height = nh + _overlay.CompanionExtra;
        _config.OverlayWidth = nw;
        _config.OverlayHeight = nh;
        SyncBounds();
    }

    private void ResizeHandle_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingResize) return;
        _draggingResize = false;
        ResizeHandle.ReleaseMouseCapture();
        _onSave();
        e.Handled = true;
    }
}
