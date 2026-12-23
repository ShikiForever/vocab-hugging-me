package me.englishhugging.desktop.settings;

import javafx.fxml.FXML;
import javafx.geometry.Pos;
import javafx.scene.Node;
import javafx.scene.control.*;
import javafx.scene.control.ColorPicker;
import javafx.scene.control.Spinner;
import javafx.scene.layout.*;
import javafx.scene.paint.Color;
import me.englishhugging.core.settings.AppSettings;
import me.englishhugging.desktop.Learning;
import me.englishhugging.desktop.overlay.DesktopOverlayController;
import me.englishhugging.desktop.ui.DesktopUi;

/**
 * 桌面端“外观设置”页面，负责调节单词颜色和字号大小。
 *
 * <p>用户在界面上修改任意颜色或字号后，会自动保存并实时刷新桌面悬浮窗。
 */
final class AppearanceSettingsTab {
  /** 应用配置 */
  private final AppSettings settings;

  /** 配置存储 */
  private final DesktopSettingsStore settingsStore;

  /** 桌面悬浮窗，用于在修改外观后实时刷新界面 */
  private final DesktopOverlayController overlayController;

  /** 单词颜色选择框 */
  @FXML private HBox styles, glassSettings;

  private final CheckBox white = new CheckBox("纯白文字");
  private final CheckBox frost = new CheckBox("轻度柔化");
  private final CheckBox snow = new CheckBox("动态飘雪");
  private final Slider density = new Slider(0, 70, 12);
  private Runnable refreshPreview = () -> {};

  private void styleControls() {
    var opt = Learning.db.opt;
    glassSettings.setDisable(!opt.glass);
    for (ColorPicker cp : java.util.List.of(wordColor, typeColor, translationColor, phraseColor))
      cp.setDisable(opt.glass && opt.whiteGlass);
  }

  private void setupGlass() {
    var opt = Learning.db.opt;
    white.setSelected(opt.whiteGlass);
    frost.setSelected(opt.frost);
    snow.setSelected(opt.snow);
    density.setValue(opt.tint);
    density.setPrefWidth(150);
    Label percent = new Label();
    percent.setMinWidth(42);
    percent.textProperty().bind(density.valueProperty().asString("%.0f%%"));
    glassSettings.getChildren().addAll(new Label("玻璃深浅"), density, percent, frost, snow, white);
    density
        .valueProperty()
        .addListener(
            (o, a, b) -> {
              opt.tint = (int) Math.round(b.doubleValue());
              overlayController.tintChanged();
              refreshPreview.run();
              if (!density.isValueChanging()) Learning.db.save();
            });
    density
        .valueChangingProperty()
        .addListener(
            (o, a, b) -> {
              if (!b) Learning.db.save();
            });
    white.setOnAction(
        e -> {
          opt.whiteGlass = white.isSelected();
          styleControls();
          refreshPreview.run();
          Learning.db.save();
          overlayController.applyGlass(opt.glass);
        });
    frost.setOnAction(
        e -> {
          opt.frost = frost.isSelected();
          refreshPreview.run();
          Learning.db.save();
          overlayController.applyGlass(opt.glass);
        });
    snow.setOnAction(
        e -> {
          opt.snow = snow.isSelected();
          refreshPreview.run();
          Learning.db.save();
          overlayController.applyGlass(opt.glass);
        });
    styleControls();
    refreshPreview.run();
  }

  private final ToggleGroup group = new ToggleGroup();

  private static int[] makePreviewBackdrop(int w, int h) {
    int[] buf = new int[w * h];
    for (int y = 0; y < h; y++) {
      double v = (double) y / Math.max(1, h - 1);
      for (int x = 0; x < w; x++) {
        double u = (double) x / Math.max(1, w - 1);
        double r, g, b;
        if (u < 0.56) {
          // Cool sky fading into warm amber horizon (mirrors reference scene mood).
          double sky = Math.min(1.0, v * 1.15);
          double hGlow = Math.exp(-Math.pow((v - 0.72) / 0.24, 2.0)) * (1.0 - Math.abs(u - 0.26));
          r = 0.42 + 0.24 * sky + 0.42 * hGlow;
          g = 0.46 + 0.16 * sky + 0.18 * hGlow;
          b = 0.52 + 0.04 * sky - 0.18 * hGlow;
        } else {
          // Crisp diagonal teal-dark pattern to clearly showcase edge refraction.
          double stripe = Math.sin((u * 18.0 + v * 11.0)) * 0.5 + 0.5;
          r = 0.08 + 0.12 * stripe;
          g = 0.24 + 0.48 * stripe;
          b = 0.26 + 0.44 * stripe;
        }
        int ir = Math.min(255, Math.max(0, (int) Math.round(r * 255)));
        int ig = Math.min(255, Math.max(0, (int) Math.round(g * 255)));
        int ib = Math.min(255, Math.max(0, (int) Math.round(b * 255)));
        buf[y * w + x] = (0xFF << 24) | (ir << 16) | (ig << 8) | ib;
      }
    }
    return buf;
  }

