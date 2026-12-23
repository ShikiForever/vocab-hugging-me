package me.englishhugging.desktop.settings;

import static me.englishhugging.desktop.Learning.*;

import java.nio.file.*;
import java.time.*;
import java.util.*;
import java.util.function.*;
import java.util.stream.*;
import javafx.animation.PauseTransition;
import javafx.application.Platform;
import javafx.beans.property.ReadOnlyStringWrapper;
import javafx.collections.*;
import javafx.geometry.*;
import javafx.scene.*;
import javafx.scene.control.*;
import javafx.scene.layout.*;
import javafx.stage.*;
import javafx.util.Duration;
import me.englishhugging.desktop.*;

public final class LibraryUI {
  final Stage owner;
  final Label playing = new Label();
  Runnable revert;
  long revision;
  final List<Button> notices = new ArrayList<>();
  final PauseTransition hide = new PauseTransition(Duration.seconds(3));

  void hideNotice() {
    revert = null;
    for (Button b : notices) {
      b.setVisible(false);
      b.setManaged(false);
    }
  }

  Button notice() {
    Button b =
        btn(
            "撤销",
            () -> {
              if (revert != null) revert.run();
              hideNotice();
            });
    b.setStyle("-fx-text-fill:#1559ad;-fx-background-color:#e3efff;");
    notices.add(b);
    hideNotice();
    return b;
  }

  void change(Collection<Term> words, Consumer<Learning.Mark> op) {
    revert = db.edit(words, op);
    revision = db.revision;
    for (Button b : notices) {
      b.setVisible(true);
      b.setManaged(true);
    }
    hide.setOnFinished(e -> hideNotice());
    hide.playFromStart();
  }

  final ListView<String> folders = new ListView<>();
  final ComboBox<String> book = new ComboBox<>();
  final Browser library, stars, learned;
  boolean updating;
  static final String ANY = "全部词库";

  public LibraryUI(Stage owner) {
    this.owner = owner;
    library = new Browser(0);
    stars = new Browser(1);
    learned = new Browser(2);
    book.setPrefWidth(176);
    book.setOnAction(
        e -> {
          if (!updating) {
            library.scope.getSelectionModel().selectFirst();
            library.render();
          }
        });
    folders
        .getSelectionModel()
        .selectedItemProperty()
        .addListener(
            (o, a, b) -> {
              if (!updating) stars.render();
            });
    db.listeners.add(this::refresh);
    refresh();
    if (!db.warning.isEmpty()) Platform.runLater(() -> warn(db.warning));
  }

  static Button btn(String title, Runnable task) {
    Button b = new Button(title);
    b.setOnAction(e -> task.run());
    b.setMinWidth(Region.USE_PREF_SIZE);
    return b;
  }

  static Button primary(String title, Runnable task) {
    Button b = btn(title, task);
    b.getStyleClass().add("accent");
    return b;
  }

  static HBox line(Node... nodes) {
    HBox box = new HBox(8, nodes);
    box.setAlignment(Pos.CENTER_LEFT);
    return box;
  }

  static Region spacer() {
    Region r = new Region();
    HBox.setHgrow(r, Priority.ALWAYS);
    return r;
  }

  static VBox pane(Node... nodes) {
    VBox v = new VBox(10, nodes);
    v.setPadding(new Insets(12, 8, 4, 8));
    return v;
  }

  static Label title(String text) {
    Label l = new Label(text);
    l.getStyleClass().add("settings-card-title");
    return l;
  }

  static MenuItem action(String title, Runnable r) {
    MenuItem i = new MenuItem(title);
    i.setOnAction(e -> r.run());
    return i;
  }

  void warn(String msg) {
    Alert a = new Alert(Alert.AlertType.INFORMATION, msg);
    a.initOwner(owner);
    a.setTitle("English Hugging Me Plus");
    a.setHeaderText(null);
    a.showAndWait();
  }

