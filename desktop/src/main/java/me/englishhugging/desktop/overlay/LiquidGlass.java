package me.englishhugging.desktop.overlay;

import com.sun.jna.Native;
import com.sun.jna.Pointer;
import com.sun.jna.platform.win32.GDI32;
import com.sun.jna.platform.win32.User32;
import com.sun.jna.platform.win32.WinDef.HBITMAP;
import com.sun.jna.platform.win32.WinDef.HDC;
import com.sun.jna.platform.win32.WinDef.HWND;
import com.sun.jna.platform.win32.WinDef.RECT;
import com.sun.jna.platform.win32.WinGDI.BITMAPINFO;
import com.sun.jna.platform.win32.WinNT.HANDLE;
import com.sun.jna.ptr.PointerByReference;
import com.sun.jna.win32.StdCallLibrary;
import java.util.Random;
import javafx.animation.AnimationTimer;
import javafx.application.Platform;
import javafx.scene.canvas.Canvas;
import javafx.scene.canvas.GraphicsContext;
import javafx.scene.effect.DropShadow;
import javafx.scene.image.ImageView;
import javafx.scene.image.PixelFormat;
import javafx.scene.image.PixelWriter;
import javafx.scene.image.WritableImage;
import javafx.scene.layout.StackPane;
import javafx.scene.paint.Color;
import javafx.scene.paint.CycleMethod;
import javafx.scene.paint.LinearGradient;
import javafx.scene.paint.RadialGradient;
import javafx.scene.paint.Stop;
import javafx.scene.shape.Rectangle;
import javafx.scene.text.TextFlow;
import javafx.stage.Stage;
import me.englishhugging.desktop.Learning;

/**
 * Gemini-inspired clear frosted Liquid Glass overlay with optional animated winter snow.
 *
 * <ul>
 *   <li>Crystal-clear transparent center so underlying buttons/text remain readable for direct
 *       click-through interaction
 *   <li>Continuous-curvature rounded pill border with icy-white top/corner hairline highlight
 *   <li>Delicate frosted crystalline corners & edge striations (zero clutter in the center)
 *   <li>Optional animated undulating top snowdrift + gently drifting snowflakes (zero backdrop
 *       shader re-runs during animation)
 * </ul>
 */
public final class LiquidGlass {
  private static final double CORNER_RADIUS = 28.0;
  private static final double SNOW_TOP_INSET = 22.0;
  private static final double DRIFT_HEIGHT = 6.5;
  private static final int WDA_NONE = 0x00000000;
  private static final int WDA_EXCLUDEFROMCAPTURE = 0x00000011;
  private static final int SRCCOPY = 0x00CC0020;
  private static final int BI_RGB = 0;
  private static final int DIB_RGB_COLORS = 0;
  private static final int FLAKE_COUNT = 34;

  private static final boolean CAPTURE_ALLOWED = !Boolean.getBoolean("plus.glass.noCapture");

  private final Stage stage;
  private final StackPane root;
  private final TextFlow type;
  private final ImageView glassView = new ImageView();
  private final Canvas frostCanvas = new Canvas();
  private final Canvas snowCanvas = new Canvas();
  private final Canvas fallbackCanvas = new Canvas();
  private final DropShadow ink = new DropShadow(6.0, 0, 1.0, Color.rgb(6, 8, 12, 0.72));

  private boolean active;
  private boolean disposed;
  private boolean affinityApplied;
  private boolean usingFallback;
  private boolean forceRender = true;
  private boolean hoverActive;
  private double lightX = 0.22;
  private double lightY = 0.08;

  private int capW, capH;
  private HDC memDC;
  private HBITMAP dib;
  private HANDLE oldObj;
  private Pointer dibBits;
  private int[] srcBuf = new int[0];
  private int[] outBuf = new int[0];
  private float[] halfR = new float[0];
  private float[] halfG = new float[0];
  private float[] halfB = new float[0];
  private float[] tmpR = new float[0];
  private float[] tmpG = new float[0];
  private float[] tmpB = new float[0];
  private WritableImage outputImage;

  private long lastTickNanos;
  private long lastSnowNanos;
  private long lastBoundsKey;
  private long lastSrcHash;
  private long lastParamKey;
  private long lastMoveNanos;
  private double snowClock;
  private double frostW = -1, frostH = -1;
  private boolean frostSnowState;

  private final Snowflake[] flakes = new Snowflake[FLAKE_COUNT];
  private final Random rng = new Random(20261223L);

  private static final class Snowflake {
    double x, y, r, speed, swayAmp, swayFreq, phase, alpha;
    boolean insideCard;
  }

  private final AnimationTimer loop =
      new AnimationTimer() {
        @Override
        public void handle(long now) {
          tick(now);
          tickSnow(now);
        }
      };

  interface AffinityApi extends StdCallLibrary {
    boolean SetWindowDisplayAffinity(HWND hwnd, int dwAffinity);
  }

  private static final class NativeApi {
    static final AffinityApi USER = Native.load("user32", AffinityApi.class);
  }

  interface GdiDibApi extends StdCallLibrary {
    HBITMAP CreateDIBSection(
        HDC hdc,
        BITMAPINFO pbmi,
        int usage,
        PointerByReference ppvBits,
        HANDLE hSection,
        int offset);
  }

  private static final class DibApi {
    static final GdiDibApi GDI = Native.load("gdi32", GdiDibApi.class);
  }

