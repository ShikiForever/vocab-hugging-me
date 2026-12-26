using System.Text.Json.Serialization;

namespace VocabHuggingMe.Models;

public sealed class TranslationItem
{
    [JsonPropertyName("translation")]
    public string Translation { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;
}

public sealed class PhraseItem
{
    public string Reading { get; set; } = "";
    public List<string> AlsoHighlight { get; set; } = [];
    public string Highlight { get; set; } = "";

    [JsonPropertyName("phrase")]
    public string Phrase { get; set; } = string.Empty;

    [JsonPropertyName("translation")]
    public string Translation { get; set; } = string.Empty;
}

public sealed class WordEntry
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string Connection { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string Note { get; set; } = "";
    public string Related { get; set; } = "";

    [JsonIgnore] public bool IsLesson => Kind is "grammar" or "conjugation";
    // Existing books keep their original keys. Lesson IDs are stable across edits.
    [JsonIgnore] public string Book { get; set; } = "";
    [JsonIgnore] public string Key { get; set; } = "";
    [JsonIgnore] public string? OriginalKey { get; set; }
    [JsonIgnore] public string StudyKey => OriginalKey ?? NativeKey;
    [JsonIgnore]
    public string NativeKey => Id?.StartsWith("user-") == true ? "@user/" + Id : IsLesson && !string.IsNullOrWhiteSpace(Id)
        ? $"@{Kind}/{Id}" : Word;

    [JsonPropertyName("word")]
    public string Word { get; set; } = string.Empty;

    [JsonPropertyName("translations")]
    public List<TranslationItem> Translations { get; set; } = [];

    [JsonPropertyName("phrases")]
    public List<PhraseItem> Phrases { get; set; } = [];
}

public sealed class VocabBook
{
    public string Category { get; set; } = "";
    public bool Custom => Category.Length > 0;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public List<WordEntry> Words { get; set; } = [];
}
