using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed record PersonalBook(string Category, List<WordEntry> Words);
public sealed class Library(LocalStore db, AppConfig config)
{
    public static readonly string[] Types = ["英语单词", "日语单词", "日语语法", "通用词库"];
    static readonly Regex Pitch = new("[ˇ⓪①-⑳]", RegexOptions.Compiled);
    static string Normalize(string s) => Pitch.Replace(s, "");
    static string Revision(WordEntry word) => word.Book + "\n" + word.Key;
    Dictionary<string, WordEntry> revisions = [];
    public bool Edited(WordEntry w) => revisions.ContainsKey(Revision(w));
    public void Revise(WordEntry source, WordEntry? word)
    {
        if (word == null) db.Remove("edits", Revision(source));
        else db.Put("edits", Revision(source), word);
    }
    public void Save(string name, string category, List<WordEntry> words)
    {
        if (!Types.Contains(category) || name.Length is 0 or > 60 || name.Contains('\n') ||
           name.StartsWith(WordScheduler.Review) || name.StartsWith(WordScheduler.Full))
            throw new InvalidDataException("请检查词库名称和类型。");
        db.Put("books", name, new PersonalBook(category, words));
    }
    public static WordEntry Copy(WordEntry word)
    {
        var copy = JsonSerializer.Deserialize<WordEntry>(JsonSerializer.Serialize(word))!;
        copy.Id = "user-" + Guid.NewGuid().ToString("N");
        return copy;
    }
    public void Attach(List<VocabBook> books)
    {
        revisions = db.All<WordEntry>("edits");
        foreach (var (name, custom) in db.All<PersonalBook>("books"))
        {
            if (books.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            books.Add(new() { Name = name, Category = custom.Category, Words = custom.Words });
        }
        var marked = config.LearnedWords.Concat(config.StarredWords).Concat(config.FolderMarks.Keys).Distinct()
            .GroupBy(Normalize).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
        foreach (var book in books)
        {
            Dictionary<string, int> occurrences = [];
            for (int i = 0; i < book.Words.Count; i++)
            {
                var raw = book.Words[i];
                var key = Normalize(raw.NativeKey);
                var index = occurrences.GetValueOrDefault(key);
                occurrences[key] = index + 1;
                if (index > 0) key += "\n" + index;
                raw.Book = book.Name; raw.Key = key;
                var entry = revisions.GetValueOrDefault(Revision(raw), raw);
                entry.Book = book.Name; entry.Key = key;
                entry.OriginalKey = marked.GetValueOrDefault(key, raw.NativeKey);
                // Keep the original card identity even if a revision changes its visible heading.
                if (entry != raw) entry.Id = raw.Id;
                book.Words[i] = entry;
            }
        }
    }
    public static PersonalBook Read(string path)
    {
        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var data = json.TrimStart().StartsWith('[')
            ? new PersonalBook(Types[3], JsonSerializer.Deserialize<List<WordEntry>>(json, options)!)
            : JsonSerializer.Deserialize<PersonalBook>(json, options);
        if (data?.Words == null || !Types.Contains(data.Category) || data.Words.Any(w => w == null ||
            string.IsNullOrWhiteSpace(w.Word) || w.Translations == null || w.Phrases == null || w.Kind == null || w.Note == null || w.Related == null ||
            w.Translations.Any(t => t?.Type == null || t.Translation == null) || w.Phrases.Any(p => p?.Phrase == null || p.Translation == null || p.AlsoHighlight == null || p.Reading == null)))
            throw new InvalidDataException("请检查词库类型、词条、释义和例句格式。");
        return data with { Words = data.Words.Select(Copy).ToList() };
    }
    public static void Export(VocabBook book, string path)
    {
        if (!path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new PersonalBook(book.Custom ? book.Category : Types[3], book.Words),
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            return;
        }
        static string Field(string s)
        {
            if (s.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine("词条,词性,释义,例句,读音,翻译,接续,说明,备注,辨析");
        foreach (var w in book.Words)
        {
            string[] fields = [w.Word,string.Join("\n",w.Translations.Select(t=>t.Type)),string.Join("\n",w.Translations.Select(t=>t.Translation)),
                string.Join("\n",w.Phrases.Select(p=>p.Phrase)),string.Join("\n",w.Phrases.Select(p=>p.Reading)),
                string.Join("\n",w.Phrases.Select(p=>p.Translation)),w.Connection,w.Explanation,w.Note,w.Related];
            writer.WriteLine(string.Join(",", fields.Select(Field)));
        }
    }
}