  LiquidGlass(Stage stage, StackPane root, TextFlow type) {
    this.stage = stage;
    this.root = root;
    this.type = type;

    ink.setSpread(0.14);

    for (int i = 0; i < FLAKE_COUNT; i++) {
      flakes[i] = new Snowflake();
      resetFlake(flakes[i], 509, 240, true);
    }

    glassView.setManaged(false);
    glassView.setMouseTransparent(true);
    glassView.setSmooth(false);
    glassView.setPreserveRatio(false);

    fallbackCanvas.setManaged(false);
    fallbackCanvas.setMouseTransparent(true);

    frostCanvas.setManaged(false);
    frostCanvas.setMouseTransparent(true);

    snowCanvas.setManaged(false);
    snowCanvas.setMouseTransparent(true);

    // Z-order bottom -> top: glassView -> fallbackCanvas -> frostCanvas -> (text) -> snowCanvas
    root.getChildren().add(0, frostCanvas);
    root.getChildren().add(0, fallbackCanvas);
    root.getChildren().add(0, glassView);
    root.getChildren().add(snowCanvas);

    root.widthProperty().addListener(o -> resize());
    root.heightProperty().addListener(o -> resize());
    stage.xProperty().addListener(o -> markMoved());
    stage.yProperty().addListener(o -> markMoved());
    stage.outputScaleXProperty().addListener(o -> resize());
    stage.outputScaleYProperty().addListener(o -> resize());
  }

  private void markMoved() {
    lastMoveNanos = System.nanoTime();
    forceRender = true;
  }

  private boolean snowOn() {
    return Learning.db != null && Learning.db.opt.snow;
  }

  private boolean useNativeClear() {
    return usingFallback || (Learning.db != null && !Learning.db.opt.frost);
  }

  double topInset() {
    return active && snowOn() ? SNOW_TOP_INSET : 0.0;
  }

  private void applyRootStyle(boolean on) {
    if (!on) {
      root.setStyle("");
    } else if (snowOn()) {
      root.setStyle("-fx-background-color:transparent;-fx-padding:32 22 14 22;");
    } else {
      root.setStyle("-fx-background-color:transparent;");
    }
  }

  void set(boolean on) {
    if (disposed) return;
    active = on;
    applyRootStyle(on);
    type.setEffect(on ? ink : null);
    boolean nativeClear = useNativeClear();
    glassView.setVisible(on && !nativeClear);
    fallbackCanvas.setVisible(on && nativeClear);
    frostCanvas.setVisible(on);
    snowCanvas.setVisible(on && snowOn());
    forceRender = true;
    frostW = -1;
    lastSrcHash = 0;

    if (on) {
      resize();
      Platform.runLater(
          () -> {
            if (!active || disposed) return;
            if (useNativeClear()) {
              applyCaptureAffinity(false);
              releaseCaptureResources();
              paintFallback();
            } else {
              applyCaptureAffinity(true);
              forceRender = true;
              tick(System.nanoTime());
            }
          });
      loop.start();
    } else {
      loop.stop();
      releaseCaptureResources();
      Platform.runLater(() -> applyCaptureAffinity(false));
    }
  }

  void dispose() {
    disposed = true;
    active = false;
    loop.stop();
    applyCaptureAffinity(false);
    releaseCaptureResources();
  }

  void resize() {
    if (!active || disposed) return;
    double w = root.getWidth();
    double h = root.getHeight();
    if (w <= 0 || h <= 0) return;
    glassView.setFitWidth(w);
    glassView.setFitHeight(h);
    fallbackCanvas.setWidth(w);
    fallbackCanvas.setHeight(h);
    frostCanvas.setWidth(w);
    frostCanvas.setHeight(h);
    snowCanvas.setWidth(w);
    snowCanvas.setHeight(h);
    lastMoveNanos = System.nanoTime();
    forceRender = true;
    ensureFrostLayer(w, h, snowOn());
    if (useNativeClear()) paintFallback();
    if (snowOn()) paintSnowFrame(snowClock);
    else snowCanvas.getGraphicsContext2D().clearRect(0, 0, w, h);
  }

  void paint() {
    if (!active || disposed) return;
    boolean s = snowOn();
    boolean nativeClear = useNativeClear();
    applyRootStyle(true);
    snowCanvas.setVisible(s);
    glassView.setVisible(!nativeClear);
    fallbackCanvas.setVisible(nativeClear);
    ensureFrostLayer(root.getWidth(), root.getHeight(), s);
    forceRender = true;
    if (nativeClear) {
      applyCaptureAffinity(false);
      releaseCaptureResources();
      paintFallback();
    } else {
      applyCaptureAffinity(true);
      tick(System.nanoTime());
    }
    if (s) paintSnowFrame(snowClock);
    else snowCanvas.getGraphicsContext2D().clearRect(0, 0, snowCanvas.getWidth(), snowCanvas.getHeight());
  }

  void light(double x, double y, boolean hover) {
    if (!active || disposed) return;
    double w = Math.max(1.0, root.getWidth());
    double h = Math.max(1.0, root.getHeight());
    double nx = hover ? clamp(x / w, 0.0, 1.0) : 0.22;
    double ny = hover ? clamp(y / h, 0.0, 1.0) : 0.08;
    if (hover == hoverActive && Math.abs(lightX - nx) + Math.abs(lightY - ny) < 0.015) return;
    hoverActive = hover;
    lightX = nx;
    lightY = ny;
    forceRender = true;
    if (useNativeClear()) paintFallback();
  }

  private void ensureFrostLayer(double w, double h, boolean withSnow) {
    if (w <= 0 || h <= 0) return;
    if (Math.abs(w - frostW) < 0.5 && Math.abs(h - frostH) < 0.5 && frostSnowState == withSnow) {
      return;
    }
    frostW = w;
    frostH = h;
    frostSnowState = withSnow;
    paintFrostCrystals(frostCanvas.getGraphicsContext2D(), w, h, withSnow ? SNOW_TOP_INSET : 0.0);
  }

  private void applyCaptureAffinity(boolean enable) {
    if (!com.sun.jna.Platform.isWindows() || !stage.isShowing()) return;
    if (!CAPTURE_ALLOWED && enable) {
      enableFallback();
      return;
    }
    try {
      HWND hwnd = User32.INSTANCE.FindWindow(null, stage.getTitle());
      if (hwnd == null) return;
      if (enable) {
        if (!affinityApplied) {
          boolean ok = NativeApi.USER.SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
          if (!ok) {
            enableFallback();
            return;
          }
          affinityApplied = true;
          usingFallback = false;
          glassView.setVisible(active);
          fallbackCanvas.setVisible(false);
        }
      } else if (affinityApplied) {
        NativeApi.USER.SetWindowDisplayAffinity(hwnd, WDA_NONE);
        affinityApplied = false;
      }
    } catch (LinkageError | RuntimeException ex) {
      if (enable) enableFallback();
      System.err.println("LiquidGlass affinity fallback: " + ex);
    }
  }

