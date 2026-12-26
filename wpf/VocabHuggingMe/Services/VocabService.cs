using System.IO;
using System.Text.Json;
using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed class VocabService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public List<VocabBook> Books { get; } = [];

    public Library? Personal { get; set; }

    public void LoadAll()
    {
        Books.Clear();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidateDirs =
        [
            Path.Combine(userProfile, "VocabHuggingMeWpf", "vocabulary"),
            Path.Combine(userProfile, "English Hugging Me Plus", "vocabulary"),
            Path.Combine(AppContext.BaseDirectory, "vocabulary"),
            @"G:\Codex\2026-12-23\english-hugging-me\work\english-hugging-me-1.4.3\vocabulary"
        ];

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in candidateDirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(Path.GetFileName))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!seenNames.Add(name)) continue;
                var book = TryLoadBook(name, file);
                if (book is not null) Books.Add(book);
            }
        }

        if (Books.Count == 0)
        {
            Books.Add(new VocabBook
            {
                Name = "内置示例",
                Path = string.Empty,
                Words =
                [
                    new WordEntry
                    {
                        Word = "木漏れ日  こもれび [3]",
                        Translations = [new TranslationItem { Type = "名词", Translation = "从树叶间洒下的阳光" }],
                        Phrases = [new PhraseItem { Phrase = "木漏れ日が床に落ちていた。", Translation = "阳光透过树叶洒落在地板上。" }]
                    },
                    new WordEntry
                    {
                        Word = "serendipity",
                        Translations = [new TranslationItem { Type = "n.", Translation = "意外发现美好事物的运气" }],
                        Phrases = [new PhraseItem { Phrase = "pure serendipity", Translation = "纯粹的巧合与惊喜" }]
                    },
                    new WordEntry
                    {
                        Word = "覚える  おぼえる [3]",
                        Translations = [new TranslationItem { Type = "动词", Translation = "记住；学会" }],
                        Phrases = [new PhraseItem { Phrase = "単語を百個覚えました。", Translation = "记了一百个单词。" }]
                    }
                ]
            });
        }
        Personal?.Attach(Books);
    }

    private static VocabBook? TryLoadBook(string name, string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            var words = JsonSerializer.Deserialize<List<WordEntry>>(json, JsonOptions);
            if (words is null || words.Count == 0) return null;
            return new VocabBook { Name = name, Path = path, Words = words };
        }
        catch
        {
            return null;
        }
    }
}
