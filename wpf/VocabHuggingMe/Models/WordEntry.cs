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
    [JsonPropertyName("phrase")]
    public string Phrase { get; set; } = string.Empty;

    [JsonPropertyName("translation")]
    public string Translation { get; set; } = string.Empty;
}

public sealed class WordEntry
{
    [JsonPropertyName("word")]
    public string Word { get; set; } = string.Empty;

    [JsonPropertyName("translations")]
    public List<TranslationItem> Translations { get; set; } = [];

    [JsonPropertyName("phrases")]
    public List<PhraseItem> Phrases { get; set; } = [];
}

public sealed class VocabBook
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public List<WordEntry> Words { get; set; } = [];
}