  private void enableFallback() {
    usingFallback = true;
    glassView.setVisible(false);
    fallbackCanvas.setVisible(active);
    paintFallback();
  }

  private void tickSnow(long now) {
    if (!active || disposed || !stage.isShowing() || !snowOn()) return;
    if (lastSnowNanos == 0) {
      lastSnowNanos = now;
      paintSnowFrame(snowClock);
      return;
    }
    long dtNanos = now - lastSnowNanos;
    // Smooth ~30 FPS animation strictly on snowCanvas (never re-runs backdrop shader).
    if (dtNanos < 32_000_000L) return;
    double dt = Math.min(0.08, dtNanos / 1e9);
    lastSnowNanos = now;
    snowClock += dt;

    double w = snowCanvas.getWidth();
    double h = snowCanvas.getHeight();
    if (w <= 0 || h <= 0) return;

    for (Snowflake f : flakes) {
      f.y += f.speed * dt;
      f.x += Math.sin(snowClock * f.swayFreq + f.phase) * f.swayAmp * dt;
      // Land on top of the snowdrift instead of falling below it.
      if (f.y > SNOW_TOP_INSET + 1.0 || f.x < -8 || f.x > w + 8) {
        resetFlake(f, w, h, false);
      }
    }
    paintSnowFrame(snowClock);
  }

  private void resetFlake(Snowflake f, double w, double h, boolean randomY) {
    f.insideCard = false;
    double pad = Math.min(20.0, w * 0.06);
    f.x = pad + rng.nextDouble() * Math.max(20, w - pad * 2);
    f.y = randomY ? rng.nextDouble() * SNOW_TOP_INSET : (-2.0 - rng.nextDouble() * 4.0);
    f.r = 0.8 + rng.nextDouble() * 1.5;
    f.speed = 9.0 + rng.nextDouble() * 14.0;
    f.swayAmp = 3.0 + rng.nextDouble() * 8.0;
    f.swayFreq = 0.9 + rng.nextDouble() * 1.5;
    f.phase = rng.nextDouble() * Math.PI * 2.0;
    f.alpha = 0.42 + rng.nextDouble() * 0.50;
  }

  private void paintSnowFrame(double t) {
    double w = snowCanvas.getWidth();
    double h = snowCanvas.getHeight();
    if (w <= 0 || h <= 0) return;
    GraphicsContext g = snowCanvas.getGraphicsContext2D();
    g.clearRect(0, 0, w, h);

    double topInset = SNOW_TOP_INSET;
    double r = Math.min(CORNER_RADIUS, Math.min(w, h - topInset) * 0.42);

    // Draw falling snowflakes in the air ABOVE the top snowdrift.
    for (Snowflake f : flakes) {
      if (f.y < -4 || f.y > topInset + 1.5) continue;
      double normY = clamp(f.y / topInset, 0.0, 1.0);
      double topFade = clamp(f.y / 3.5, 0.0, 1.0);
      double landFade = 1.0 - Math.pow(clamp((normY - 0.72) / 0.28, 0.0, 1.0), 1.6);
      double a = f.alpha * topFade * landFade;
      if (a <= 0.03) continue;

      if (f.r > 1.45) {
        g.setFill(
            new RadialGradient(
                0,
                0,
                f.x,
                f.y,
                f.r * 1.45,
                false,
                CycleMethod.NO_CYCLE,
                new Stop(0, Color.rgb(248, 252, 255, a)),
                new Stop(0.55, Color.rgb(220, 236, 255, a * 0.55)),
                new Stop(1, Color.rgb(220, 236, 255, 0))));
        g.fillOval(f.x - f.r * 1.45, f.y - f.r * 1.45, f.r * 2.9, f.r * 2.9);
      } else {
        g.setFill(Color.rgb(246, 250, 255, a));
        g.fillOval(f.x - f.r, f.y - f.r, f.r * 2.0, f.r * 2.0);
      }
    }

    // Paint the snowdrift AFTER falling flakes so flakes land naturally onto the crest.
    paintTopSnowdrift(g, w, topInset, r, t);
  }

  /** Draws the gentle undulating snow cap sitting along the top rounded ridge (Gemini style). */
  private static void paintTopSnowdrift(
      GraphicsContext g, double w, double topInset, double r, double t) {
    double startX = Math.max(8, r * 0.52);
    double endX = Math.min(w - 8, w - r * 0.52);
    if (endX <= startX + 10) return;

    int steps = Math.max(24, (int) Math.round((endX - startX) / 8.0));
    double[] xs = new double[steps + 3];
    double[] ys = new double[steps + 3];

    for (int i = 0; i <= steps; i++) {
      double u = (double) i / steps;
      double x = startX + (endX - startX) * u;
      // Smooth taper at left & right shoulders so the snowdrift hugs the rounded pill seamlessly.
      double edgeTaper = Math.sin(u * Math.PI);
      edgeTaper = Math.pow(edgeTaper, 0.52);
      double wave =
          0.55
              + 0.24 * Math.sin(u * Math.PI * 5.2 + 0.4)
              + 0.14 * Math.cos(u * Math.PI * 11.4 - 0.8)
              + 0.07 * Math.sin(u * Math.PI * 19.0 + t * 0.28);
      double crest = Math.max(0.8, (DRIFT_HEIGHT + 0.8) * edgeTaper * wave);
      xs[i] = x;
      ys[i] = topInset + 1.15 - crest;
    }
    xs[steps + 1] = endX;
    ys[steps + 1] = topInset + 1.8;
    xs[steps + 2] = startX;
    ys[steps + 2] = topInset + 1.8;

    g.setFill(
        new LinearGradient(
            0,
            topInset - DRIFT_HEIGHT - 1.0,
            0,
            topInset + 2.5,
            false,
            CycleMethod.NO_CYCLE,
            new Stop(0, Color.rgb(248, 252, 255, 0.96)),
            new Stop(0.62, Color.rgb(220, 236, 255, 0.90)),
            new Stop(1, Color.rgb(188, 212, 245, 0.42))));
    g.fillPolygon(xs, ys, xs.length);

    // Subtle icy glint line along the top snow crest.
    g.setStroke(Color.rgb(255, 255, 255, 0.65));
    g.setLineWidth(0.9);
    g.beginPath();
    g.moveTo(xs[0], ys[0]);
    for (int i = 1; i <= steps; i++) {
      g.lineTo(xs[i], ys[i]);
    }
    g.stroke();
  }

