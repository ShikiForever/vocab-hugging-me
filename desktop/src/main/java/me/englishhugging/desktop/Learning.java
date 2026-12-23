package me.englishhugging.desktop;

import com.google.gson.Gson;
import java.io.*;
import java.nio.file.*;
import java.time.*;
import java.util.*;
import java.util.function.*;
import me.englishhugging.core.model.*;
import me.englishhugging.core.settings.*;
import me.englishhugging.core.vocabulary.*;
import org.h2.mvstore.*;

public final class Learning implements AutoCloseable {
  public static final Path HOME =
      Path.of(
          System.getProperty(
              "plus.home",
              Path.of(System.getProperty("user.home"), "English Hugging Me Plus").toString()));
  public static final Path DIR = HOME.resolve("vocabulary"),
      CONFIG = HOME.resolve("settings.properties"),
      CUSTOM = HOME.resolve("custom.json");
  public static final String DEFAULT = "默认收藏", ALL = "全部收藏", DONE = "已学", MIX = "混合播放";
  public static Learning db;

  public static final class Mark {
    public long learned;
    public LinkedHashMap<String, Long> stars = new LinkedHashMap<>();
    WordEntry original;
    String source;
  }

  public static final class Options {
    public boolean glass = true, frost = false, whiteGlass = true, snow = true;
    public int tint = 12;
    public boolean pause = true, buttons = true, skip = true, include = true;
    public List<String> folders = new ArrayList<>(List.of(DEFAULT));
    public List<String> sources = new ArrayList<>(List.of("JLPT-N5"));
    public String review = "";
  }

  final Gson gson = new Gson();
  final MVStore store;
  final MVMap<String, String> saved;
  public final Options opt;
  public final Map<String, Mark> marks = new LinkedHashMap<>();
  public final Map<String, List<Term>> books = new LinkedHashMap<>();
  public final Map<String, String> paths = new LinkedHashMap<>();
  public final List<Runnable> listeners = new ArrayList<>();
  public Runnable play = () -> {}, changed = () -> {};
  public List<Term> merged;
  public String warning = "";
  public long revision;

  public Learning() throws Exception {
    Files.createDirectories(DIR);
    store =
        new MVStore.Builder()
            .fileName(HOME.resolve("learning.db").toString())
            .autoCommitDisabled()
            .open();
    saved = store.openMap("state");
    opt =
        saved.containsKey("@options")
            ? gson.fromJson(saved.get("@options"), Options.class)
            : new Options();
    saved.forEach(
        (k, v) -> {
          if (!k.startsWith("@")) marks.put(k, gson.fromJson(v, Mark.class));
        });
    if (!saved.containsKey("@seeded")) {
      for (int n = 5; n >= 1; n--) {
        String file = "JLPT-N" + n + ".json";
        try (InputStream in = Learning.class.getResourceAsStream("/jlpt/" + file)) {
          if (!Files.exists(DIR.resolve(file)))
            Files.copy(Objects.requireNonNull(in), DIR.resolve(file));
        }
      }
      migrate();
      saved.put("@seeded", "yes");
      save();
    }
    loadBooks();
  }

