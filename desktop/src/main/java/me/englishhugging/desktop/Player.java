package me.englishhugging.desktop;

import static me.englishhugging.desktop.Learning.*;

import java.util.*;
import javafx.animation.*;
import javafx.geometry.*;
import javafx.scene.*;
import javafx.scene.control.*;
import javafx.scene.layout.*;
import javafx.scene.robot.Robot;
import javafx.stage.*;
import javafx.util.Duration;
import me.englishhugging.core.*;
import me.englishhugging.core.display.FillBlankGenerator;
import me.englishhugging.core.settings.*;
import me.englishhugging.desktop.overlay.DesktopOverlayController;
import me.englishhugging.desktop.settings.DesktopSettingsStore;

final class Player {
  final AppSettings s;
  final DesktopSettingsStore prefs;
  final DesktopOverlayController overlay;
  final Stage window;
  final Runnable records;
  final Robot mouse = new Robot();
  final PauseTransition timer = new PauseTransition(),
      toast = new PauseTransition(Duration.seconds(3));
  final Timeline poll = new Timeline(new KeyFrame(Duration.millis(65), e -> hover()));
  final Popup tools = new Popup();
  final Button fav = button("☆", "收藏 · 右键选择收藏夹"),
      done = button("✓", "标记已学 / 恢复循环"),
      back = button("‹", "上一词"),
      forward = button("›", "下一词");
  final Label hint = new Label("Ⅱ");
  final Button undo = button("撤销", "撤销上次操作");
  final HBox bar = new HBox(3, back, hint, forward, fav, done, undo);
  boolean glassBar;
  boolean inside, locked, advance, finished, menuOpen, dirty, reviewAll;
  List<Term> pool = List.of();
  final List<Term> history = new ArrayList<>();
  int pos = -1;
  Term current;
  PlaybackCursor cursor;
  FillBlankSession blanks;
  Runnable rollback;
  long undoRevision;

  static Button button(String text, String desc) {
    Button b = new Button(text);
    b.setTooltip(new Tooltip(desc));
    b.setAccessibleText(desc);
    b.setFocusTraversable(false);
    b.setStyle(
        "-fx-font-family:'Microsoft YaHei"
            + " UI';-fx-font-size:18;-fx-font-weight:bold;-fx-text-fill:white;-fx-background-color:transparent;-fx-padding:1"
            + " 6;-fx-cursor:hand;");
    b.setOnMouseEntered(e -> b.setOpacity(.65));
    b.setOnMouseExited(e -> b.setOpacity(1));
    return b;
  }

  Player(AppSettings s, DesktopSettingsStore store, DesktopOverlayController o, Runnable refresh) {
    this.s = s;
    prefs = store;
    overlay = o;
    records = refresh;
    window = o.getOverlayStage();
    tools.setAutoHide(false);
    tools.setHideOnEscape(false);
    hint.setStyle(
        "-fx-font-family:'Microsoft YaHei"
            + " UI';-fx-text-fill:#d5e4f5;-fx-font-size:12;-fx-padding:2 2 0 2;-fx-alignment:center;");
    undo.setStyle(
        "-fx-font-family:'Microsoft YaHei"
            + " UI';-fx-font-size:12;-fx-font-weight:bold;-fx-text-fill:#93c5fd;-fx-background-color:transparent;-fx-padding:2"
            + " 4 0 2;-fx-cursor:hand;-fx-alignment:center;");
    bar.setStyle(
        "-fx-background-radius:18;-fx-background-color:rgba(24,32,46,0.96);-fx-padding:3 7;");
    bar.setAlignment(Pos.CENTER);
    tools.getContent().add(bar);
    back.setOnAction(e -> step(-1));
    forward.setOnAction(e -> step(1));
    fav.setOnAction(
        e -> {
          var m = db.marks.get(current.key);
          if (m == null || m.stars.isEmpty()) star(DEFAULT);
          else if (m.stars.size() == 1) star(m.stars.keySet().iterator().next());
          else menu();
        });
    fav.setOnContextMenuRequested(e -> menu());
    done.setOnAction(
        e -> {
          boolean was = db.matches(current, DONE);
          feedback(
              db.edit(List.of(current), m -> m.learned = was ? 0 : System.currentTimeMillis()),
              was ? "已恢复" : "已学");
          advance = !was;
          if (!db.opt.pause && advance) step(1);
        });
    undo.setOnAction(
        e -> {
          if (rollback != null) {
            advance = false;
            rollback.run();
            clearNotice();
          }
        });
    toast.setOnFinished(e -> clearNotice());
    clearNotice();
    timer.setOnFinished(e -> tick());
    poll.setCycleCount(Animation.INDEFINITE);
    poll.play();
    db.play = this::start;
    db.changed =
        () -> {
          if (undoRevision != db.revision) clearNotice();
          dirty = true;
          paint();
          if (current == null) start();
          else if (paused()) timer.stop();
          else schedule();
        };
  }