  boolean yes(String msg) {
    Alert a = new Alert(Alert.AlertType.CONFIRMATION, msg);
    a.setHeaderText(null);
    a.initOwner(owner);
    return a.showAndWait().orElse(ButtonType.CANCEL) == ButtonType.OK;
  }

  static void reset(ComboBox<String> c, List<String> options, String fallback) {
    String selected = c.getValue();
    if (!c.getItems().equals(options)) c.getItems().setAll(options);
    c.setValue(options.contains(selected) ? selected : fallback);
  }

  public void refresh() {
    if (revision != db.revision) hideNotice();
    updating = true;
    var books = new ArrayList<>(db.books.keySet());
    reset(book, books, db.opt.sources.get(0));
    books.add(0, ANY);
    for (Browser b : List.of(stars, learned)) reset(b.scope, books, ANY);
    String folder = folders.getSelectionModel().getSelectedItem();
    var names = new ArrayList<>(db.opt.folders);
    names.add(0, ALL);
    if (!names.equals(folders.getItems())) folders.getItems().setAll(names);
    folders.getSelectionModel().select(names.contains(folder) ? folder : ALL);
    updating = false;
    playing.setText("正在播放   " + db.title());
    playing.setTooltip(new Tooltip(db.title()));
    library.render();
    stars.render();
    learned.render();
  }

  public Node general(Node original) {
    CheckBox hover = new CheckBox("悬停暂停"),
        tools = new CheckBox("悬停显示操作按钮"),
        skip = new CheckBox("跳过已学单词");
    hover.setSelected(db.opt.pause);
    tools.setSelected(db.opt.buttons);
    skip.setSelected(db.opt.skip);
    for (CheckBox b : List.of(hover, tools, skip))
      b.setOnAction(
          e -> {
            db.opt.pause = hover.isSelected();
            db.opt.buttons = tools.isSelected();
            db.opt.skip = skip.isSelected();
            db.save();
            db.changed.run();
          });
    HBox bar = line(title("悬浮与学习"), hover, tools, skip);
    bar.setSpacing(22);
    bar.setPadding(new Insets(12, 18, 4, 18));
    VBox.setVgrow(original, Priority.ALWAYS);
    return new VBox(bar, original);
  }

  void start(List<String> sources, String review) {
    if (review.isEmpty() && sources.isEmpty()) {
      warn("请至少选择一个词库");
      return;
    }
    if (!review.isEmpty()
        && db.marked(review).stream()
            .noneMatch(t -> review.equals(DONE) || db.opt.include || !db.matches(t, DONE))) {
      warn("没有可复习的单词，请检查收藏夹和「包含已学」选项。");
      return;
    }
    if (review.isEmpty()) db.opt.sources = new ArrayList<>(sources);
    db.opt.review = review;
    db.save();
    db.play.run();
    refresh();
  }

  void mix() {
    Dialog<ButtonType> dlg = new Dialog<>();
    dlg.setTitle("混合播放");
    dlg.setHeaderText("勾选词库，重复单词只播放一次");
    dlg.initOwner(owner);
    VBox v = new VBox(9);
    v.setPadding(new Insets(12));
    List<CheckBox> boxes = new ArrayList<>();
    db.books.forEach(
        (name, list) -> {
          CheckBox box = new CheckBox(name + "    ·    " + list.size() + " 词");
          box.setUserData(name);
          boxes.add(box);
          box.setSelected(db.opt.sources.contains(name));
          v.getChildren().add(box);
        });
    ScrollPane scroll = new ScrollPane(v);
    scroll.setPrefViewportHeight(390);
    scroll.setPrefViewportWidth(360);
    dlg.getDialogPane().setContent(scroll);
    dlg.getDialogPane().getButtonTypes().addAll(ButtonType.OK, ButtonType.CANCEL);
    if (dlg.showAndWait().orElse(ButtonType.CANCEL) == ButtonType.OK)
      start(
          boxes.stream().filter(CheckBox::isSelected).map(b -> (String) b.getUserData()).toList(),
          "");
  }