  private ToggleButton choice(boolean glass) {
    String name = glass ? "液态玻璃" : "经典黑色遮罩";
    var button = new ToggleButton();
    button.setToggleGroup(group);
    button.setAccessibleText(name);
    button.setUserData(glass);
    var art = new StackPane();
    art.setPrefSize(246, 98);
    art.setMinSize(246, 98);
    art.setMaxSize(246, 98);
    var bgClip = new javafx.scene.shape.Rectangle(246, 98);
    bgClip.setArcWidth(22);
    bgClip.setArcHeight(22);
    art.setClip(bgClip);

    int artW = 246, artH = 98;
    int[] backdrop = makePreviewBackdrop(artW, artH);
    var bgImg = new javafx.scene.image.WritableImage(artW, artH);
    bgImg
        .getPixelWriter()
        .setPixels(0, 0, artW, artH, javafx.scene.image.PixelFormat.getIntArgbInstance(), backdrop, 0, artW);
    var bgView = new javafx.scene.image.ImageView(bgImg);
    art.getChildren().add(bgView);

    Label word = new Label("木漏れ日");
    word.setStyle("-fx-text-fill:white;-fx-font-size:18;-fx-font-weight:bold;");
    Label def = new Label("从树叶间洒下的阳光");
    def.setStyle("-fx-text-fill:#fff3bd;-fx-font-size:12;");
    VBox sample = new VBox(1, word, def);
    int cardW = 192, cardH = 68;
    int cardX = (artW - cardW) / 2;
    int cardY = (artH - cardH) / 2;
    sample.setMaxSize(cardW, cardH);
    sample.setPrefSize(cardW, cardH);
    sample.setAlignment(Pos.CENTER_LEFT);
    if (glass) {
      sample.setStyle("-fx-padding:10 18 6 18;");
      var glassLayer = new javafx.scene.image.ImageView();
      glassLayer.setManaged(false);
      glassLayer.setLayoutX(cardX);
      glassLayer.setLayoutY(cardY);
      var frostLayer = new javafx.scene.canvas.Canvas(cardW, cardH);
      frostLayer.setManaged(false);
      frostLayer.setLayoutX(cardX);
      frostLayer.setLayoutY(cardY);
      var snowLayer = new javafx.scene.canvas.Canvas(cardW, cardH);
      snowLayer.setManaged(false);
      snowLayer.setLayoutX(cardX);
      snowLayer.setLayoutY(cardY);
      int[] crop = new int[cardW * cardH];
      for (int y = 0; y < cardH; y++) {
        System.arraycopy(backdrop, (cardY + y) * artW + cardX, crop, y * cardW, cardW);
      }
      refreshPreview =
          () -> {
            var opt = Learning.db.opt;
            var img =
                me.englishhugging.desktop.overlay.LiquidGlass.renderPreview(
                    crop, cardW, cardH, 0.56, opt.frost, opt.tint / 100.0, opt.snow);
            glassLayer.setImage(img);
            me.englishhugging.desktop.overlay.LiquidGlass.drawFrostOverlay(
                frostLayer, cardW, cardH, opt.snow);
            snowLayer.setVisible(opt.snow);
            if (opt.snow) {
              me.englishhugging.desktop.overlay.LiquidGlass.drawSnowSnapshot(
                  snowLayer, cardW, cardH, 0.0);
            }
            String subColor = opt.whiteGlass ? "white" : settings.getTranslationColor();
            def.setStyle("-fx-text-fill:" + subColor + ";-fx-font-size:12;");
          };
      refreshPreview.run();
      word.setEffect(new javafx.scene.effect.DropShadow(5, 0, 1, Color.rgb(6, 8, 12, 0.72)));
      def.setEffect(new javafx.scene.effect.DropShadow(5, 0, 1, Color.rgb(6, 8, 12, 0.72)));
      art.getChildren().addAll(glassLayer, frostLayer, snowLayer);
    } else {
      sample.setStyle(
          "-fx-padding:6 18;-fx-background-radius:11;-fx-background-color:rgba(0,0,0,.58);");
    }
    art.getChildren().add(sample);
    var label = new Label(name);
    label.setStyle("-fx-font-size:14;-fx-font-weight:bold;");
    var state = new Label("✓ 已选");
    state.setStyle("-fx-text-fill:#176ac2;-fx-font-size:12;");
    state.visibleProperty().bind(button.selectedProperty());
    var space = new Region();
    HBox.setHgrow(space, Priority.ALWAYS);
    HBox footer = new HBox(label, space, state);
    footer.setAlignment(Pos.CENTER_LEFT);
    VBox content = new VBox(8, art, footer);
    content.setMouseTransparent(true);
    button.setGraphic(content);
    button.setSelected(Learning.db.opt.glass == glass);
    Runnable style =
        () ->
            button.setStyle(
                "-fx-cursor:hand;-fx-padding:8;-fx-border-radius:15;-fx-background-radius:15;-fx-border-width:1.5;"
                    + (button.isSelected()
                        ? "-fx-background-color:#f0f7ff;-fx-border-color:#2485ec;"
                        : "-fx-background-color:white;-fx-border-color:#dce3ed;"));
    button.selectedProperty().addListener(o -> style.run());
    style.run();
    button.setOnAction(
        e -> {
          button.setSelected(true);
          Learning.db.opt.glass = glass;
          styleControls();
          Learning.db.save();
          overlayController.applyGlass(glass);
        });
    return button;
  }

