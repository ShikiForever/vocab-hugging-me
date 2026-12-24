using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed record SearchHit(string SourceBook, WordEntry Entry, string Summary);

public static class SearchService
{
    public static List<SearchHit> Search(
        IEnumerable<VocabBook> books,
        string rawQuery,
        bool includePhrases,
        int maxResults = 250)
    {
        var query = Normalize(rawQuery);
        var hits = new List<SearchHit>();
        var fuzzy = new List<SearchHit>();

        foreach (var book in books)
        {
            foreach (var entry in book.Words)
            {
                if (hits.Count >= maxResults) return hits;

                var transText = string.Join("；", entry.Translations.Select(t =>
                    string.IsNullOrWhiteSpace(t.Type) ? t.Translation : $"{t.Type} {t.Translation}"));
                var phraseText = includePhrases
                    ? string.Join(" | ", entry.Phrases.Select(p => $"{p.Phrase} {p.Reading} {p.Translation}"))
                    : string.Empty;

                if (string.IsNullOrEmpty(query))
                {
                    hits.Add(new SearchHit(book.Name, entry, transText));
                    continue;
                }

                var normWord = Normalize(entry.Word);
                var normTrans = Normalize(entry.IsLesson ? $"{transText} {entry.Connection} {entry.Explanation}" : transText);
                var normPhrase = includePhrases ? Normalize(phraseText) : string.Empty;

                if (normWord.Contains(query, StringComparison.Ordinal) ||
                    normTrans.Contains(query, StringComparison.Ordinal) ||
                    (includePhrases && normPhrase.Contains(query, StringComparison.Ordinal)))
                {
                    hits.Add(new SearchHit(book.Name, entry, transText));
                }
                else if (query.Length >= 3 && fuzzy.Count < 80 && IsOneEditAway(query, normWord))
                {
                    fuzzy.Add(new SearchHit(book.Name, entry, transText));
                }
            }
        }

        if (hits.Count == 0 && fuzzy.Count > 0) return fuzzy;
        return hits;
    }

    private static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var chars = input.Trim().ToLowerInvariant()
            .Where(c => !char.IsWhiteSpace(c) && c != '～' && c != '~' && c != '・' && c != '·' && c != '①' && c != '②' && c != '③' && c != '④' && c != '⑤' && c != '⑥' && c != '⓪');
        return new string(chars.ToArray());
    }

    /// <summary>True if two strings are within 1 insertion/deletion/substitution/adjacent transposition.</summary>
    private static bool IsOneEditAway(string a, string b)
    {
        if (string.IsNullOrEmpty(b)) return false;
        // Compare against prefix/token of word when word contains readings
        var tokens = b.Split(['(', ')', '（', '）', '[', ']', '【', '】'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var tok in tokens.Append(b))
        {
            if (Math.Abs(a.Length - tok.Length) > 1) continue;
            if (CheckSingleEdit(a, tok)) return true;
        }
        return false;
    }

    private static bool CheckSingleEdit(string a, string b)
    {
        int i = 0, j = 0, edits = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j])
            {
                i++; j++;
                continue;
            }
            if (++edits > 1) return false;
            // Adjacent transposition
            if (i + 1 < a.Length && j + 1 < b.Length && a[i] == b[j + 1] && a[i + 1] == b[j])
            {
                i += 2; j += 2;
            }
            else if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }
        if (i < a.Length || j < b.Length) edits++;
        return edits <= 1;
    }
}