  void manage(String mode) {
    try {
      String current = book.getValue();
      String path = db.paths.get(current);
      if (mode.equals("移除") || mode.equals("更新")) {
        if (path == null || !Path.of(path).getParent().equals(DIR)) {
          warn("内置英语词库和自定义词汇不能在这里替换或移除。");
          return;
        }
      }
      String target = null;
      if (mode.equals("移除")) {
        if (!yes("从 Plus 移除 " + current + "？收藏和已学状态将保留。")) return;
        Path archive = HOME.resolve("removed");
        Files.createDirectories(archive);
        Files.move(
            Path.of(path),
            archive.resolve(System.currentTimeMillis() + "-" + Path.of(path).getFileName()));
      } else if (!mode.equals("重新加载")) {
        FileChooser chooser = new FileChooser();
        chooser.setTitle(mode + " JSON 词库");
        chooser.getExtensionFilters().add(new FileChooser.ExtensionFilter("JSON 词库", "*.json"));
        var file = chooser.showOpenDialog(owner);
        if (file == null) return;
        Path dest = mode.equals("更新") ? Path.of(path) : DIR.resolve(file.getName());
        if (Files.exists(dest) && !yes("替换 Plus 中的 " + dest.getFileName() + "？")) return;
        db.install(file.toPath(), dest);
        target = dest.getFileName().toString().replaceFirst("(?i)\\.json$", "");
      }
      db.loadBooks();
      db.save();
      refresh();
      db.play.run();
      if (target != null) book.setValue(target);
      if (!db.warning.isEmpty()) warn(db.warning);
    } catch (Exception ex) {
      warn("词库操作失败，请检查文件格式。\n" + ex.getMessage());
    }
  }

  public Node library() {
    MenuButton more = new MenuButton("管理");
    for (String op : List.of("更新", "重新加载", "移除")) more.getItems().add(action(op, () -> manage(op)));
    playing.setMaxWidth(260);
    playing.setStyle("-fx-text-fill:#2362a6;");
    HBox top =
        line(
            title("浏览"),
            book,
            primary("开始播放", () -> start(List.of(book.getValue()), "")),
            btn("混合播放", this::mix),
            btn("导入", () -> manage("导入")),
            more,
            spacer(),
            playing);
    VBox.setVgrow(library.root, Priority.ALWAYS);
    return pane(top, library.root);
  }

  String folder() {
    String f = folders.getSelectionModel().getSelectedItem();
    return f == null ? ALL : f;
  }

  void folderEdit(int mode) {
    String old = mode == 0 ? null : folder();
    if (ALL.equals(old) || DEFAULT.equals(old)) {
      warn("请选择自己创建的收藏夹");
      return;
    }
    try {
      if (mode == 2) {
        CheckBox keep = new CheckBox("将其中的单词加入默认收藏夹");
        keep.setSelected(true);
        Alert a = new Alert(Alert.AlertType.CONFIRMATION);
        a.initOwner(owner);
        a.setHeaderText("删除「" + old + "」？");
        a.getDialogPane().setContent(keep);
        if (a.showAndWait().orElse(ButtonType.CANCEL) == ButtonType.OK)
          db.folder(old, null, keep.isSelected());
      } else {
        TextInputDialog d = new TextInputDialog(old == null ? "" : old);
        d.initOwner(owner);
        d.setTitle("收藏夹");
        d.setHeaderText(old == null ? "新建收藏夹" : "重命名收藏夹");
        d.showAndWait()
            .ifPresent(
                n -> {
                  db.folder(old, n.strip(), false);
                  folders.getSelectionModel().select(n.strip());
                });
      }
    } catch (Exception ex) {
      warn(ex.getMessage());
    }
  }

