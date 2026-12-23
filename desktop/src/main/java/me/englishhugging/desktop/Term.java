package me.englishhugging.desktop;

import java.text.Normalizer;
import java.util.*;
import java.util.regex.*;
import java.util.stream.*;
import me.englishhugging.core.model.*;

public final class Term {
  @Override
  public boolean equals(Object obj) {
    return obj instanceof Term other && key.equals(other.key);
  }

  @Override
  public int hashCode() {
    return key.hashCode();
  }

  static final Pattern GROUP = Pattern.compile("（([^（）]+)）");
  static final Pattern KANA = Pattern.compile("[ぁ-ヿ]");
  static final Pattern IGNORE = Pattern.compile("[\\s　ˇꜜ↓⓪①-⑳]");
  public final WordEntry entry;
  public final String head, reading, key, meaning, pos, source;
  public final boolean japanese;
  private final String name, kana, roman, gloss;
  private String examples;

  public Term(WordEntry e, String src) {
    entry = e;
    source = src;
    String w = e.word().strip();
    japanese = KANA.matcher(w).find();
    List<String> rs = new ArrayList<>();
    Matcher matcher = GROUP.matcher(w);
    while (japanese && matcher.find()) rs.add(matcher.group(1));
    if (!rs.isEmpty()) {
      head = w.substring(0, w.indexOf('（'));
      reading =
          rs.size() > 1
              ? w.substring(w.indexOf('（') + 1, w.indexOf('）'))
                  + "  "
                  + w.substring(w.indexOf('）') + 1).strip()
              : rs.get(0) + w.substring(w.lastIndexOf('）') + 1);
    } else {
      head = japanese ? IGNORE.matcher(w).replaceAll("") : w;
      reading = japanese ? w : "";
    }
    name = norm(head);
    kana = norm(rs.isEmpty() ? reading : String.join(" ", rs));
    roman = roma(kana);
    key =
        japanese
            ? "ja:" + name + ":" + norm(rs.isEmpty() ? reading : rs.get(0))
            : (w.matches(".*[a-zA-Z].*") ? "en:" : "other:")
                + Normalizer.normalize(w, Normalizer.Form.NFKC).toLowerCase(Locale.ROOT);
    meaning =
        e.translations().stream()
            .map(Translation::translation)
            .filter(Objects::nonNull)
            .distinct()
            .collect(Collectors.joining("；"));
    pos =
        e.translations().stream()
            .map(Translation::type)
            .filter(Objects::nonNull)
            .distinct()
            .collect(Collectors.joining(" / "));
    gloss = norm(meaning);
  }

  public static String norm(String s) {
    String t =
        Normalizer.normalize(IGNORE.matcher(s).replaceAll(""), Normalizer.Form.NFKC)
            .toLowerCase(Locale.ROOT);
    StringBuilder out = new StringBuilder();
    for (char c : t.toCharArray()) out.append(c >= 'ァ' && c <= 'ヶ' ? (char) (c - 96) : c);
    return out.toString();
  }

  static final Map<String, String> syllables = new HashMap<>();

  static {
    String keys =
        "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをんがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽぁぃぅぇぉゃゅょゔ";
    String[] vals =
        "a i u e o ka ki ku ke ko sa shi su se so ta chi tsu te to na ni nu ne no ha hi fu he ho ma mi mu me mo ya yu yo ra ri ru re ro wa o n ga gi gu ge go za ji zu ze zo da ji zu de do ba bi bu be bo pa pi pu pe po a i u e o ya yu yo vu"
            .split(" ");
    for (int i = 0; i < keys.length(); i++) syllables.put(keys.substring(i, i + 1), vals[i]);
    for (String pair :
        "ふぁfa ふぃfi ふぇfe ふぉfo てぃti でぃdi とぅtu どぅdu しぇshe じぇje ちぇche うぃwi うぇwe うぉwo".split(" "))
      syllables.put(pair.substring(0, 2), pair.substring(2));
  }

  static String roma(String s) {
    StringBuilder b = new StringBuilder();
    boolean twice = false;
    for (int i = 0; i < s.length(); i++) {
      String c = s.substring(i, i + 1);
      if (c.equals("っ")) {
        twice = true;
        continue;
      }
      if (c.equals("ー") && !b.isEmpty()) {
        b.append(b.charAt(b.length() - 1));
        continue;
      }
      String v = syllables.getOrDefault(c, c);
      if (i + 1 < s.length()) {
        String next = s.substring(i + 1, i + 2);
        if (syllables.containsKey(c + next)) {
          v = syllables.get(c + next);
          i++;
        } else if ("ゃゅょ".contains(next) && v.endsWith("i")) {
          v =
              v.substring(0, v.length() - 1)
                  + (v.matches("shi|chi|ji") ? "" : "y")
                  + syllables.get(next).substring(1);
          i++;
        }
      }
      if (twice) b.append(v.startsWith("ch") ? 't' : v.charAt(0));
      b.append(v);
      twice = false;
    }
    return b.toString();
  }

  public int rank(String q, boolean phrases) {
    if (q.isEmpty() || name.equals(q)) return 0;
    if (kana.equals(q) || roman.equals(q)) return 1;
    if (name.startsWith(q) || kana.startsWith(q) || roman.startsWith(q)) return 2;
    if (name.contains(q) || kana.contains(q) || roman.contains(q)) return 3;
    if (gloss.contains(q)) return 4;
    if (phrases) {
      if (examples == null)
        examples =
            norm(
                entry.phrases().stream()
                    .map(p -> p.phrase() + " " + p.translation())
                    .collect(Collectors.joining("|")));
      if (examples.contains(q)) return 5;
    }
    return -1;
  }

  public boolean near(String q) {
    return q.length() >= 3 && (one(q, name) || one(q, roman) || one(q, kana));
  }

  static boolean one(String a, String b) {
    if (a.length() > b.length()) return one(b, a);
    if (b.length() - a.length() > 1) return false;
    int i = 0;
    while (i < a.length() && a.charAt(i) == b.charAt(i)) i++;
    if (i == a.length()) return true;
    if (a.length() != b.length()) return a.regionMatches(i, b, i + 1, a.length() - i);
    return a.regionMatches(i + 1, b, i + 1, a.length() - i - 1)
        || (i + 1 < a.length()
            && a.charAt(i) == b.charAt(i + 1)
            && a.charAt(i + 1) == b.charAt(i)
            && a.regionMatches(i + 2, b, i + 2, a.length() - i - 2));
  }
}
