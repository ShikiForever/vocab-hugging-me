using System.Text.Json.Serialization;

namespace VocabHuggingMe.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OverlayVisualStyle
{
    CrystalGlass,
    ClassicBlack
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlaybackOrder
{
    Sequential,
    Random,
    ShuffleNoRepeat
}

public sealed class AppConfig
{
    public OverlayVisualStyle Style { get; set; } = OverlayVisualStyle.CrystalGlass;
    public bool NearReflection { get; set; } = true;
    public int RifeFactor { get; set; } = 4;
    public bool NecoEnabled { get; set; }
    // Preserve legacy settings on save without loading custom files.
    public bool CompanionEnabled { get; set; }
    public Dictionary<int, string> CompanionFiles { get; set; } = [];
    public bool SnowEnabled { get; set; } = true;
    public bool PauseOnHover { get; set; } = true;
    public bool ShowToolbarOnHover { get; set; } = true;
    public bool ClickThrough { get; set; } = true;
    public bool WhiteTextInGlass { get; set; } = true;
    public bool Loop { get; set; } = true;
    public bool AutoPause { get; set; } = true;
    public int ThemeChoice { get; set; }
    public int LastTab { get; set; }
    public string DisplayName { get; set; } = "";
    public int[] WindowPixels { get; set; } = [];
    public List<SourceChoice> RecentSources { get; set; } = [];
    public Dictionary<string,MixProfile> MixMemory { get; set; } = [];
    public bool EqualMix { get; set; }
    public bool HeadOnly { get; set; }
    public bool ShowCounts { get; set; }
    public bool Cloze { get; set; }
    public int MaskMode { get; set; }
    public int Reveal { get; set; } = 60;
    public bool ShowPhrases { get; set; } = true;
    public bool SkipLearned { get; set; } = true;
    public bool IncludeLearnedInReview { get; set; } = true;
    public bool StartWithWindows { get; set; }

    public int GlassTintPercent { get; set; } = 0; // 0..70
    public int IntervalSeconds { get; set; } = 8;
    public int WordFontSize { get; set; } = 30;
    public int DetailFontSize { get; set; } = 24;

    public string WordColor { get; set; } = "#FFFFFF";
    public string TypeColor { get; set; } = "#7DD3FC";
    public string TranslationColor { get; set; } = "#FDE68A";
    public string PhraseColor { get; set; } = "#86EFAC";

    public PlaybackOrder Order { get; set; } = PlaybackOrder.ShuffleNoRepeat;
    public string SelectedBook { get; set; } = string.Empty;
    public List<string> SelectedBooks { get; set; } = [];
    public string ReviewTarget { get; set; } = string.Empty; // "", "已学", "全部收藏", or folder name

    public double OverlayX { get; set; } = double.NaN;
    public double OverlayY { get; set; } = double.NaN;
    public double OverlayWidth { get; set; } = 509;
    public double OverlayHeight { get; set; } = 240;

    public List<string> Folders { get; set; } = ["默认收藏"];
    // word -> set of folder names it belongs to
    public Dictionary<string, List<string>> FolderMarks { get; set; } = [];
    // Legacy flat set kept synced for compatibility
    public HashSet<string> StarredWords { get; set; } = [];
    public HashSet<string> LearnedWords { get; set; } = [];
    public bool MigratedFromJava { get; set; }

    public bool IsStarred(string word) =>
        StarredWords.Contains(word) || (FolderMarks.TryGetValue(word, out var fs) && fs.Count > 0);

    public bool IsInFolder(string word, string folder) =>
        FolderMarks.TryGetValue(word, out var fs) && fs.Contains(folder);

    public void ToggleFolder(string word, string folder)
    {
        if (!FolderMarks.TryGetValue(word, out var fs))
        {
            fs = [];
            FolderMarks[word] = fs;
        }
        if (fs.Contains(folder)) fs.Remove(folder);
        else fs.Add(folder);

        if (fs.Count == 0)
        {
            FolderMarks.Remove(word);
            StarredWords.Remove(word);
        }
        else
        {
            StarredWords.Add(word);
        }
    }

    public List<string> GetFoldersForWord(string word) =>
        FolderMarks.TryGetValue(word, out var fs) ? fs : [];
}
