using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using VocabHuggingMe.Models;
using VocabHuggingMe.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace VocabHuggingMe.Windows;

/// <summary>
/// True hardware-accelerated Windows 11 DWM Acrylic overlay window.
/// Uses AllowsTransparency=False + DwmExtendFrameIntoClientArea(-1) + DWMSBT_TRANSIENTWINDOW.
/// Zero CPU blur, zero BitBlt, zero WDA_EXCLUDEFROMCAPTURE, 100% screenshot-compatible.
/// </summary>
public partial class AcrylicOverlayWindow : Window
{
    private readonly AppConfig _config;

    public AcrylicOverlayWindow(AppConfig config)
    {
        _config = config;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var source = HwndSource.FromHwnd(hwnd);
            if (source?.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
            Win32Native.ExtendFrameFull(hwnd);
            Win32Native.HideFromTaskbar(hwnd, noActivate: true);
            Win32Native.SetTransparentNoLayered(hwnd, _config.ClickThrough);
            ApplyTint();
        };
    }

    public void ApplyClickThrough(bool enabled)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) Win32Native.SetTransparentNoLayered(hwnd, enabled);
    }

    public void ApplyTint()
    {
        double shade = Math.Clamp(_config.GlassTintPercent / 100.0, 0.0, 0.70);
        // Keep WPF TintOverlay transparent and send an ultra-light tint directly to GPU Acrylic!
        TintOverlay.Opacity = 0.0;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            byte a = (byte)Math.Clamp(Math.Round(0x01 + shade * 0x55), 0x01, 0x70);
            Win32Native.ApplyAlwaysOnAcrylic(hwnd, a, 0x10, 0x14, 0x1C);
        }
    }

    public void RenderWord(WordEntry entry)
    {
        WordText.Inlines.Clear();
        bool useWhite = _config.WhiteTextInGlass;

        var wordBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.WordColor, Colors.White);
        var typeBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.TypeColor, Color.FromRgb(125, 211, 252));
        var transBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.TranslationColor, Color.FromRgb(253, 230, 138));
        var phraseBrush = ParseBrush(useWhite ? "#FFFFFF" : _config.PhraseColor, Color.FromRgb(134, 239, 172));

        WordText.Inlines.Add(new Run(entry.Word)
        {
            FontSize = _config.WordFontSize,
            FontWeight = FontWeights.Bold,
            Foreground = wordBrush
        });

        if (entry.Translations.Count > 0)
        {
            WordText.Inlines.Add(new LineBreak());
            for (int i = 0; i < Math.Min(2, entry.Translations.Count); i++)
            {
                var tr = entry.Translations[i];
                if (!string.IsNullOrWhiteSpace(tr.Type))
                {
                    WordText.Inlines.Add(new Run(tr.Type + "  ")
                    {
                        FontSize = _config.DetailFontSize,
                        FontWeight = FontWeights.Bold,
                        Foreground = typeBrush
                    });
                }
                WordText.Inlines.Add(new Run(tr.Translation + (i == 0 && entry.Translations.Count > 1 ? "；" : ""))
                {
                    FontSize = _config.DetailFontSize,
                    Foreground = transBrush
                });
            }
        }

        if (_config.ShowPhrases && entry.Phrases.Count > 0)
        {
            var ph = entry.Phrases[0];
            WordText.Inlines.Add(new LineBreak());
            WordText.Inlines.Add(new Run(ph.Phrase)
            {
                FontSize = _config.DetailFontSize,
                FontWeight = FontWeights.Bold,
                Foreground = phraseBrush
            });
            if (!string.IsNullOrWhiteSpace(ph.Translation))
            {
                WordText.Inlines.Add(new Run("  " + ph.Translation)
                {
                    FontSize = _config.DetailFontSize,
                    Foreground = transBrush
                });
            }
        }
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
}