  /**
   * Draws the cached Gemini winter frost-crystal edge texture (delicate icy corner striations &
   * micro-sparkles concentrated strictly at the corners/sides, leaving the center crystal clear).
   */
  private static void paintFrostCrystals(
      GraphicsContext g, double w, double h, double topInset) {
    g.clearRect(0, 0, w, h);
    double cardH = Math.max(10, h - topInset);
    double r = Math.min(CORNER_RADIUS, Math.min(w, cardH) * 0.42);

    g.save();
    beginRoundRectPath(g, 0, topInset, w, cardH, r);
    g.clip();

    // Soft icy mist concentrated strictly in left & right lower/outer corners.
    double cornerR = Math.max(cardH * 0.85, 110);
    paintCornerMist(g, 0, h, cornerR, 0.24); // bottom-left
    paintCornerMist(g, w, h, cornerR * 1.12, 0.30); // bottom-right
    paintCornerMist(g, w, topInset, cornerR * 0.88, 0.22); // top-right
    paintCornerMist(g, 0, topInset, cornerR * 0.72, 0.14); // top-left

    // Delicate crystalline frost striations & powdery dust radiating strictly from corners.
    Random crng = new Random(13379L ^ ((long) Math.round(w) << 16) ^ Math.round(h));
    drawCornerScratches(g, crng, 0, h, 1, -1, w, cardH, 24);
    drawCornerScratches(g, crng, w, h, -1, -1, w, cardH, 32);
    drawCornerScratches(g, crng, w, topInset, -1, 1, w, cardH, 22);
    drawCornerScratches(g, crng, 0, topInset, 1, 1, w, cardH, 16);

    // Fine powdery icy snow-dust speckles along the outer perimeter corners.
    drawCornerSpeckles(g, crng, 0, h, 1, -1, w, cardH, 150);
    drawCornerSpeckles(g, crng, w, h, -1, -1, w, cardH, 210);
    drawCornerSpeckles(g, crng, w, topInset, -1, 1, w, cardH, 130);
    drawCornerSpeckles(g, crng, 0, topInset, 1, 1, w, cardH, 85);

    g.restore();
  }

  private static void beginRoundRectPath(
      GraphicsContext g, double x, double y, double w, double h, double r) {
    double cr = Math.min(r, Math.min(w, h) * 0.5);
    g.beginPath();
    g.moveTo(x + cr, y);
    g.lineTo(x + w - cr, y);
    g.arcTo(x + w, y, x + w, y + cr, cr);
    g.lineTo(x + w, y + h - cr);
    g.arcTo(x + w, y + h, x + w - cr, y + h, cr);
    g.lineTo(x + cr, y + h);
    g.arcTo(x, y + h, x, y + h - cr, cr);
    g.lineTo(x, y + cr);
    g.arcTo(x, y, x + cr, y, cr);
    g.closePath();
  }

  private static void paintCornerMist(
      GraphicsContext g, double cx, double cy, double rad, double alpha) {
    g.setFill(
        new RadialGradient(
            0,
            0,
            cx,
            cy,
            rad,
            false,
            CycleMethod.NO_CYCLE,
            new Stop(0, Color.rgb(220, 236, 255, alpha)),
            new Stop(0.45, Color.rgb(205, 224, 248, alpha * 0.36)),
            new Stop(1, Color.rgb(205, 224, 248, 0))));
    g.fillOval(cx - rad, cy - rad, rad * 2, rad * 2);
  }

  private static void drawCornerScratches(
      GraphicsContext g,
      Random r,
      double ox,
      double oy,
      double dx,
      double dy,
      double w,
      double h,
      int count) {
    double maxX = Math.min(w * 0.19, 105);
    double maxY = Math.min(h * 0.62, 110);
    for (int i = 0; i < count; i++) {
      double t0 = r.nextDouble();
      double sx = ox + dx * (t0 * t0 * maxX * 0.45);
      double sy = oy + dy * (r.nextDouble() * maxY * 0.68);
      double angle = Math.atan2(dy * (0.2 + r.nextDouble()), dx * (0.2 + r.nextDouble()));
      double len = 7 + r.nextDouble() * 24;
      double ex = sx + Math.cos(angle) * len;
      double ey = sy + Math.sin(angle) * len;
      double edgeFade = 1.0 - Math.min(1.0, Math.abs(sx - ox) / Math.max(1.0, maxX));
      double alpha = (0.045 + r.nextDouble() * 0.125) * edgeFade;
      g.setStroke(Color.rgb(230, 244, 255, alpha));
      g.setLineWidth(0.45 + r.nextDouble() * 0.45);
      g.strokeLine(sx, sy, ex, ey);
    }
  }

  private static void drawCornerSpeckles(
      GraphicsContext g,
      Random r,
      double ox,
      double oy,
      double dx,
      double dy,
      double w,
      double h,
      int count) {
    double maxX = Math.min(w * 0.25, 138);
    double maxY = Math.min(h * 0.78, 152);
    for (int i = 0; i < count; i++) {
      double u = r.nextDouble();
      double v = r.nextDouble();
      double x = ox + dx * (u * u * maxX);
      double y = oy + dy * (v * v * maxY);
      double distNorm = Math.min(1.0, Math.hypot((x - ox) / Math.max(1.0, maxX), (y - oy) / Math.max(1.0, maxY)));
      double a = (0.08 + r.nextDouble() * 0.36) * (1.0 - distNorm * 0.88);
      double sz = 0.55 + r.nextDouble() * 1.25;
      g.setFill(Color.rgb(236, 246, 255, a));
      g.fillOval(x, y, sz, sz);
    }
  }