  public Node collections() {
    VBox side =
        pane(
            title("收藏夹"),
            folders,
            btn("＋ 新建收藏夹", () -> folderEdit(0)),
            line(btn("重命名", () -> folderEdit(1)), btn("删除", () -> folderEdit(2))));
    VBox.setVgrow(folders, Priority.ALWAYS);
    side.setPrefWidth(168);
    side.setMinWidth(158);
    HBox.setHgrow(stars.root, Priority.ALWAYS);
    HBox split = line(side, stars.root);
    TabPane tabs = new TabPane(new Tab("收藏夹", split), new Tab("已学", learned.root));
    tabs.setTabClosingPolicy(TabPane.TabClosingPolicy.UNAVAILABLE);
    return tabs;
  }

  public void customChanged() {
    try {
      db.loadBooks();
      refresh();
      if (db.opt.sources.contains("自定义词汇") || !db.opt.review.isEmpty()) db.play.run();
    } catch (Exception e) {
      warn(e.getMessage());
    }
  }

  final class Browser {
    final int kind;
    final VBox root = new VBox(10);
    final TextField search = new TextField();
    final ComboBox<String> scope = new ComboBox<>(), status = new ComboBox<>();
    final CheckBox phrase = new CheckBox("包含例句"),
        include = new CheckBox("包含已学"),
        all = new CheckBox();
    final DatePicker date = new DatePicker();
    final TableView<Term> table = new TableView<>();
    final Set<String> checked = new HashSet<>();
    final Label count = new Label(), detail = new Label();
    final TableColumn<Term, String> reading;
    final TableColumn<Term, Long> stamp = new TableColumn<>();
    final PauseTransition delay = new PauseTransition(Duration.millis(180));