  void feedback(Runnable action, String text) {
    undoRevision = db.revision;
    rollback = action;
    hint.setText(text);
    hint.setVisible(true);
    hint.setManaged(true);
    undo.setVisible(true);
    undo.setManaged(true);
    toast.playFromStart();
    tools.sizeToScene();
  }

  void clearNotice() {
    rollback = null;
    hint.setText("");
    hint.setVisible(false);
    hint.setManaged(false);
    undo.setVisible(false);
    undo.setManaged(false);
    tools.sizeToScene();
  }

  void star(String folder) {
    boolean had = db.matches(current, folder);
    feedback(
        db.edit(
            List.of(current),
            m -> {
              if (had) m.stars.remove(folder);
              else m.stars.put(folder, System.currentTimeMillis());
            }),
        had ? "已移除" : "已收藏");
  }

  void menu() {
    if (menuOpen || current == null) return;
    menuOpen = true;
    timer.stop();
    ContextMenu cm = new ContextMenu();
    for (String name : db.opt.folders) {
      CheckMenuItem mi = new CheckMenuItem(name);
      mi.setSelected(db.matches(current, name));
      mi.setOnAction(e -> star(name));
      cm.getItems().add(mi);
    }
    MenuItem add = new MenuItem("＋ 新建收藏夹");
    add.setOnAction(
        e -> {
          menuOpen = true;
          TextInputDialog dlg = new TextInputDialog();
          dlg.initOwner(window);
          dlg.setTitle("新建收藏夹");
          dlg.setHeaderText("输入收藏夹名称");
          dlg.showAndWait()
              .ifPresent(
                  v -> {
                    try {
                      db.folder(null, v.strip(), false);
                      star(v.strip());
                    } catch (Exception x) {
                      new Alert(Alert.AlertType.WARNING, x.getMessage()).show();
                    }
                  });
          menuOpen = false;
        });
    cm.getItems().addAll(new SeparatorMenuItem(), add);
    cm.setOnHidden(
        e -> {
          menuOpen = false;
          schedule();
        });
    cm.show(fav, Side.TOP, 0, -3);
  }

  void paint() {
    if (current == null) {
      tools.hide();
      return;
    }
    boolean star = db.matches(current, ALL);
    fav.setText(star ? "★" : "☆");
    fav.setStyle(
        fav.getStyle()
            .replaceAll(
                "-fx-text-fill:[^;]+;", "-fx-text-fill:" + (star ? "#facc45" : "white") + ";"));
    done.setStyle(
        done.getStyle()
            .replaceAll(
                "-fx-text-fill:[^;]+;",
                "-fx-text-fill:" + (db.matches(current, DONE) ? "#4ade80" : "white") + ";"));
    back.setDisable(pos < 1);
  }

  boolean paused() {
    return locked || menuOpen || inside && db.opt.pause;
  }

  void hover() {
    Point2D p = mouse.getMousePosition();
    boolean hit =
        menuOpen
            || window.isShowing()
                && new Rectangle2D(
                        window.getX(), window.getY(), window.getWidth(), window.getHeight())
                    .contains(p);
    overlay.reflect(p.getX() - window.getX(), p.getY() - window.getY(), hit);
    if (glassBar != db.opt.glass) {
      glassBar = db.opt.glass;
      bar.setStyle(
          glassBar
              ? "-fx-background-radius:20;-fx-background-color:linear-gradient(to bottom"
                    + " right,rgba(255,255,255,.18),rgba(28,30,36,.30),rgba(255,255,255,.08));-fx-border-color:linear-gradient(to"
                    + " bottom"
                    + " right,rgba(255,255,255,.52),rgba(255,255,255,.08),rgba(255,255,255,.32));-fx-border-width:1;-fx-border-radius:20;-fx-padding:3"
                    + " 9;-fx-effect:dropshadow(gaussian,rgba(0,0,0,.22),8,0,0,2);"
              : "-fx-background-radius:18;-fx-background-color:rgba(24,32,46,0.96);-fx-padding:3"
                  + " 7;");
    }
    if (hit != inside) {
      inside = hit;
      if (paused()) timer.stop();
      else if (advance && !locked) step(1);
      else if (db.opt.pause) schedule();
    }
    if (hit && db.opt.buttons && current != null && !locked) {
      if (!tools.isShowing()) {
        paint();
        tools.show(
            window,
            window.getX() + (window.getWidth() - bar.prefWidth(-1)) / 2,
            window.getY() + window.getHeight() - 40);
        tools.sizeToScene();
      }
      double w = tools.getWidth();
      tools.setX(window.getX() + Math.max(1, (window.getWidth() - w) / 2));
      tools.setY(window.getY() + window.getHeight() - tools.getHeight() - 5);
    } else if (!menuOpen) tools.hide();
  }