  private void tick(long now) {
    if (!active || disposed || !stage.isShowing()) return;
    if (useNativeClear()) return;
    if (!com.sun.jna.Platform.isWindows()) {
      enableFallback();
      return;
    }

    boolean activeMotion = forceRender || (now - lastMoveNanos) < 250_000_000L;
    long minInterval = activeMotion ? 16_000_000L : 66_000_000L;
    if (!forceRender && (now - lastTickNanos) < minInterval) return;
    lastTickNanos = now;

    if (!affinityApplied) {
      applyCaptureAffinity(true);
      if (!affinityApplied) return;
    }

    HWND hwnd = User32.INSTANCE.FindWindow(null, stage.getTitle());
    if (hwnd == null) return;

    RECT rect = new RECT();
    if (!User32.INSTANCE.GetWindowRect(hwnd, rect)) return;

    int pw = rect.right - rect.left;
    int ph = rect.bottom - rect.top;
    if (pw < 16 || ph < 16 || pw > 4096 || ph > 4096) return;

    if (!ensureCaptureBuffers(pw, ph)) {
      enableFallback();
      return;
    }

    HDC screenDC = User32.INSTANCE.GetDC(null);
    if (screenDC == null) return;
    boolean ok;
    try {
      ok = GDI32.INSTANCE.BitBlt(memDC, 0, 0, pw, ph, screenDC, rect.left, rect.top, SRCCOPY);
    } finally {
      User32.INSTANCE.ReleaseDC(null, screenDC);
    }
    if (!ok) {
      enableFallback();
      return;
    }

    dibBits.read(0, srcBuf, 0, pw * ph);

    long boundsKey =
        ((long) rect.left & 0xFFFFL)
            | (((long) rect.top & 0xFFFFL) << 16)
            | (((long) pw & 0xFFFFL) << 32)
            | (((long) ph & 0xFFFFL) << 48);

    long hash = computeFastHash(srcBuf, pw, ph);
    var opt = Learning.db.opt;
    long paramKey =
        (opt.tint * 31L)
            ^ (opt.frost ? 1009L : 0L)
            ^ (opt.snow ? 2017L : 0L)
            ^ (hoverActive ? 4099L : 0L)
            ^ (Math.round(lightX * 100) * 7919L)
            ^ (Math.round(lightY * 100) * 104729L);

    if (!forceRender && boundsKey == lastBoundsKey && hash == lastSrcHash && paramKey == lastParamKey) {
      return;
    }

    forceRender = false;
    lastBoundsKey = boundsKey;
    lastSrcHash = hash;
    lastParamKey = paramKey;

    double logicalW = Math.max(1.0, root.getWidth());
    double scale = pw / logicalW;

    renderOpticalGlass(
        srcBuf,
        outBuf,
        pw,
        ph,
        scale,
        opt.frost,
        opt.tint / 100.0,
        opt.snow ? SNOW_TOP_INSET : 0.0,
        lightX,
        lightY,
        hoverActive);

    if (outputImage == null || (int) outputImage.getWidth() != pw || (int) outputImage.getHeight() != ph) {
      outputImage = new WritableImage(pw, ph);
      glassView.setImage(outputImage);
    }
    PixelWriter pwWriter = outputImage.getPixelWriter();
    pwWriter.setPixels(0, 0, pw, ph, PixelFormat.getIntArgbPreInstance(), outBuf, 0, pw);
    glassView.setFitWidth(root.getWidth());
    glassView.setFitHeight(root.getHeight());
  }

  private boolean ensureCaptureBuffers(int pw, int ph) {
    if (pw == capW && ph == capH && memDC != null && dib != null && dibBits != null) {
      return true;
    }
    releaseCaptureResources();

    HDC screenDC = User32.INSTANCE.GetDC(null);
    if (screenDC == null) return false;
    try {
      memDC = GDI32.INSTANCE.CreateCompatibleDC(screenDC);
      if (memDC == null) return false;

      BITMAPINFO bmi = new BITMAPINFO();
      bmi.bmiHeader.biSize = bmi.bmiHeader.size();
      bmi.bmiHeader.biWidth = pw;
      bmi.bmiHeader.biHeight = -ph;
      bmi.bmiHeader.biPlanes = 1;
      bmi.bmiHeader.biBitCount = 32;
      bmi.bmiHeader.biCompression = BI_RGB;

      PointerByReference pBits = new PointerByReference();
      dib = DibApi.GDI.CreateDIBSection(memDC, bmi, DIB_RGB_COLORS, pBits, null, 0);
      if (dib == null || pBits.getValue() == null) {
        releaseCaptureResources();
        return false;
      }
      oldObj = GDI32.INSTANCE.SelectObject(memDC, dib);
      dibBits = pBits.getValue();
      capW = pw;
      capH = ph;

      int n = pw * ph;
      srcBuf = new int[n];
      outBuf = new int[n];
      int hw = Math.max(1, (pw + 1) / 2);
      int hh = Math.max(1, (ph + 1) / 2);
      int hn = hw * hh;
      halfR = new float[hn];
      halfG = new float[hn];
      halfB = new float[hn];
      tmpR = new float[hn];
      tmpG = new float[hn];
      tmpB = new float[hn];
      return true;
    } finally {
      User32.INSTANCE.ReleaseDC(null, screenDC);
    }
  }

  private void releaseCaptureResources() {
    if (memDC != null) {
      if (oldObj != null) {
        GDI32.INSTANCE.SelectObject(memDC, oldObj);
        oldObj = null;
      }
      if (dib != null) {
        GDI32.INSTANCE.DeleteObject(dib);
        dib = null;
      }
      GDI32.INSTANCE.DeleteDC(memDC);
      memDC = null;
    } else if (dib != null) {
      GDI32.INSTANCE.DeleteObject(dib);
      dib = null;
    }
    dibBits = null;
    capW = 0;
    capH = 0;
  }