    Browser(int mode) {
      kind = mode;
      root.setPadding(new Insets(10, 4, 2, 4));
      root.setMinWidth(0);
      search.setPromptText("搜索单词、假名、罗马音或释义");
      search.setMinWidth(130);
      HBox.setHgrow(search, Priority.ALWAYS);
      scope.setPrefWidth(143);
      if (kind == 0) {
        scope.getItems().addAll("当前词库", "全部日语词库", "全部英语词库", ANY);
        scope.getSelectionModel().selectFirst();
      }
      status.getItems().addAll("全部状态", "已收藏", "未收藏", "已学", "未学");
      status.getSelectionModel().selectFirst();
      status.setPrefWidth(106);
      date.setPromptText(kind == 1 ? "收藏日期" : "学习日期");
      date.setPrefWidth(146);
      date.setEditable(false);
      HBox filter = line(search, scope, status, phrase);
      root.getChildren().add(filter);
      if (kind != 0) {
        HBox row = line(date, btn("清除日期", () -> date.setValue(null)), spacer());
        if (kind == 1) {
          include.setSelected(db.opt.include);
          include.setOnAction(
              e -> {
                db.opt.include = include.isSelected();
                db.save();
                db.changed.run();
              });
          row.getChildren().add(include);
        }
        row.getChildren().add(primary("开始复习", () -> start(List.of(), kind == 1 ? folder() : DONE)));
        root.getChildren().add(row);
      }
      table.setColumnResizePolicy(TableView.CONSTRAINED_RESIZE_POLICY_FLEX_LAST_COLUMN);
      table.setPlaceholder(
          new Label(kind == 0 ? "没有匹配的单词" : kind == 1 ? "暂无符合条件的收藏" : "暂无符合条件的已学单词"));
      table.setFixedCellSize(37);
      table.setPrefHeight(300);
      table.setMinHeight(110);
      table.getSelectionModel().setSelectionMode(SelectionMode.MULTIPLE);
      flag(0);
      col("单词", 150, t -> t.head);
      reading = col("读音", 170, t -> t.reading);
      col("词性", 78, t -> t.pos);
      col("释义", 212, t -> t.meaning);
      col("来源", 116, t -> t.source);
      if (kind != 0) {
        stamp.setText(kind == 1 ? "收藏时间" : "学习时间");
        stamp.setPrefWidth(112);
        stamp.setCellValueFactory(
            r -> new javafx.beans.property.ReadOnlyObjectWrapper<>(when(r.getValue())));
        stamp.setCellFactory(
            c ->
                new TableCell<>() {
                  protected void updateItem(Long v, boolean empty) {
                    super.updateItem(v, empty);
                    setText(empty || v == null ? "" : local(v).toString());
                  }
                });
        table.getColumns().add(stamp);
      }
      flag(1);
      flag(2);
      all.setOnAction(
          e -> {
            boolean on = all.isSelected();
            checked.clear();
            if (on) table.getItems().forEach(t -> checked.add(t.key));
            table.refresh();
            counts(false);
          });
      table.setRowFactory(
          t -> {
            var row = new TableRow<Term>();
            row.setOnMouseClicked(
                e -> {
                  if (!row.isEmpty() && e.getClickCount() == 2) show(row.getItem());
                });
            return row;
          });
      detail.setWrapText(true);
      detail.setMaxWidth(Double.MAX_VALUE);
      detail.setPadding(new Insets(8, 12, 8, 12));
      ScrollPane scroll = new ScrollPane(detail);
      scroll.setFitToWidth(true);
      scroll.setPrefViewportHeight(87);
      scroll.setMinHeight(58);
      TitledPane info = new TitledPane("单词详情", scroll);
      info.setAnimated(false);
      info.setExpanded(true);
      table
          .getSelectionModel()
          .selectedItemProperty()
          .addListener(
              (o, a, t) -> detail.setText(t == null ? "单击查看释义与例句，双击打开独立窗口。" : describe(t)));
      HBox actions = line(count, notice(), spacer(), btn("加入收藏夹", () -> batch("加入")));
      if (kind == 1)
        actions.getChildren().addAll(btn("移动到", () -> batch("移动")), btn("移除", () -> batch("移除")));
      if (kind != 2) actions.getChildren().add(btn("标记已学", () -> batch("已学")));
      actions.getChildren().add(btn("恢复循环", () -> batch("恢复")));
      root.getChildren().addAll(table, actions, info);
      VBox.setVgrow(table, Priority.ALWAYS);
      delay.setOnFinished(e -> render());
      search.textProperty().addListener((o, a, b) -> delay.playFromStart());
      scope.setOnAction(e -> render());
      status.setOnAction(e -> render());
      phrase.setOnAction(e -> render());
      date.valueProperty().addListener((o, a, b) -> render());
    }

    long when(Term t) {
      return db.date(t, kind == 1 ? folder() : DONE);
    }

    LocalDate local(long ms) {
      return Instant.ofEpochMilli(ms).atZone(ZoneId.systemDefault()).toLocalDate();
    }

    TableColumn<Term, String> col(String label, int width, Function<Term, String> func) {
      TableColumn<Term, String> c = new TableColumn<>(label);
      c.setPrefWidth(width);
      c.setMinWidth(55);
      c.setCellValueFactory(r -> new ReadOnlyStringWrapper(func.apply(r.getValue())));
      table.getColumns().add(c);
      return c;
    }

