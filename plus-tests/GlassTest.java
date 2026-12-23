package me.englishhugging.desktop;

import com.google.gson.Gson;
import java.nio.file.*;

public class GlassTest {
  public static void main(String[] args) throws Exception {
    if (System.getProperty("plus.home") == null || Files.exists(Learning.HOME))
      throw new IllegalArgumentException("Use new test directory");
    if (!new Gson().fromJson("{\"pause\":false}", Learning.Options.class).glass)
      throw new AssertionError();
    for (boolean expected : new boolean[] {true, false, true}) {
      try (var l = new Learning()) {
        if (l.opt.glass != expected) throw new AssertionError();
        System.out.println("Reload glass=" + l.opt.glass + " N5=" + l.playlist().size());
        l.opt.glass = !expected;
        l.save();
      }
    }
  }
}
