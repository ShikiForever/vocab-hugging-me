using System.Text.RegularExpressions;
using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public static class Practice
{
    public const string Digits = "⓪①②③④⑤⑥⑦⑧⑨⑩⑪⑫⑬⑭⑮⑯⑰⑱⑲⑳";
    public static string Japanese(string head, string reading, string numbers)
    {
        if (head.Length == 0) return "";
        var kana = reading.Length == 0 ? head : reading;
        if (!Regex.IsMatch(kana, "^[ぁ-ゖァ-ヺー〜～]+$"))
            throw new FormatException("读音请填写假名，汉字词需要单独填写读音。");
        var beats = Regex.Matches(kana, ".[ゃゅょぁぃぅぇぉャュョァィゥェォヮ]?").Select(m => m.Value).ToList();
        var tones = Regex.Split(numbers.Trim(), "[,，、 /]+").Where(x => x.Length > 0).Select(x =>
            int.TryParse(x, out int i) && i >= 0 && i <= beats.Count && i < Digits.Length ? i :
            throw new FormatException("音调请填 0 到拍数之间的数字，多项用逗号分隔。")).Distinct().ToList();
        if (tones.FirstOrDefault() > 0) beats.Insert(tones[0], "ˇ");
        var marked = string.Concat(beats);
        return (head == kana ? marked : head + "（" + marked + "）") + string.Concat(tones.Select(x => Digits[x]));
    }
    public static WordEntry Mask(WordEntry word, int mode)
    {
        if (word.IsLesson) return word;
        string original = word.Word, masked;
        Func<string, string> example;
        if (Regex.IsMatch(original, @"^[A-Za-z]{4,}$"))
        {
            var chars = original.ToCharArray();
            foreach (var i in Enumerable.Range(1, chars.Length - 2).OrderBy(_ => Random.Shared.Next()).Take((chars.Length - 1) / 2)) chars[i] = '□';
            masked = new string(chars);
            example = s => Regex.Replace(s, @"\b" + original + @"\b", masked, RegexOptions.IgnoreCase);
        }
        else
        {
            var match = Regex.Match(original, @"^([一-鿿々ぁ-ゖァ-ヺー]+)（([ぁ-ゖァ-ヺーˇ]+)）([⓪①-⑳]*)$");
            if (!match.Success) return word;
            string head = match.Groups[1].Value, kana = match.Groups[2].Value, clean = kana.Replace("ˇ", "");
            if (!Regex.IsMatch(head, "[一-鿿々]")) return word;
            bool kanji = mode == 1 || (mode == 2 && Random.Shared.Next(2) == 0);
            if (kanji)
            {
                var blanks = Regex.Replace(head, "[一-鿿々]", "□");
                masked = blanks + original[head.Length..];
                string stem = head;
                // Match conjugated examples only when a recognisable stem and ending are both present.
                if ("るうくぐすつぬぶむ".Contains(head[^1])) stem = head[..^1];
                example = s =>
                {
                    string result = s.Replace(head, blanks);
                    if (stem.Length == 0 || stem == head) return result;
                    string tail = head[^1] switch
                    {
                        'る' => "(?:り?ま(?:す|した|せん)|て|た|ない|らない|って|った)",
                        'う' => "(?:います|いました|って|った|わない)",
                        'く' => "(?:きます|きました|いて|いた|かない)",
                        'ぐ' => "(?:ぎます|ぎました|いで|いだ|がない)",
                        'す' => "(?:します|しました|して|した|さない)",
                        'つ' => "(?:ちます|ちました|って|った|たない)",
                        'ぬ' => "(?:にます|にました|んで|んだ|なない)",
                        'ぶ' => "(?:びます|びました|んで|んだ|ばない)",
                        _ => "(?:みます|みました|んで|んだ|まない)"
                    };
                    return Regex.Replace(result, "(?<![一-鿿々])" + Regex.Escape(stem) + "(?=" + tail + ")", blanks[..^1]);
                };
            }
            else
            {
                // Only accept one possible alignment of kana anchors and consecutive kanji.
                var chunks = Regex.Matches(head, "[一-鿿々]+|[^一-鿿々]+").Select(m => m.Value).ToArray();
                if (chunks.Length > 32 || clean.Length > 100) return word;
                string? answer = null;
                int found = 0, budget = 2000;
                void Align(int i, int offset, string prefix)
                {
                    if (found > 1 || --budget < 0) return;
                    if (i == chunks.Length)
                    {
                        if (offset == clean.Length) { answer = prefix; found++; }
                        return;
                    }
                    var part = chunks[i];
                    if (Regex.IsMatch(part, "[一-鿿々]"))
                    {
                        for (int j = offset + 1; j <= clean.Length && budget > 0 && found <= 1; j++)
                            Align(i + 1, j, prefix + new string('□', j - offset));
                    }
                    else if (clean.AsSpan(offset).StartsWith(part)) Align(i + 1, offset + part.Length, prefix + part);
                }
                Align(0, 0, "");
                if (found != 1 || budget <= 0 || answer == null) return word;
                int pos = 0;
                masked = head + "（" + string.Concat(kana.Select(c => c == 'ˇ' ? c : answer[pos++])) + "）" + match.Groups[3].Value;
                example = s => s.Replace(head + "（" + clean + "）", head + "（" + answer + "）")
                    .Replace(head + "[" + clean + "]", head + "[" + answer + "]")
                    .Replace(head + "（" + kana + "）", masked[..masked.LastIndexOf('）')] + "）");
            }
        }
        return new WordEntry
        {
            Word = masked,
            Translations = word.Translations,
            Phrases = word.Phrases.Select(p =>
            new PhraseItem { Phrase = example(p.Phrase), Translation = p.Translation, Reading = p.Reading }).ToList()
        };
    }
}