  void lock(boolean value) {
    locked = value;
    if (value) timer.stop();
    else schedule();
  }

  void schedule() {
    timer.stop();
    if (!paused() && !finished && current != null) {
      timer.setDuration(
          Duration.seconds(
              blanks == null ? s.getIntervalSeconds() : s.getFillBlankIntervalSeconds()));
      timer.playFromStart();
    }
  }

  void start() {
    timer.stop();
    history.clear();
    pos = -1;
    current = null;
    finished = false;
    advance = false;
    blanks = null;
    clearNotice();
    if (db.playlist().isEmpty() && !db.opt.review.isEmpty()) {
      db.opt.review = "";
      db.save();
    }
    String path = db.path();
    if (!path.equals(s.getVocabularyPath())) {
      s.resetPlaybackProgress();
      prefs.loadPlaybackProgress(s, path);
      s.setVocabularyPath(path);
    }
    s.setVocabularyFileName(db.title());
    rebuild();
    step(1);
  }

  void rebuild() {
    dirty = false;
    var list = db.playlist();
    String prefix = s.getStartingPrefix();
    if (prefix != null && !prefix.isBlank()) {
      var filter =
          list.stream()
              .filter(t -> t.head.regionMatches(true, 0, prefix, 0, prefix.length()))
              .toList();
      if (!filter.isEmpty()) list = filter;
    }
    var eligible = db.eligible(list);
    list = eligible.words();
    reviewAll = eligible.reviewAll();
    int index = current == null ? -1 : pool.indexOf(current);
    PlaybackProgress saved = s.getPlaybackProgress();
    if (current != null
        && index >= 0
        && s.getPlaybackMode() == PlaybackMode.SEQUENTIAL
        && !list.isEmpty()) {
      int target = list.indexOf(current);
      int next = target < 0 ? index : target + 1;
      saved = new PlaybackProgress(next % list.size(), "", 0, saved.randomPlayedCount());
    }
    pool = list;
    cursor =
        pool.isEmpty()
            ? null
            : new PlaybackCursor(
                pool.size(),
                s.getPlaybackMode(),
                reviewAll || s.isLoopPlayback() || prefix == null || prefix.isBlank(),
                saved,
                new Random());
  }

  void tick() {
    if (paused() || current == null) return;
    if (!advance
        && (!dirty || !db.opt.skip || !db.opt.review.isEmpty() || !db.matches(current, DONE))
        && s.isFillBlankMode()
        && current != null
        && current.entry.word().length() > 1) {
      if (blanks == null) blanks = new FillBlankSession(current.entry, new FillBlankGenerator());
      String frame = blanks.nextFrame();
      if (frame != null) {
        overlay.updateFillBlankWord(
            frame, current.entry, s.isFillBlankHidePhrases(), !s.isFillBlankShowTranslation());
        schedule();
        return;
      }
    }
    step(1);
  }

  void step(int direction) {
    if (dirty) {
      if (!db.path().equals(s.getVocabularyPath())) {
        start();
        return;
      }
      rebuild();
      if (pool.isEmpty() && !db.opt.review.isEmpty()) {
        start();
        return;
      }
    }
    blanks = null;
    advance = false;
    if (direction < 0) {
      if (pos <= 0) return;
      current = history.get(--pos);
    } else {
      while (pos + 1 < history.size() && !pool.contains(history.get(pos + 1)))
        history.remove(pos + 1);
      if (pos + 1 < history.size()) current = history.get(++pos);
      else {
        int i = cursor == null ? -1 : cursor.next();
        if (i < 0) {
          finished = true;
          current = null;
          overlay.showPlaybackFinished();
          tools.hide();
          return;
        }
        current = pool.get(i);
        if (history.size() >= 300) history.remove(0);
        history.add(current);
        pos = history.size() - 1;
        s.setPlaybackProgress(cursor.snapshot());
        prefs.save(s);
        prefs.savePlaybackProgress(s, s.getVocabularyPath());
        records.run();
      }
    }
    finished = false;
    overlay.updateCurrentWord(current.entry);
    paint();
    schedule();
  }

  void stop() {
    timer.stop();
    poll.stop();
    toast.stop();
    tools.hide();
  }
}
