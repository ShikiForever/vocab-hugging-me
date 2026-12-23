using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
    private double _lastFrostW = -1;
    private double _lastFrostH = -1;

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
        Closed += (_, _) => StopSnowLoop();
    }

    public void ApplyClickThrough(bool enabled)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32Native.SetClickThrough(hwnd, enabled);
        }
    }

    public double TopInset =>
        _config.Style != OverlayVisualStyle.ClassicBlack && _config.SnowEnabled
            ? SnowBandHeight
            : 0.0;

    public void ApplyStyle()
    {
        bool snow = _config.Style != OverlayVisualStyle.ClassicBlack && _config.SnowEnabled;
        double topPad = snow ? SnowBandHeight : 8;
        CardBorder.Margin = new Thickness(10, topPad, 10, 12);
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
                FrostCanvas.Visibility = Visibility.Collapsed;
                CardShadow.Opacity = 0.0;
                break;

            case OverlayVisualStyle.Win11Acrylic:
                // Real hardware DWM Acrylic window renders the card body & text!
                // OverlayWindow only renders the floating top snowdrift + snow above it.
                CardBorder.Visibility = Visibility.Collapsed;
                FrostCanvas.Visibility = Visibility.Collapsed;
                break;

            case OverlayVisualStyle.CrystalGlass:
                // Inspired by pure optical crystal widget frames: NO frost, 100% clear center,
                // multi-stop chrome specular rim + crisp diagonal light sweep.
                CardBorder.Visibility = Visibility.Visible;
                CardBorder.CornerRadius = new CornerRadius(24);
                CardBorder.BorderThickness = new Thickness(1.45);
                CardBorder.BorderBrush = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new(Color.FromArgb(145, 70, 78, 92), 0.00),
                        new(Color.FromArgb(245, 255, 255, 255), 0.14),
                        new(Color.FromArgb(120, 148, 158, 174), 0.30),
                        new(Color.FromArgb(235, 255, 255, 255), 0.48),
                        new(Color.FromArgb(110, 82, 90, 104), 0.64),
                        new(Color.FromArgb(240, 255, 255, 255), 0.84),
                        new(Color.FromArgb(150, 110, 120, 136), 1.00)
                    },
                    new Point(0, 0),
                    new Point(1, 1));
                // Pure transparent interior (controlled strictly by GlassTintPercent; 0% = 100% clear!).
                byte ca = (byte)Math.Clamp(Math.Round(shade * 96), 0, 96);
                CardBorder.Background = ca == 0
                    ? System.Windows.Media.Brushes.Transparent
                    : new SolidColorBrush(Color.FromArgb(ca, 255, 255, 255));
                // Delicate diagonal reflection stripe across upper glass (like reference image).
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
                InnerBevel.CornerRadius = new CornerRadius(22.5);
                InnerBevel.BorderBrush = CreateDiagonalRimBrush(0.55, 0.14, 0.10, 0.42);
                CardShadow.BlurRadius = 20;
                CardShadow.ShadowDepth = 4;
                CardShadow.Opacity = 0.24;
                FrostCanvas.Children.Clear();
                FrostCanvas.Visibility = Visibility.Collapsed;
                break;

            default: // FrostGlass -> deepika-builds/liquid-glass style (zero refraction!)
                CardBorder.Visibility = Visibility.Visible;
                CardBorder.CornerRadius = new CornerRadius(28);
                CardBorder.BorderThickness = new Thickness(1.0);
                CardBorder.BorderBrush = CreateDiagonalRimBrush(0.76, 0.22, 0.14, 0.54);
                byte baseA = (byte)Math.Clamp(Math.Round(shade * 160), 0, 140);
                CardBorder.Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new(Color.FromArgb((byte)Math.Min(255, baseA + 28), 255, 255, 255), 0.0),
                        new(Color.FromArgb((byte)Math.Max(6, (int)baseA), 24, 28, 36), 0.48),
                        new(Color.FromArgb((byte)Math.Min(255, baseA + 14), 255, 255, 255), 1.0)
                    },
                    new Point(0, 0),
                    new Point(1, 1));
                SheenLayer.Visibility = Visibility.Visible;
                SheenLayer.Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new(Color.FromArgb(40, 255, 255, 255), 0.0),
                        new(Color.FromArgb(14, 255, 255, 255), 0.28),
                        new(Color.FromArgb(0, 255, 255, 255), 0.58)
                    },
                    new Point(0, 0),
                    new Point(0.65, 1));
                InnerBevel.Visibility = Visibility.Visible;
                InnerBevel.CornerRadius = new CornerRadius(27);
                InnerBevel.BorderBrush = CreateDiagonalRimBrush(0.32, 0.06, 0.04, 0.18);
                CardShadow.Opacity = 0.20;
                FrostCanvas.Visibility = Visibility.Visible;
                break;
        }

        if (snow) StartSnowLoop();
        else StopSnowLoop();

        _lastFrostW = -1;
        RefreshVisualGeometry();
        if (_lastEntry is not null) RenderWord(_lastEntry);
    }

    private static Brush CreateDiagonalRimBrush(double a0, double a1, double a2, double a3) =>
        new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Color.FromArgb((byte)(a0 * 255), 255, 255, 255), 0.0),
                new(Color.FromArgb((byte)(a1 * 255), 240, 246, 255), 0.24),
                new(Color.FromArgb((byte)(a2 * 255), 232, 242, 255), 0.58),
                new(Color.FromArgb((byte)(a3 * 255), 255, 255, 255), 1.0)
            },
            new Point(0, 0),
            new Point(1, 1));

    public void RenderWord(WordEntry entry)
    {
        _lastEntry = entry;
        WordHost.Children.Clear();
        if (_config.Style == OverlayVisualStyle.Win11Acrylic)
        {
            return; // AcrylicOverlayWindow renders text directly.
        }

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
            var segs = new List<(string text, double size, FontWeight weight, Brush brush)>
            {
                (ph.Phrase, _config.DetailFontSize, FontWeights.Bold, phraseBrush)
            };
            if (!string.IsNullOrWhiteSpace(ph.Translation))
                segs.Add(("  " + ph.Translation, _config.DetailFontSize, FontWeights.Normal, transBrush));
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
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                LineStackingStrategy = LineStackingStrategy.MaxHeight
            };
            foreach (var (text, size, weight, brush) in segments)
                fg.Inlines.Add(new Run(text) { FontSize = size, FontWeight = weight, Foreground = brush });
            return fg;
        }

        // Exact subtitle spec: #101018 @ 80% outline (1.25px visible rim) + soft shadow (5px blur, 1px down).
        // Kept with safe pad around all 4 sides so left/top outer strokes are NEVER clipped!
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double visibleRim = 1.25;
        var outlineBrush = new SolidColorBrush(Color.FromArgb(204, 0x10, 0x10, 0x18));
        var shadowEffect = new DropShadowEffect
        {
            BlurRadius = 5.0,
            ShadowDepth = 1.0,
            Direction = 270,
            Color = Color.FromRgb(0x10, 0x10, 0x18),
            Opacity = 0.60
        };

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
            new FontFamily("Microsoft YaHei UI"),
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
        canvas.Children.Add(new Path
        {
            Data = fullGeo,
            Stroke = outlineBrush,
            StrokeThickness = visibleRim * 2.0,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false,
            Effect = shadowEffect
        });

        var fillVisual = new DrawingVisual();
        using (var dc = fillVisual.RenderOpen())
        {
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
        double cardH = Math.Max(20, h - (snow ? SnowBandHeight : 8) - 12);

        if (_config.Style == OverlayVisualStyle.FrostGlass)
        {
            double cr = Math.Max(0, CardBorder.CornerRadius.TopLeft - 1.0);
            FrostCanvas.Clip = new RectangleGeometry(new Rect(0, 0, cardW, cardH), cr, cr);
            SheenLayer.Clip = new RectangleGeometry(new Rect(0, 0, cardW, cardH), cr, cr);
        }
        else if (_config.Style == OverlayVisualStyle.CrystalGlass)
        {
            double cr = Math.Max(0, CardBorder.CornerRadius.TopLeft - 1.4);
            SheenLayer.Clip = new RectangleGeometry(new Rect(0, 0, cardW, cardH), cr, cr);
            FrostCanvas.Clip = null;
        }
        else
        {
            FrostCanvas.Clip = null;
            SheenLayer.Clip = null;
        }

        if (_config.Style == OverlayVisualStyle.FrostGlass &&
            (Math.Abs(cardW - _lastFrostW) > 0.5 || Math.Abs(cardH - _lastFrostH) > 0.5))
        {
            _lastFrostW = cardW;
            _lastFrostH = cardH;
            BuildFrostCrystals(cardW, cardH);
        }

        if (snow)
        {
            UpdateSnowDriftGeometry(w, _snowClock);
        }
    }

    private void BuildFrostCrystals(double w, double h)
    {
        FrostCanvas.Children.Clear();
        double rad = Math.Max(h * 0.72, 95);
        AddCornerMist(0, h, rad, 0.20);
        AddCornerMist(w, h, rad * 1.08, 0.26);
        AddCornerMist(w, 0, rad * 0.85, 0.18);
        AddCornerMist(0, 0, rad * 0.65, 0.12);

        var crng = new Random(13379 ^ ((int)w << 12) ^ (int)h);
        AddCornerScratches(crng, 0, h, 1, -1, w, h, 16);
        AddCornerScratches(crng, w, h, -1, -1, w, h, 22);
        AddCornerScratches(crng, w, 0, -1, 1, w, h, 14);
        AddCornerSpeckles(crng, 0, h, 1, -1, w, h, 65);
        AddCornerSpeckles(crng, w, h, -1, -1, w, h, 95);
        AddCornerSpeckles(crng, w, 0, -1, 1, w, h, 55);
    }

    private void AddCornerMist(double cx, double cy, double rad, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 255), 220, 236, 255), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 0.35 * 255), 205, 224, 248), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 205, 224, 248), 1));
        var e = new Ellipse { Width = rad * 2, Height = rad * 2, Fill = brush };
        Canvas.SetLeft(e, cx - rad);
        Canvas.SetTop(e, cy - rad);
        FrostCanvas.Children.Add(e);
    }

    private void AddCornerScratches(Random r, double ox, double oy, double dx, double dy, double w, double h, int count)
    {
        double maxX = Math.Min(w * 0.18, 95);
        double maxY = Math.Min(h * 0.62, 100);
        for (int i = 0; i < count; i++)
        {
            double t0 = r.NextDouble();
            double sx = ox + dx * (t0 * t0 * maxX * 0.45);
            double sy = oy + dy * (r.NextDouble() * maxY * 0.65);
            double angle = Math.Atan2(dy * (0.2 + r.NextDouble()), dx * (0.2 + r.NextDouble()));
            double len = 7 + r.NextDouble() * 20;
            double edgeFade = 1.0 - Math.Min(1.0, Math.Abs(sx - ox) / Math.Max(1.0, maxX));
            byte a = (byte)Math.Round((0.05 + r.NextDouble() * 0.13) * edgeFade * 255);
            var line = new Line
            {
                X1 = sx,
                Y1 = sy,
                X2 = sx + Math.Cos(angle) * len,
                Y2 = sy + Math.Sin(angle) * len,
                Stroke = new SolidColorBrush(Color.FromArgb(a, 232, 244, 255)),
                StrokeThickness = 0.55
            };
            FrostCanvas.Children.Add(line);
        }
    }

    private void AddCornerSpeckles(Random r, double ox, double oy, double dx, double dy, double w, double h, int count)
    {
        double maxX = Math.Min(w * 0.24, 130);
        double maxY = Math.Min(h * 0.78, 140);
        for (int i = 0; i < count; i++)
        {
            double u = r.NextDouble();
            double v = r.NextDouble();
            double x = ox + dx * (u * u * maxX);
            double y = oy + dy * (v * v * maxY);
            double dn = Math.Min(1.0, Math.Sqrt(Math.Pow((x - ox) / maxX, 2) + Math.Pow((y - oy) / maxY, 2)));
            byte a = (byte)Math.Round((0.10 + r.NextDouble() * 0.34) * (1.0 - dn * 0.85) * 255);
            double sz = 0.8 + r.NextDouble() * 1.25;
            var dot = new Ellipse
            {
                Width = sz,
                Height = sz,
                Fill = new SolidColorBrush(Color.FromArgb(a, 238, 247, 255))
            };
            Canvas.SetLeft(dot, x);
            Canvas.SetTop(dot, y);
            FrostCanvas.Children.Add(dot);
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

        UpdateSnowDriftGeometry(w, _snowClock);
    }

    private void UpdateSnowDriftGeometry(double w, double t)
    {
        double startX = 28;
        double endX = Math.Max(startX + 12, w - 28);
        int steps = Math.Max(24, (int)((endX - startX) / 8.0));
        var fig = new PathFigure { IsClosed = true };
        for (int i = 0; i <= steps; i++)
        {
            double u = (double)i / steps;
            double x = startX + (endX - startX) * u;
            double taper = Math.Pow(Math.Sin(u * Math.PI), 0.52);
            double wave = 0.55
                + 0.24 * Math.Sin(u * Math.PI * 5.2 + 0.4)
                + 0.14 * Math.Cos(u * Math.PI * 11.4 - 0.8)
                + 0.06 * Math.Sin(u * Math.PI * 19.0 + t * 0.28);
            double y = SnowBandHeight + 1.1 - Math.Max(0.8, 7.2 * taper * wave);
            if (i == 0) fig.StartPoint = new Point(x, y);
            else fig.Segments.Add(new LineSegment(new Point(x, y), true));
        }
        fig.Segments.Add(new LineSegment(new Point(endX, SnowBandHeight + 1.8), true));
        fig.Segments.Add(new LineSegment(new Point(startX, SnowBandHeight + 1.8), true));
        SnowDriftPath.Data = new PathGeometry([fig]);
        SnowDriftPath.Fill = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Color.FromArgb(245, 248, 252, 255), 0.0),
                new(Color.FromArgb(228, 220, 236, 255), 0.65),
                new(Color.FromArgb(110, 188, 212, 245), 1.0)
            },
            new Point(0, 0),
            new Point(0, 1));
    }
}