    void flag(int type) {
      TableColumn<Term, String> c =
          col(type == 0 ? "" : type == 1 ? "收藏" : "已学", type == 0 ? 42 : 58, t -> t.key);
      c.setMinWidth(type == 0 ? 42 : 56);
      c.setMaxWidth(type == 0 ? 42 : 58);
      c.setSortable(false);
      if (type == 0) c.setGraphic(all);
      c.setCellFactory(
          column ->
              new TableCell<>() {
                final CheckBox box = new CheckBox();
                final Button button = new Button();

                {
                  setAlignment(Pos.CENTER);
                  button.setFocusTraversable(false);
                  box.setOnAction(
                      e -> {
                        String id = getItem();
                        if (box.isSelected()) checked.add(id);
                        else checked.remove(id);
                        counts(false);
                      });
                  button.setOnAction(
                      e -> {
                        Term t = getTableRow().getItem();
                        if (type == 2)
                          change(
                              List.of(t),
                              m -> m.learned = m.learned == 0 ? System.currentTimeMillis() : 0);
                        else if (db.matches(t, ALL) && db.marks.get(t.key).stars.size() > 1)
                          menu(t, button);
                        else
                          change(
                              List.of(t),
                              m -> {
                                if (m.stars.isEmpty())
                                  m.stars.put(DEFAULT, System.currentTimeMillis());
                                else m.stars.clear();
                              });
                      });
                  button.setOnContextMenuRequested(
                      e -> {
                        if (type == 1) menu(getTableRow().getItem(), button);
                      });
                }

                protected void updateItem(String id, boolean empty) {
                  super.updateItem(id, empty);
                  if (empty || id == null) {
                    setGraphic(null);
                    return;
                  }
                  if (type == 0) {
                    box.setSelected(checked.contains(id));
                    setGraphic(box);
                    return;
                  }
                  var m = db.marks.get(id);
                  boolean on = m != null && (type == 1 ? !m.stars.isEmpty() : m.learned > 0);
                  button.setText(type == 1 ? (on ? "★" : "☆") : (on ? "✓" : "□"));
                  button.setStyle(
                      "-fx-background-color:transparent;-fx-cursor:hand;-fx-font-size:17;-fx-padding:0"
                          + " 4;-fx-text-fill:"
                          + (on ? (type == 1 ? "#d58b00" : "#12814d") : "#8492a7")
                          + ";");
                  button.setAccessibleText(type == 1 ? "收藏" : "已学");
                  setGraphic(button);
                }
              });
    }

    void menu(Term t, Button b) {
      ContextMenu cm = new ContextMenu();
      for (String f : db.opt.folders) {
        CheckMenuItem item = new CheckMenuItem(f);
        item.setSelected(db.matches(t, f));
        item.setOnAction(
            e ->
                change(
                    List.of(t),
                    m -> {
                      if (item.isSelected()) m.stars.put(f, System.currentTimeMillis());
                      else m.stars.remove(f);
                    }));
        cm.getItems().add(item);
      }
      cm.getItems().add(action("＋ 新建收藏夹", () -> folderEdit(0)));
      cm.show(b, Side.BOTTOM, 0, 0);
    }

    String describe(Term t) {
      StringBuilder b = new StringBuilder(t.entry.word() + "    ·    " + t.source);
      if (db.matches(t, ALL)) b.append("    ★ ").append(db.folders(t));
      if (db.matches(t, DONE)) b.append("    ✓ 已学");
      for (var tr : t.entry.translations())
        b.append("\n").append(tr.type() == null ? "" : tr.type() + "   ").append(tr.translation());
      for (var p : t.entry.phrases())
        b.append("\n")
            .append(p.phrase())
            .append("    ")
            .append(p.translation() == null ? "" : p.translation());
      return b.toString();
    }

    void show(Term t) {
      Stage win = new Stage();
      win.setTitle(t.head + " · 单词详情");
      win.initOwner(owner);
      TextArea text = new TextArea(describe(t));
      text.setEditable(false);
      text.setWrapText(true);
      text.setStyle("-fx-font-size:16;-fx-font-family:'Microsoft YaHei UI';");
      win.setScene(new Scene(text, 580, 360));
      win.show();
    }