  @FXML private ColorPicker wordColor;

  /** 词性颜色选择框 */
  @FXML private ColorPicker typeColor;

  /** 中文释义颜色选择框 */
  @FXML private ColorPicker translationColor;

  /** 例句短语颜色选择框 */
  @FXML private ColorPicker phraseColor;

  /** 单词字号微调框（像素） */
  @FXML private Spinner<Integer> wordFontSize;

  /** 释义与短语字号微调框（像素） */
  @FXML private Spinner<Integer> detailFontSize;

  /**
   * 创建外观设置页面。
   *
   * @param settings 应用配置
   * @param settingsStore 配置存储
   * @param overlayController 桌面悬浮窗
   */
  AppearanceSettingsTab(
      AppSettings settings,
      DesktopSettingsStore settingsStore,
      DesktopOverlayController overlayController) {
    this.settings = settings;
    this.settingsStore = settingsStore;
    this.overlayController = overlayController;
  }

  /**
   * 加载外观设置界面。
   *
   * @return 外观设置界面的根节点
   */
  Node createContent() {
    return DesktopUi.loadFxml("/fxml/appearance-settings.fxml", this);
  }

  /** 初始化界面控件，填充当前设置值并绑定修改事件。 */
  @FXML
  private void initialize() {
    styles.getChildren().addAll(choice(true), choice(false));
    setupGlass();
    // 填充当前设置的值
    this.wordColor.setValue(Color.web(this.settings.getWordColor()));
    this.typeColor.setValue(Color.web(this.settings.getTypeColor()));
    this.translationColor.setValue(Color.web(this.settings.getTranslationColor()));
    this.phraseColor.setValue(Color.web(this.settings.getPhraseColor()));
    this.wordFontSize.getValueFactory().setValue(this.settings.getWordFontSize());
    this.detailFontSize.getValueFactory().setValue(this.settings.getDetailFontSize());

    // 颜色修改后立即保存并刷新悬浮窗
    this.wordColor.setOnAction(
        event -> {
          this.settings.setWordColor(toHex(this.wordColor.getValue()));
          save();
        });
    this.typeColor.setOnAction(
        event -> {
          this.settings.setTypeColor(toHex(this.typeColor.getValue()));
          save();
        });
    this.translationColor.setOnAction(
        event -> {
          this.settings.setTranslationColor(toHex(this.translationColor.getValue()));
          save();
        });
    this.phraseColor.setOnAction(
        event -> {
          this.settings.setPhraseColor(toHex(this.phraseColor.getValue()));
          save();
        });

    // 字号修改后立即保存并刷新悬浮窗
    this.wordFontSize
        .valueProperty()
        .addListener(
            (observable, oldValue, newValue) -> {
              this.settings.setWordFontSize(newValue);
              save();
            });
    this.detailFontSize
        .valueProperty()
        .addListener(
            (observable, oldValue, newValue) -> {
              this.settings.setDetailFontSize(newValue);
              save();
            });
  }

  /** 保存设置并刷新悬浮窗界面。 */
  private void save() {
    this.settingsStore.save(this.settings);
    this.overlayController.refreshDisplay();
  }

  /**
   * 将颜色对象转换为十六进制颜色字符串（如 "#FFFFFF"）。
   *
   * @param color 颜色对象
   * @return 十六进制颜色字符串
   */
  private static String toHex(Color color) {
    return String.format(
        "#%02X%02X%02X",
        Math.round(color.getRed() * 255),
        Math.round(color.getGreen() * 255),
        Math.round(color.getBlue() * 255));
  }
}