  void migrate() throws Exception {
    Path root = Path.of(System.getProperty("plus.legacy", System.getProperty("user.home")));
    Path legacy = root.resolve(".english-hugging-me.properties");
    Properties p = new Properties();
    if (Files.exists(legacy))
      try (Reader reader = Files.newBufferedReader(legacy)) {
        p.load(reader);
      }
    for (String file :
        List.of(".english-hugging-me/custom-vocabulary.json", ".english-hugging-me-custom.json")) {
      Path old = root.resolve(file);
      if (!Files.exists(CUSTOM) && Files.isRegularFile(old)) Files.copy(old, CUSTOM);
    }
    for (String key : new ArrayList<>(p.stringPropertyNames())) {
      if (!key.startsWith("progress.") || !key.contains(".json.")) continue;
      int i = key.lastIndexOf(".json.") + 5;
      String old = key.substring(9, i);
      if (!Path.of(old).isAbsolute()) continue;
      Path target = DIR.resolve(Path.of(old).getFileName());
      if (old.endsWith("custom-vocabulary.json") || old.endsWith(".english-hugging-me-custom.json"))
        target = CUSTOM;
      if (!Files.exists(target) && Files.isRegularFile(Path.of(old)))
        Files.copy(Path.of(old), target);
      p.setProperty(
          "progress." + target.toString().replace('\\', '/') + key.substring(i),
          p.getProperty(key));
    }
    p.setProperty("vocabularyPath", DIR.resolve("JLPT-N5.json").toString());
    p.setProperty("vocabularyFileName", "JLPT-N5.json");
    for (String k :
        List.of("nextWordIndex", "randomPlayedCount", "shuffleOrder", "shufflePosition"))
      p.setProperty(
          k,
          p.getProperty(
              "progress." + DIR.resolve("JLPT-N5.json").toString().replace('\\', '/') + "." + k,
              k.equals("shuffleOrder") ? "" : "0"));
    if (!Files.exists(CONFIG))
      try (Writer w = Files.newBufferedWriter(CONFIG)) {
        p.store(w, "Plus");
      }
  }

  public void loadBooks() throws IOException {
    books.clear();
    paths.clear();
    merged = null;
    warning = "";
    try (var files = Files.list(DIR)) {
      for (Path path :
          files
              .filter(p -> p.toString().toLowerCase().endsWith(".json"))
              .sorted(Comparator.reverseOrder())
              .toList())
        addBook(path.getFileName().toString().replaceFirst("(?i)\\.json$", ""), path.toString());
    }
    for (var item : VocabularyCatalog.items())
      addBook(item.displayName(), "vocabulary/" + item.fileName());
    if (Files.exists(CUSTOM)) addBook("自定义词汇", CUSTOM.toString());
    opt.sources.removeIf(k -> !books.containsKey(k));
    if (opt.sources.isEmpty() && !books.isEmpty())
      opt.sources.add(books.keySet().iterator().next());
  }

  void addBook(String title, String path) {
    try {
      var list = DesktopVocabularyLoader.load(path);
      if (list.isEmpty()) return;
      String name = title;
      while (books.containsKey(name)) name += " · 内置";
      final String label = name;
      books.put(name, list.stream().map(w -> new Term(w, label)).toList());
      paths.put(name, path);
    } catch (Exception ex) {
      warning += "无法加载 " + title + "  " + ex.getMessage() + "\n";
    }
  }

