package me.englishhugging.desktop;

import static me.englishhugging.desktop.Learning.*;

import java.nio.file.*;
import java.util.*;
import me.englishhugging.desktop.settings.DesktopSettingsStore;

public class Check {
  public static void main(String[] args) throws Exception {
    if(System.getProperty("plus.home")==null || Files.exists(HOME)) throw new IllegalArgumentException("Expected new temporary plus.home");
    db = new Learning();
    System.out.println(db.books.size() + " books " + db.all().size() + " terms " + db.warning);
    assert db.books.size() >= 12;
    Term t = db.all().stream().filter(x -> x.head.equals("図書館")).findFirst().orElseThrow();
    for (String q : List.of("としょ", "トショ", "toshokan", "図書", "图书馆", "としょˇかん②", "to sho"))
      assert t.rank(Term.norm(q), false) >= 0 : q;
    assert t.near("toshkan");
    assert db.all().stream()
        .anyMatch(x -> x.head.equals("ability") && x.near("abilty") && x.rank("能力", false) >= 0);
    var settings = new DesktopSettingsStore().load();
    System.out.println(
        settings.getVocabularyPath()
            + " progress="
            + settings.getPlaybackProgress().randomPlayedCount());
    assert settings.getVocabularyPath().equals(db.path());
    assert db.playlist().size() == 646;
    db.folder(null, "review", false);
    var undo =
        db.edit(
            List.of(t),
            m -> {
              m.learned = 1;
              m.stars.put("review", 1L);
            });
    assert db.matches(t, DONE) && db.matches(t, ALL);
    undo.run();
    assert !db.matches(t, DONE);
    db.edit(
        List.of(t),
        m -> {
          m.learned = 1;
          m.stars.put("review", 2L);
        });
    db.folder("review", "review2", false);
    db.close();
    db = new Learning();
    assert db.matches(t, "review2") && db.matches(t, DONE);
    db.folder("review2", null, true);
    assert db.matches(t, DEFAULT);
    db.opt.review = ALL;
    assert db.playlist().size() == 1;
    db.opt.include = false;
    assert db.playlist().isEmpty();
    db.edit(
        List.of(t),
        m -> {
          m.learned = 0;
          m.stars.clear();
        });
    db.opt.review = "";
    db.opt.include = true;
    db.opt.sources = List.of("JLPT-N4", "JLPT-N3");
    assert db.playlist().size() == 1000;
    db.opt.sources = List.of("JLPT-N5");
    var set = db.playlist();
    db.edit(set, m -> m.learned = 10);
    assert db.eligible(set).reviewAll() && db.eligible(set).words().size() == 646;
    db.edit(List.of(t), m -> m.learned = 0);
    assert !db.eligible(set).reviewAll() && db.eligible(set).words().equals(List.of(t));
    db.opt.skip = false;
    assert db.eligible(set).words().size() == 646;
    db.opt.skip = true;
    db.edit(set, m -> m.learned = 0);
    assert db.marks.isEmpty();
    System.out.println("all-learned fallback and single restore PASS");
    db.close();
    System.out.println("PASS");
  }
}
