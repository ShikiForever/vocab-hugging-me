using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow : Window
{
    public const double SnowBandHeight = 22.0;

    private readonly AppConfig _config;
    private readonly List<FlakeState> _flakes = [];
    private readonly Random _rng = new(20261224);
    private double _snowClock;
    private DateTime _lastFrameUtc = DateTime.UtcNow;
    private bool _snowRunning;
    private WordEntry? _lastEntry;

    private sealed class FlakeState
    {
        public Ellipse Shape { get; init; } = null!;
        public double X { get; set; }
        public double Y { get; set; }
        public double R { get; set; }
        public double Speed { get; set; }
        public double SwayAmp { get; set; }
        public double SwayFreq { get; set; }
        public double Phase { get; set; }
        public double Alpha { get; set; }
    }

    public OverlayWindow(AppConfig config)
    {
        _config = config;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.HideFromTaskbar(hwnd, noActivate: true);
            ApplyClickThrough(_config.ClickThrough);
        };
        SizeChanged += (_, _) => RefreshVisualGeometry();
        Loaded += (_, _) =>
        {
            InitFlakes();
            ApplyStyle();
            RefreshVisualGeometry();
        };
        IsVisibleChanged += (_, _) => UpdateCompanionTimer();
        Closed += (_, _) => { _motion.Stop(); SetRenderClock(false); StopSnowLoop(); StopReflection(); };
    }

    public void ApplyClickThrough(bool enabled)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32Native.SetClickThrough(hwnd, enabled);
        }
    }

    public double TopInset => _config.NecoEnabled ? NecoHeight : 
        _config.Style != OverlayVisualStyle.ClassicBlack && _config.SnowEnabled
            ? SnowBandHeight
            : 8.0;

    public void ApplyStyle()
    {
        bool snow = _config.Style != OverlayVisualStyle.ClassicBlack && _config.SnowEnabled;
        ConfigureCompanion();
        snow &= !_config.NecoEnabled;
        double topPad = TopInset;
        CardBorder.Margin = new Thickness(10, topPad, 10, 12);
        NearRim.Margin = CardBorder.Margin;
        if (!ReflectionEnabled) StopReflection();
        WordScroll.Margin = new Thickness(34, topPad + 14, 64, 26);
        SnowCanvas.Visibility = snow ? Visibility.Visible : Visibility.Collapsed;
        SnowDriftPath.Visibility = snow ? Visibility.Visible : Visibility.Collapsed;

        double shade = Math.Clamp(_config.GlassTintPercent / 100.0, 0.0, 0.70);

        switch (_config.Style)
        {
            case OverlayVisualStyle.ClassicBlack:
                CardBorder.Visibility = Visibility.Visible;
                CardBorder.CornerRadius = new CornerRadius(18);
                CardBorder.BorderThickness = new Thickness(0);
                CardBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
                CardBorder.Background = new SolidColorBrush(Color.FromArgb(148, 0, 0, 0));
                SheenLayer.Visibility = Visibility.Collapsed;
                InnerBevel.Visibility = Visibility.Collapsed;
                CardShadow.Opacity = 0.0;
                break;

            default: // CrystalGlass — pure optical crystal frame, zero frost, 100% transparent center
                CardBorder.Visibility = Visibility.Visible;
                CardBorder.CornerRadius = new CornerRadius(24);
                CardBorder.BorderThickness = new Thickness(1);
                CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(135, 64, 64, 64));
                byte ca = (byte)Math.Clamp(Math.Round(shade * 96), 0, 96);
                CardBorder.Background = ca == 0
                    ? System.Windows.Media.Brushes.Transparent
                    : new SolidColorBrush(Color.FromArgb(ca, 255, 255, 255));
                SheenLayer.Visibility = Visibility.Visible;
                SheenLayer.Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new(Color.FromArgb(0, 255, 255, 255), 0.00),
                        new(Color.FromArgb(18, 255, 255, 255), 0.20),
                        new(Color.FromArgb(30, 255, 255, 255), 0.34),
                        new(Color.FromArgb(6, 255, 255, 255), 0.44),
                        new(Color.FromArgb(0, 255, 255, 255), 0.62)
                    },
                    new Point(0, 0),
                    new Point(0.85, 1));
                InnerBevel.Visibility = Visibility.Visible;
                InnerBevel.CornerRadius = new CornerRadius(23);
                InnerBevel.BorderBrush = new SolidColorBrush(Color.FromArgb(131, 255, 255, 255));
                CardShadow.BlurRadius = 20;
                CardShadow.ShadowDepth = 4;
                CardShadow.Opacity = 0.24;
                break;
        }

        if (snow) StartSnowLoop();
        else StopSnowLoop();

        RefreshVisualGeometry();
        if (_lastEntry is not null) RenderWord(_lastEntry);
    }

    private bool ReflectionEnabled => _config.Style == OverlayVisualStyle.CrystalGlass && _config.NearReflection;
    private bool _tracking;
    private Point _light;
    private TimeSpan? _lastLightFrame;

    // The overlay can be click-through. Use the existing desktop cursor poll to wake
    // the animation, then sample per frame only while the pointer is over the glass.
    public void TrackRim(Point screenPoint)
    {
        if (_tracking || !ReflectionEnabled || !IsVisible || !NearRim.IsArrangeValid) return;
        var local = NearRim.PointFromScreen(screenPoint);
        if (!InsideGlass(local)) return;
        _light = local;
        _tracking = true;
        CompositionTarget.Rendering += RenderReflection;
    }

    private bool InsideGlass(Point p)
    {
        double w = NearRim.ActualWidth, h = NearRim.ActualHeight;
        double r = Math.Min(24, Math.Min(w, h) / 2);
        if (r <= 0) return false;
        double dx = p.X - Math.Clamp(p.X, r, w - r);
        double dy = p.Y - Math.Clamp(p.Y, r, h - r);
        return dx * dx + dy * dy <= r * r;
    }

    private void RenderReflection(object? sender, EventArgs args)
    {
        if (!IsVisible || !ReflectionEnabled) { StopReflection(); return; }
        var now = ((RenderingEventArgs)args).RenderingTime;
        if (_lastLightFrame == now) return;
        double dt = _lastLightFrame is TimeSpan last ? Math.Clamp((now - last).TotalSeconds, 0, .05) : 1.0 / 60;
        _lastLightFrame = now;
        bool found = Win32Native.GetCursorPos(out var pt);
        Point target = found ? NearRim.PointFromScreen(new Point(pt.X, pt.Y)) : _light;
        UpdateReflection(target, found && InsideGlass(target), dt);
    }

    private void UpdateReflection(Point target, bool inside, double dt)
    {
        if (inside)
        {
            _light += (target - _light) * (1 - Math.Exp(-dt / .045));
            if ((_light - target).LengthSquared < .01) _light = target;
            RimShade.Center = RimShade.GradientOrigin = _light;
            RimLight.Center = RimLight.GradientOrigin = new Point(_light.X - 1, _light.Y - 1);
        }
        double opacity = NearRim.Opacity + ((inside ? 1 : 0) - NearRim.Opacity) * (1 - Math.Exp(-dt / .055));
        if (!inside && opacity < .01) StopReflection();
        else NearRim.Opacity = opacity > .99 ? 1 : opacity;
    }

    private void StopReflection()
    {
        if (_tracking) CompositionTarget.Rendering -= RenderReflection;
        _tracking = false;
        _lastLightFrame = null;
        NearRim.Opacity = 0;
    }

    public void RenderWord(WordEntry entry)
    {
        _lastEntry = entry;
        WordHost.Children.Clear();

        bool useWhite = _config.Style != OverlayVisualStyle.ClassicBlack && _config.WhiteTextInGlass;
        bool useOutline = _config.Style != OverlayVisualStyle.ClassicBlack;

        var wordBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.WordColor, Colors.White);
        var typeBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.TypeColor, Color.FromRgb(125, 211, 252));
        var transBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.TranslationColor, Color.FromRgb(253, 230, 138));
        var phraseBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.PhraseColor, Color.FromRgb(134, 239, 172));

        double maxW = Math.Max(140, (ActualWidth > 0 ? ActualWidth : _config.OverlayWidth) - 102);

        // Line 1: headword (bold)
        WordHost.Children.Add(BuildSharpLine(
            [(entry.Word, _config.WordFontSize, FontWeights.Bold, wordBrush)],
            maxW,
            useOutline ? 3.2 : 0.0));

        if (_config.HeadOnly) return;

        // Line 2: type + translations
        if (entry.Translations.Count > 0)
        {
            var segs = new List<(string text, double size, FontWeight weight, Brush brush)>();
            for (int i = 0; i < Math.Min(2, entry.Translations.Count); i++)
            {
                var tr = entry.Translations[i];
                if (!string.IsNullOrWhiteSpace(tr.Type))
                    segs.Add((tr.Type + "  ", _config.DetailFontSize, FontWeights.Bold, typeBrush));
                segs.Add((tr.Translation + (i == 0 && entry.Translations.Count > 1 ? "；" : ""), _config.DetailFontSize, FontWeights.Normal, transBrush));
            }
            WordHost.Children.Add(BuildSharpLine(segs, maxW, useOutline ? 2.6 : 0.0, topMargin: 2));
        }

        // Line 3: phrase + translation
        if (_config.ShowPhrases && entry.Phrases.Count > 0)
        {
            var ph = entry.Phrases[0];
            var segs = new List<(string text, double size, FontWeight weight, Brush brush)>();
            void AppendExample(PhraseItem example)
            {
                int offset = 0;
                if (entry.IsLesson && !string.IsNullOrEmpty(example.Highlight))
                {
                    foreach (var mark in example.AlsoHighlight.Prepend(example.Highlight))
                    {
                        if (string.IsNullOrEmpty(mark)) continue;
                        int start = example.Phrase.IndexOf(mark, offset, StringComparison.Ordinal);
                        if (start < 0) continue;
                        if (start > offset)
                            segs.Add((example.Phrase[offset..start], _config.DetailFontSize, FontWeights.Bold, phraseBrush));
                        segs.Add((mark, _config.DetailFontSize, FontWeights.Bold, System.Windows.Media.Brushes.DarkOrange));
                        offset = start + mark.Length;
                    }
                }
                if (offset < example.Phrase.Length)
                    segs.Add((example.Phrase[offset..], _config.DetailFontSize, FontWeights.Bold, phraseBrush));
                if (!string.IsNullOrWhiteSpace(example.Translation))
                    segs.Add(("  " + example.Translation, _config.DetailFontSize, FontWeights.Normal, transBrush));
            }
            AppendExample(ph);
            if (entry.Kind == "conjugation" && entry.Phrases.Count > 1)
            {
                // Reserve a full em per character so adding a second pair never crowds the line.
                var second = entry.Phrases[1];
                int length = ph.Phrase.Length + second.Phrase.Length + 1;
                if (length * _config.DetailFontSize <= maxW - 14 &&
                    string.IsNullOrEmpty(ph.Translation) && string.IsNullOrEmpty(second.Translation))
                {
                    segs.Add(("　", _config.DetailFontSize, FontWeights.Normal, phraseBrush));
                    AppendExample(second);
                }
            }
            if (segs.Count == 0) return;
            WordHost.Children.Add(BuildSharpLine(segs, maxW, useOutline ? 2.6 : 0.0, topMargin: 2));
        }
    }

    /// <summary>
    /// Renders razor-sharp vector text with a tight dark subtitle outline (NO blurry DropShadowEffect!).
    /// Crystal legible on pure white pages, pure black editors, and busy colored buttons alike.
    /// </summary>
    private UIElement BuildSharpLine(
        List<(string text, double size, FontWeight weight, Brush brush)> segments,
        double maxWidth,
        double strokeThickness,
        double topMargin = 0)
    {
        if (strokeThickness <= 0.01)
        {
            var fg = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = maxWidth,
                Margin = new Thickness(0, topMargin, 0, 0),
                FontFamily = VocabularyFont.Family,
                LineStackingStrategy = LineStackingStrategy.MaxHeight
            };
            foreach (var (text, size, weight, brush) in segments)
                fg.Inlines.Add(new Run(text) { FontSize = size, FontWeight = weight, Foreground = brush });
            return fg;
        }

        // Keep a solid outline and the glyphs in one visual, without a bitmap effect.
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double visibleRim = Math.Max(1.25, Math.Round(1.25 * dpi) / dpi);
        var outline = new System.Windows.Media.Pen(
            new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x18)), visibleRim * 2)
        {
            LineJoin = PenLineJoin.Round
        };
        outline.Freeze();

        var canvas = new Canvas
        {
            Margin = new Thickness(0, topMargin, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            IsHitTestVisible = false
        };

        var fullText = string.Concat(segments.Select(s => s.text));
        double pad = Math.Ceiling(visibleRim) + 3.0;
        double availW = Math.Max(40, maxWidth - pad * 2);
        var typeface = new Typeface(
            VocabularyFont.Family,
            FontStyles.Normal,
            segments[0].weight,
            FontStretches.Normal);
        var baseFt = new FormattedText(
            fullText,
            System.Globalization.CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            segments[0].size,
            System.Windows.Media.Brushes.Transparent,
            dpi)
        {
            MaxTextWidth = availW,
            Trimming = TextTrimming.None
        };

        int offset = 0;
        foreach (var (text, size, weight, brush) in segments)
        {
            if (text.Length > 0)
            {
                baseFt.SetFontSize(size, offset, text.Length);
                baseFt.SetFontWeight(weight, offset, text.Length);
                baseFt.SetForegroundBrush(brush, offset, text.Length);
                offset += text.Length;
            }
        }

        var pt = new Point(pad, pad);
        var fullGeo = baseFt.BuildGeometry(pt);
        var fillVisual = new DrawingVisual();
        using (var dc = fillVisual.RenderOpen())
        {
            dc.DrawGeometry(null, outline, fullGeo);
            dc.DrawText(baseFt, pt);
        }

        canvas.Width = Math.Ceiling(Math.Min(availW, baseFt.WidthIncludingTrailingWhitespace) + pad * 2) + 2;
        canvas.Height = Math.Ceiling(baseFt.Height + pad * 2) + 2;
        canvas.Children.Add(new FrameworkElementHost(fillVisual));
        return canvas;
    }

    private sealed class FrameworkElementHost : FrameworkElement
    {
        private readonly DrawingVisual _visual;
        public FrameworkElementHost(DrawingVisual visual)
        {
            _visual = visual;
            AddVisualChild(visual);
            IsHitTestVisible = false;
        }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _visual;
    }

    private static Brush ParseBrush(string hex, Color fallback)
    {
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        catch
        {
            return new SolidColorBrush(fallback);
        }
    }

    private void RefreshVisualGeometry()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        bool snow = _config.Style != OverlayVisualStyle.ClassicBlack && _config.SnowEnabled;
        double cardW = Math.Max(20, w - 20);
        if (snow && !_config.NecoEnabled)
        {
            double scale = (cardW - 24) / 486;
            SnowDriftPath.RenderTransform = new MatrixTransform(scale, 0, 0, 1,
                10 + 12 * (1 - scale), SnowBandHeight);
        }
    }

    private void InitFlakes()
    {
        SnowCanvas.Children.Clear();
        _flakes.Clear();
        for (int i = 0; i < 28; i++)
        {
            double r = 0.9 + _rng.NextDouble() * 1.6;
            var shape = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Fill = new SolidColorBrush(Color.FromRgb(245, 250, 255)),
                IsHitTestVisible = false
            };
            var f = new FlakeState
            {
                Shape = shape,
                R = r,
                Speed = 9.0 + _rng.NextDouble() * 14.0,
                SwayAmp = 3.0 + _rng.NextDouble() * 8.0,
                SwayFreq = 0.9 + _rng.NextDouble() * 1.5,
                Phase = _rng.NextDouble() * Math.PI * 2,
                Alpha = 0.42 + _rng.NextDouble() * 0.50
            };
            ResetFlake(f, true);
            _flakes.Add(f);
            SnowCanvas.Children.Add(shape);
        }
    }

    private void ResetFlake(FlakeState f, bool randomY)
    {
        double w = Math.Max(120, ActualWidth);
        double pad = Math.Min(22, w * 0.06);
        f.X = pad + _rng.NextDouble() * Math.Max(20, w - pad * 2);
        f.Y = randomY ? _rng.NextDouble() * SnowBandHeight : -3.0 - _rng.NextDouble() * 3.0;
    }

    private void StartSnowLoop()
    {
        if (_snowRunning) return;
        _snowRunning = true;
        _lastFrameUtc = DateTime.UtcNow;
        CompositionTarget.Rendering += OnRenderFrame;
    }

    private void StopSnowLoop()
    {
        if (!_snowRunning) return;
        _snowRunning = false;
        CompositionTarget.Rendering -= OnRenderFrame;
    }

    private void OnRenderFrame(object? sender, EventArgs e)
    {
        if (!_snowRunning || !IsVisible) return;
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastFrameUtc).TotalSeconds, 0.0, 0.05);
        _lastFrameUtc = now;
        _snowClock += dt;

        double w = Math.Max(120, ActualWidth);
        foreach (var f in _flakes)
        {
            f.Y += f.Speed * dt;
            f.X += Math.Sin(_snowClock * f.SwayFreq + f.Phase) * f.SwayAmp * dt;
            if (f.Y > SnowBandHeight + 1.0 || f.X < -6 || f.X > w + 6)
            {
                ResetFlake(f, false);
            }

            double topFade = Math.Clamp(f.Y / 3.5, 0.0, 1.0);
            double normY = Math.Clamp(f.Y / SnowBandHeight, 0.0, 1.0);
            double landFade = 1.0 - Math.Pow(Math.Clamp((normY - 0.72) / 0.28, 0.0, 1.0), 1.6);
            f.Shape.Opacity = f.Alpha * topFade * landFade;
            Canvas.SetLeft(f.Shape, f.X - f.R);
            Canvas.SetTop(f.Shape, f.Y - f.R);
        }
    }
}