    void batch(String op) {
      List<Term> items =
          checked.isEmpty()
              ? new ArrayList<>(table.getSelectionModel().getSelectedItems())
              : table.getItems().stream().filter(t -> checked.contains(t.key)).toList();
      if (items.isEmpty()) {
        warn("请先勾选或选中单词");
        return;
      }
      String from = folder();
      if (op.equals("加入") || op.equals("移动")) {
        ChoiceDialog<String> d = new ChoiceDialog<>(DEFAULT, db.opt.folders);
        d.initOwner(owner);
        d.setTitle("收藏夹");
        d.setHeaderText("将 " + items.size() + " 个单词" + op + "到收藏夹");
        d.showAndWait()
            .ifPresent(
                dest ->
                    change(
                        items,
                        m -> {
                          if (op.equals("移动")) {
                            if (from.equals(ALL)) m.stars.clear();
                            else m.stars.remove(from);
                          }
                          m.stars.putIfAbsent(dest, System.currentTimeMillis());
                        }));
      } else if (op.equals("移除")) {
        if (yes("从「" + from + "」移除 " + items.size() + " 个单词？"))
          change(
              items,
              m -> {
                if (from.equals(ALL)) m.stars.clear();
                else m.stars.remove(from);
              });
      } else change(items, m -> m.learned = op.equals("已学") ? System.currentTimeMillis() : 0);
    }

    String lastQuery = "";
    boolean suggestion;

    void counts(boolean near) {
      if (near) suggestion = true;
      count.setText(
          (suggestion ? "相近词 · " : "")
              + table.getItems().size()
              + " 词"
              + (checked.isEmpty() ? "" : "  /  已选 " + checked.size()));
      all.setSelected(!checked.isEmpty() && checked.size() == table.getItems().size());
      all.setIndeterminate(!checked.isEmpty() && !all.isSelected());
    }

    void render() {
      if (updating || book.getValue() == null) return;
      String value = scope.getValue(), q = Term.norm(search.getText());
      var selected = table.getSelectionModel().getSelectedItem();
      List<Term> base;
      if (kind == 0)
        base =
            scope.getSelectionModel().getSelectedIndex() <= 0
                ? db.books.getOrDefault(book.getValue(), List.of())
                : db.all();
      else base = db.marked(kind == 1 ? folder() : DONE);
      List<Term> result = new ArrayList<>(), near = new ArrayList<>();
      List<List<Term>> buckets = new ArrayList<>();
      for (int i = 0; i < 6; i++) buckets.add(new ArrayList<>());
      boolean jp = false;
      for (Term t : base) {
        if (kind != 0
            && !ANY.equals(value)
            && value != null
            && !Arrays.asList(t.source.split(" / ")).contains(value)) continue;
        if (kind == 0
            && ("全部日语词库".equals(value) && !t.japanese
                || "全部英语词库".equals(value) && !t.key.startsWith("en:"))) continue;
        jp |= t.japanese;
        if (kind != 0 && date.getValue() != null && !date.getValue().equals(local(when(t))))
          continue;
        if (!switch (status.getSelectionModel().getSelectedIndex()) {
          case 1 -> db.matches(t, ALL);
          case 2 -> !db.matches(t, ALL);
          case 3 -> db.matches(t, DONE);
          case 4 -> !db.matches(t, DONE);
          default -> true;
        }) continue;
        int rank = t.rank(q, phrase.isSelected());
        if (rank >= 0) buckets.get(rank).add(t);
        else if (t.near(q)) near.add(t);
      }
      buckets.forEach(result::addAll);
      suggestion = result.isEmpty() && !near.isEmpty();
      if (suggestion) result.addAll(near);
      checked.clear();
      reading.setVisible(jp);
      if (q.isEmpty() && !lastQuery.isEmpty()) table.getSortOrder().clear();
      lastQuery = q;
      table.setItems(FXCollections.observableArrayList(result));
      table.refresh();
      table.sort();
      if (selected != null && result.contains(selected)) table.getSelectionModel().select(selected);
      else if (!result.isEmpty()) {
        table.getSelectionModel().selectFirst();
        table.scrollTo(0);
      } else detail.setText("");
      if (!table.getSelectionModel().isEmpty())
        detail.setText(describe(table.getSelectionModel().getSelectedItem()));
      counts(suggestion);
    }
  }
}