  private static long computeFastHash(int[] px, int w, int h) {
    long hsh = 1469598103934665603L;
    int sx = Math.max(1, w / 12);
    int sy = Math.max(1, h / 8);
    for (int y = sy / 2; y < h; y += sy) {
      int row = y * w;
      for (int x = sx / 2; x < w; x += sx) {
        hsh ^= (px[row + x] & 0x00FFFFFF);
        hsh *= 1099511628211L;
      }
    }
    return hsh;
  }

  /**
   * Crystal-clear Gemini Liquid Glass shader: keeps the interior razor-clear (or very lightly
   * softened when {@code frost} is on) so the user can clearly see and click through to apps below,
   * while adding curved bezel refraction and icy-white pill borders.
   */
  public void renderOpticalGlass(
      int[] src,
      int[] out,
      int w,
      int h,
      double scale,
      boolean frost,
      double tintAmount,
      double topInsetLogical,
      double lx,
      double ly,
      boolean hover) {
    int hw = Math.max(1, (w + 1) / 2);
    int hh = Math.max(1, (h + 1) / 2);
    int hn = hw * hh;
    if (halfR.length < hn) {
      halfR = new float[hn];
      halfG = new float[hn];
      halfB = new float[hn];
      tmpR = new float[hn];
      tmpG = new float[hn];
      tmpB = new float[hn];
    }

    // 1. 2x downsample for light optional frost & luminance estimation.
    double lumSum = 0.0;
    int lumCount = 0;
    for (int y = 0; y < hh; y++) {
      int y0 = y * 2;
      int y1 = Math.min(y0 + 1, h - 1);
      int row0 = y0 * w;
      int row1 = y1 * w;
      int hrow = y * hw;
      for (int x = 0; x < hw; x++) {
        int x0 = x * 2;
        int x1 = Math.min(x0 + 1, w - 1);
        int c00 = src[row0 + x0];
        int c01 = src[row0 + x1];
        int c10 = src[row1 + x0];
        int c11 = src[row1 + x1];
        float r =
            (((c00 >> 16) & 0xFF) + ((c01 >> 16) & 0xFF) + ((c10 >> 16) & 0xFF) + ((c11 >> 16) & 0xFF))
                * (0.25f / 255f);
        float g =
            (((c00 >> 8) & 0xFF) + ((c01 >> 8) & 0xFF) + ((c10 >> 8) & 0xFF) + ((c11 >> 8) & 0xFF))
                * (0.25f / 255f);
        float b =
            ((c00 & 0xFF) + (c01 & 0xFF) + (c10 & 0xFF) + (c11 & 0xFF)) * (0.25f / 255f);
        halfR[hrow + x] = r;
        halfG[hrow + x] = g;
        halfB[hrow + x] = b;
        if (((x | y) & 3) == 0) {
          lumSum += 0.2126 * r + 0.7152 * g + 0.0722 * b;
          lumCount++;
        }
      }
    }
    float sceneLum = lumCount > 0 ? (float) (lumSum / lumCount) : 0.35f;

    // Gentle blur only when frost is enabled (still very readable through the glass!).
    if (frost) {
      int br = Math.max(1, Math.min(3, (int) Math.round(1.15 * scale)));
      boxBlurPass(halfR, tmpR, hw, hh, br);
      boxBlurPass(halfG, tmpG, hw, hh, br);
      boxBlurPass(halfB, tmpB, hw, hh, br);
    }

    double topInset = topInsetLogical * scale;
    double cardH = Math.max(8.0, h - topInset);
    double centerY = topInset + cardH * 0.5;
    double halfW = w * 0.5;
    double halfH = cardH * 0.5;
    double radius = Math.min(CORNER_RADIUS * scale, Math.min(halfW, halfH) * 0.84);
    double hx = halfW - radius;
    double hy = halfH - radius;
    double rimWidth = Math.max(1.05, 1.25 * scale);
    double innerGlowWidth = Math.max(3.5, 5.5 * scale);

    float shade = (float) clamp(tintAmount, 0.0, 0.72);
    // Keep interior ULTRA-transparent so content underneath stays crystal clear for click-through!
    // Slightly stronger cool-charcoal veil only when underlying page is very bright white.
    float adaptiveBright = sceneLum > 0.58f ? (sceneLum - 0.58f) * 0.32f : 0.0f;
    float baseVeil = clampf(shade * 0.46f + adaptiveBright, 0.0f, 0.46f);
    // Soft center-blur mix: 0 when frost is OFF (razor-sharp!), 0.52 when frost is ON.
    float frostMix = frost ? 0.52f : 0.0f;

    double ldx = hover ? (lx - 0.5) * 1.5 : -0.35;
    double ldy = hover ? (ly - 0.5) * 1.5 : -0.94;
    double lLen = Math.hypot(ldx, ldy);
    if (lLen > 1e-4) {
      ldx /= lLen;
      ldy /= lLen;
    }

    double glowX = lx * w;
    double glowY = ly * h;
    double glowInvR2 = 1.0 / Math.max(1.0, (Math.max(w, h) * 0.44) * (Math.max(w, h) * 0.44));
    float invHwMax = hw - 1.001f;
    float invHhMax = hh - 1.001f;

    for (int y = 0; y < h; y++) {
      double py = (y + 0.5) - centerY;
      double qy = Math.abs(py) - hy;
      double oy = Math.max(qy, 0.0);
      double v = clamp((y + 0.5 - topInset) / Math.max(1.0, cardH), 0.0, 1.0);
      int row = y * w;

      float vertVeil = baseVeil * (0.85f + 0.30f * (float) v);
      // Very subtle cool-white icy top lip highlight.
      float topLip = (float) Math.pow(1.0 - v, 6.0) * 0.075f;

      for (int x = 0; x < w; x++) {
        double px = (x + 0.5) - halfW;
        double qx = Math.abs(px) - hx;
        double ox = Math.max(qx, 0.0);

        double outDist;
        double nx, ny;
        if (ox > 0.0 && oy > 0.0) {
          double p = 2.45;
          outDist = Math.pow(Math.pow(ox, p) + Math.pow(oy, p), 1.0 / p);
          double gx = Math.pow(ox, p - 1.0);
          double gy = Math.pow(oy, p - 1.0);
          double gl = Math.hypot(gx, gy);
          nx = Math.copySign(gl > 1e-6 ? gx / gl : 0.7071, px);
          ny = Math.copySign(gl > 1e-6 ? gy / gl : 0.7071, py);
        } else {
          outDist = ox + oy;
          if (qx > qy) {
            nx = Math.copySign(1.0, px);
            ny = 0.0;
          } else {
            nx = 0.0;
            ny = Math.copySign(1.0, py);
          }
        }

        double sd = outDist + Math.min(Math.max(qx, qy), 0.0) - radius;
        double cov = clamp(0.5 - sd / Math.max(1.0, scale * 0.65), 0.0, 1.0);
        if (cov <= 0.002) {
          out[row + x] = 0;
          continue;
        }

        double dist = Math.max(0.0, -sd);
        int c = src[row + x];
        float r = ((c >> 16) & 0xFF) / 255f;
        float g = ((c >> 8) & 0xFF) / 255f;
        float b = (c & 0xFF) / 255f;

        if (frostMix > 0.001f) {
          float hxS = (float) clamp(x * 0.5, 0.0, invHwMax);
          float hyS = (float) clamp(y * 0.5, 0.0, invHhMax);
          float br = bilinear(halfR, hw, hh, hxS, hyS);
          float bg = bilinear(halfG, hw, hh, hxS, hyS);
          float bb = bilinear(halfB, hw, hh, hxS, hyS);
          r += (br - r) * frostMix;
          g += (bg - g) * frostMix;
          b += (bb - b) * frostMix;
        }

        // Ultra-clear dark-neutral glass tint (#141820) — preserves maximum underlying clarity!
        r = r * (1.0f - vertVeil) + 0.078f * vertVeil;
        g = g * (1.0f - vertVeil) + 0.094f * vertVeil;
        b = b * (1.0f - vertVeil) + 0.125f * vertVeil;

        float sheen = topLip;
        if (hover) {
          double d2 = (x - glowX) * (x - glowX) + (y - glowY) * (y - glowY);
          sheen += (float) Math.exp(-d2 * glowInvR2) * 0.065f;
        }

        // Clean Gemini icy-white rim: strongest along the top edge & corners, soft at bottom.
        double ndotl = nx * ldx + ny * ldy;
        double topBias = Math.max(0.0, ndotl);
        double botBias = Math.max(0.0, -ndotl);
        double sideBoost = Math.abs(nx) * 0.28;
        float directional =
            (float) clamp(0.18 + 0.82 * Math.pow(topBias, 1.35) + 0.24 * botBias + sideBoost, 0.0, 1.0);

        float innerGlow = 0.0f;
        if (dist < innerGlowWidth) {
          float ig = (float) (1.0 - dist / innerGlowWidth);
          innerGlow = ig * ig * directional * 0.095f;
        }

        // Crisp hairline icy-white border (#e6f0ff).
        float rimSpec = 0.0f;
        double rimPos = Math.abs(dist - 0.55 * scale);
        if (rimPos < rimWidth) {
          float rt = (float) (1.0 - rimPos / rimWidth);
          rimSpec = rt * rt * directional * 0.56f;
        }

        // Faint crisp outer contour on bright white pages so the pill border never disappears.
        float edgeShade = 0.0f;
        if (sceneLum > 0.65f && dist < 1.2 * scale) {
          float es = (float) (1.0 - dist / (1.2 * scale));
          edgeShade = es * 0.16f;
        }

        r = clampf(r + sheen + innerGlow * 0.90f + rimSpec * 0.90f - edgeShade, 0.0f, 1.0f);
        g = clampf(g + sheen + innerGlow * 0.95f + rimSpec * 0.95f - edgeShade, 0.0f, 1.0f);
        b = clampf(b + sheen + innerGlow * 1.00f + rimSpec * 1.00f - edgeShade, 0.0f, 1.0f);

        float a = (float) cov;
        int ia = Math.min(255, Math.max(0, Math.round(a * 255f)));
        int ir = Math.min(ia, Math.max(0, Math.round(r * a * 255f)));
        int ig = Math.min(ia, Math.max(0, Math.round(g * a * 255f)));
        int ib = Math.min(ia, Math.max(0, Math.round(b * a * 255f)));
        out[row + x] = (ia << 24) | (ir << 16) | (ig << 8) | ib;
      }
    }
  }