  public void install(Path from, Path dest) throws IOException {
    if (!dest.normalize().getParent().equals(DIR)
        || !dest.toString().toLowerCase().endsWith(".json")) throw new IOException("请选择 JSON 词库");
    var terms = new VocabularyJsonLoader().load(from);
    if (terms.isEmpty() || terms.stream().anyMatch(w -> w.word() == null || w.word().isBlank()))
      throw new IOException("词库为空或缺少单词");
    Path tmp = Files.createTempFile(DIR, "import-", ".tmp");
    Files.copy(from, tmp, StandardCopyOption.REPLACE_EXISTING);
    Files.move(tmp, dest, StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
  }

  static Term combine(Term a, Term b) {
    if (a.source.equals(b.source)) return a;
    var translations = new LinkedHashSet<>(a.entry.translations());
    translations.addAll(b.entry.translations());
    var phrases = new LinkedHashSet<>(a.entry.phrases());
    phrases.addAll(b.entry.phrases());
    return new Term(
        new WordEntry(a.entry.word(), List.copyOf(translations), List.copyOf(phrases)),
        a.source + " / " + b.source);
  }

  public List<Term> union(Collection<String> names) {
    Map<String, Term> out = new LinkedHashMap<>();
    for (String name : names)
      for (Term t : books.getOrDefault(name, List.of())) out.merge(t.key, t, Learning::combine);
    return List.copyOf(out.values());
  }

  public List<Term> all() {
    if (merged == null) merged = union(books.keySet());
    return merged;
  }

  public List<Term> marked(String folder) {
    Map<String, Term> out = new LinkedHashMap<>();
    for (Term t : all()) if (matches(t, folder)) out.put(t.key, t);
    marks.forEach(
        (id, m) -> {
          if (!out.containsKey(id) && matches(m, folder))
            out.put(id, new Term(m.original, m.source));
        });
    return new ArrayList<>(out.values());
  }

  public boolean matches(Term t, String folder) {
    return matches(marks.get(t.key), folder);
  }

  boolean matches(Mark m, String f) {
    return m != null
        && (f.equals(DONE)
            ? m.learned > 0
            : f.equals(ALL) ? !m.stars.isEmpty() : m.stars.containsKey(f));
  }

  public long date(Term t, String folder) {
    Mark m = marks.get(t.key);
    if (m == null) return 0;
    if (folder.equals(DONE)) return m.learned;
    if (folder.equals(ALL))
      return m.stars.values().stream().mapToLong(Long::longValue).max().orElse(0);
    return m.stars.getOrDefault(folder, 0L);
  }

  public String folders(Term t) {
    Mark m = marks.get(t.key);
    return m == null ? "" : String.join("、", m.stars.keySet());
  }

  public void save() {
    saved.put("@options", gson.toJson(opt));
    store.commit();
  }

  public void refresh() {
    for (var f : List.copyOf(listeners)) f.run();
    changed.run();
  }

  void put(String k, Mark m) {
    if (m == null || m.learned == 0 && m.stars.isEmpty()) {
      marks.remove(k);
      saved.remove(k);
    } else {
      marks.put(k, m);
      saved.put(k, gson.toJson(m));
    }
  }

  public Runnable edit(Collection<Term> list, Consumer<Mark> action) {
    long stamp = ++revision;
    Map<String, String> undo = new HashMap<>();
    for (var t : list) {
      if (undo.containsKey(t.key)) continue;
      undo.put(t.key, saved.get(t.key));
      Mark m = marks.getOrDefault(t.key, new Mark());
      m.original = t.entry;
      m.source = t.source;
      action.accept(m);
      put(t.key, m);
    }
    save();
    refresh();
    return () -> {
      if (stamp != revision) return;
      revision++;
      undo.forEach((k, v) -> put(k, v == null ? null : gson.fromJson(v, Mark.class)));
      save();
      refresh();
    };
  }

  public void folder(String before, String after, boolean keep) {
    if (DEFAULT.equals(before)) throw new IllegalArgumentException("默认收藏夹不能修改");
    if (after != null
        && (after.isBlank()
            || after.length() > 32
            || opt.folders.contains(after)
            || Set.of(ALL, DONE, MIX).contains(after)))
      throw new IllegalArgumentException("请使用不重复的名称，最多 32 个字符");
    revision++;
    if (before != null) {
      opt.folders.remove(before);
      for (String k : new ArrayList<>(marks.keySet())) {
        Mark m = marks.get(k);
        Long time = m.stars.remove(before);
        if (time == null) continue;
        if (after != null || keep) m.stars.putIfAbsent(after == null ? DEFAULT : after, time);
        put(k, m);
      }
      if (before.equals(opt.review)) opt.review = after == null ? "" : after;
    }
    if (after != null) opt.folders.add(after);
    save();
    refresh();
  }

  public String title() {
    return opt.review.isEmpty() ? String.join(" + ", opt.sources) : opt.review;
  }

  public String path() {
    return opt.review.isEmpty() && opt.sources.size() == 1
        ? paths.get(opt.sources.get(0))
        : "plus/" + (opt.review.isEmpty() ? "mix/" : "review/") + title();
  }

  public List<Term> playlist() {
    if (opt.review.isEmpty())
      return opt.sources.size() == 1 ? books.get(opt.sources.get(0)) : union(opt.sources);
    var list = marked(opt.review);
    if (!opt.include && !opt.review.equals(DONE)) list.removeIf(t -> matches(t, DONE));
    return list;
  }

  public record Queue(List<Term> words, boolean reviewAll) {}

  public Queue eligible(List<Term> words) {
    if (!opt.skip || !opt.review.isEmpty()) return new Queue(words, false);
    var unlearned = words.stream().filter(t -> !matches(t, DONE)).toList();
    return unlearned.isEmpty() ? new Queue(words, true) : new Queue(unlearned, false);
  }

  public void close() {
    save();
    store.close();
  }
}