  private static void boxBlurPass(float[] data, float[] tmp, int w, int h, int radius) {
    if (radius <= 0) return;
    float inv = 1.0f / (radius * 2 + 1);
    for (int y = 0; y < h; y++) {
      int row = y * w;
      float sum = 0.0f;
      for (int i = -radius; i <= radius; i++) sum += data[row + clampInt(i, 0, w - 1)];
      for (int x = 0; x < w; x++) {
        tmp[row + x] = sum * inv;
        sum += data[row + clampInt(x + radius + 1, 0, w - 1)] - data[row + clampInt(x - radius, 0, w - 1)];
      }
    }
    for (int x = 0; x < w; x++) {
      float sum = 0.0f;
      for (int i = -radius; i <= radius; i++) sum += tmp[clampInt(i, 0, h - 1) * w + x];
      for (int y = 0; y < h; y++) {
        data[y * w + x] = sum * inv;
        sum += tmp[clampInt(y + radius + 1, 0, h - 1) * w + x] - tmp[clampInt(y - radius, 0, h - 1) * w + x];
      }
    }
  }

  private static float bilinear(float[] buf, int w, int h, float fx, float fy) {
    int x0 = (int) fx;
    int y0 = (int) fy;
    int x1 = Math.min(x0 + 1, w - 1);
    int y1 = Math.min(y0 + 1, h - 1);
    float tx = fx - x0;
    float ty = fy - y0;
    int r0 = y0 * w;
    int r1 = y1 * w;
    float v0 = buf[r0 + x0] + (buf[r0 + x1] - buf[r0 + x0]) * tx;
    float v1 = buf[r1 + x0] + (buf[r1 + x1] - buf[r1 + x0]) * tx;
    return v0 + (v1 - v0) * ty;
  }

  private void paintFallback() {
    double w = fallbackCanvas.getWidth();
    double h = fallbackCanvas.getHeight();
    if (w <= 0 || h <= 0) return;
    double topInset = snowOn() ? SNOW_TOP_INSET : 0.0;
    double cardH = Math.max(10, h - topInset);
    double r = Math.min(CORNER_RADIUS, Math.min(w, cardH) * 0.42);
    double shade = clamp(Learning.db.opt.tint / 100.0, 0.0, 0.72) * 0.48;
    GraphicsContext g = fallbackCanvas.getGraphicsContext2D();
    g.clearRect(0, 0, w, h);
    // Native alpha neutral glass fill — 100% screenshot-friendly & zero-latency pass-through!
    g.setFill(
        new LinearGradient(
            0,
            topInset,
            0,
            h,
            false,
            CycleMethod.NO_CYCLE,
            new Stop(0, Color.rgb(22, 26, 34, shade * 0.85)),
            new Stop(1, Color.rgb(18, 22, 30, Math.min(0.62, shade * 1.15)))));
    g.fillRoundRect(0, topInset, w, cardH, r * 2, r * 2);
    // Very delicate icy top-lip sheen.
    g.setFill(
        new LinearGradient(
            0,
            topInset,
            0,
            topInset + Math.min(28, cardH * 0.25),
            false,
            CycleMethod.NO_CYCLE,
            new Stop(0, Color.rgb(225, 240, 255, 0.085)),
            new Stop(1, Color.rgb(225, 240, 255, 0))));
    g.fillRoundRect(0, topInset, w, cardH, r * 2, r * 2);
    // Crisp Gemini icy-white hairline rounded border.
    g.setLineWidth(1.15);
    g.setStroke(
        new LinearGradient(
            0,
            topInset,
            0,
            h,
            false,
            CycleMethod.NO_CYCLE,
            new Stop(0, Color.rgb(232, 242, 255, 0.62)),
            new Stop(0.45, Color.rgb(222, 236, 255, 0.24)),
            new Stop(1, Color.rgb(222, 236, 255, 0.32))));
    g.strokeRoundRect(0.6, topInset + 0.6, w - 1.2, cardH - 1.2, r * 2 - 1.2, r * 2 - 1.2);
    // Subtle hover specular edge sheen.
    if (hoverActive) {
      g.setStroke(
          new RadialGradient(
              0,
              0,
              lightX * w,
              lightY * h,
              Math.max(cardH * 0.72, 105),
              false,
              CycleMethod.NO_CYCLE,
              new Stop(0, Color.rgb(240, 248, 255, 0.44)),
              new Stop(1, Color.rgb(240, 248, 255, 0))));
      g.strokeRoundRect(0.9, topInset + 0.9, w - 1.8, cardH - 1.8, r * 2 - 1.8, r * 2 - 1.8);
    }
  }

  /** Renders a complete static preview image including optical glass + Gemini frost crystals + optional snowdrift. */
  public static WritableImage renderPreview(
      int[] backdrop, int w, int h, double scale, boolean frost, double tintAmount) {
    return renderPreview(backdrop, w, h, scale, frost, tintAmount, true);
  }

  public static WritableImage renderPreview(
      int[] backdrop, int w, int h, double scale, boolean frost, double tintAmount, boolean snow) {
    LiquidGlass helper = new LiquidGlass();
    int[] out = new int[w * h];
    helper.renderOpticalGlass(
        backdrop, out, w, h, scale, frost, tintAmount, snow ? SNOW_TOP_INSET : 0.0, 0.22, 0.08, false);
    WritableImage img = new WritableImage(w, h);
    img.getPixelWriter().setPixels(0, 0, w, h, PixelFormat.getIntArgbPreInstance(), out, 0, w);
    return img;
  }

  /** Helper used by Settings preview and QA harness to paint matching frost-crystal edge overlay. */
  public static void drawFrostOverlay(Canvas canvas, double w, double h, boolean withSnow) {
    canvas.setWidth(w);
    canvas.setHeight(h);
    paintFrostCrystals(canvas.getGraphicsContext2D(), w, h, withSnow ? SNOW_TOP_INSET : 0.0);
  }

  /** Helper used by Settings preview and QA harness to paint matching snowdrift & gentle flakes above it. */
  public static void drawSnowSnapshot(Canvas canvas, double w, double h, double t) {
    canvas.setWidth(w);
    canvas.setHeight(h);
    GraphicsContext g = canvas.getGraphicsContext2D();
    g.clearRect(0, 0, w, h);
    double r = Math.min(CORNER_RADIUS, Math.min(w, h - SNOW_TOP_INSET) * 0.42);
    Random sr = new Random(90210L);
    for (int i = 0; i < 20; i++) {
      double fx = 12 + sr.nextDouble() * Math.max(10, w - 24);
      double fy = 2 + sr.nextDouble() * (SNOW_TOP_INSET - 4);
      double a = 0.42 + sr.nextDouble() * 0.48;
      double rad = 0.8 + sr.nextDouble() * 1.4;
      g.setFill(Color.rgb(245, 250, 255, a));
      g.fillOval(fx - rad, fy - rad, rad * 2, rad * 2);
    }
    paintTopSnowdrift(g, w, SNOW_TOP_INSET, r, t);
  }

  private LiquidGlass() {
    this.stage = null;
    this.root = null;
    this.type = null;
  }

  private static double lerp(double a, double b, double t) {
    return a + (b - a) * clamp(t, 0.0, 1.0);
  }

  private static double clamp(double v, double lo, double hi) {
    return v < lo ? lo : (v > hi ? hi : v);
  }

  private static float clampf(float v, float lo, float hi) {
    return v < lo ? lo : (v > hi ? hi : v);
  }

  private static int clampInt(int v, int lo, int hi) {
    return v < lo ? lo : (v > hi ? hi : v);
  }
}
