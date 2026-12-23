<p align="center">
  <img src="english_hugging_icon.png" width="128" height="128" alt="Vocab Hugging Me Logo" />
</p>

# Vocab Hugging Me（WPF 原生版 · `wpf` 分支）

**摸鱼也能背单词的 Windows 透明桌面悬浮窗。**

基于 [Yulinanami/english-hugging-me v1.4.3](https://github.com/Yulinanami/english-hugging-me/tree/v1.4.3) Fork 并重做桌面端（原 JavaFX 版完整保留在 `plus` 分支）。本分支使用 **C# / .NET 8 + WPF + WPF-UI** 原生构建，**零抓屏、零卡顿、100% 支持截图**。

---

## 下载即用（Windows x64 免安装）

前往右侧 **[Releases](https://github.com/ShikiForever/vocab-hugging-me/releases)** 下载 **`VocabHuggingMe-WPF-win-x64.zip`**（自带 .NET 8 运行时，无需安装任何环境），解压后双击 `VocabHuggingMe.exe` 即可运行。

- 双击右下角**系统托盘图标**打开设置面板。
- 数据独立保存在 `%USERPROFILE%\VocabHuggingMeWpf\settings.json`，会自动发现并读取 `%USERPROFILE%\English Hugging Me Plus\vocabulary\` 与程序目录下的 JSON 词库。

---

## 核心特性

### 1. 四套独立悬浮窗风格（全部可截图）
在 **「设置 → 外观」** 一键切换：
- **纯净水晶边框（默认）**：零冰霜、中心 **100% 纯透明穿透**，多段银白/深铬金属高光边框 + 柔和外阴影 + 斜向玻璃反光带。
- **清透冰霜玻璃**：Gemini 风格四角冰霜结晶、微划痕与雪尘颗粒。
- **Win11 磨砂玻璃**：调用 Windows 11 系统合成器 **GPU 硬件 `Acrylic`**（`ACCENT_ENABLE_ACRYLICBLURBEHIND`）。
- **经典黑色遮罩**：原版半透明圆角黑底卡片。

### 2. 顶部积雪与动态飘雪（可开关）
- 卡片上沿贴合起伏的柔和积雪脊线，雪花由 WPF `CompositionTarget.Rendering` 驱动，在积雪**上方**丝滑飘落并自然融入雪堆。

### 3. 桌面字幕级清晰文字
- 同一 `FormattedText` 几何路径绘制 `#101018`（80% 不透明度、`1.25 px` 圆角细边）+ `5 px` 柔和阴影，前景彩色填充锐利零偏移，四周留足安全边距不裁切。
- 保留原版 **4 项独立文字颜色**（单词 / 词性 / 释义 / 短语）与字号设置（默认 `30 / 24`），并支持「纯白文字」一键切换。

### 4. 点击穿透 + 右侧对齐竖排工具栏
- 双窗口分层设计：`OverlayWindow` 负责点击穿透，`HandlesWindow` 负责拖拽、缩放与按钮交互，零冲突。
- 鼠标移入暂停切词、移开恢复；右上角 **6 颗拖拽圆点** 与下方 **竖排胶囊（`∧` / `∨` / `☆` / `✓`）** 共享同一 XAML `StackPanel` 列，**0.00 px 绝对居中对齐**。
- **`☆` 按钮支持右键菜单**：一键勾选所属收藏夹或现场新建收藏夹；操作后 3 秒内左侧弹出反馈与 **撤销** 按钮。

### 5. 完整学习管理（4 标签页 WPF-UI 设置）
- **外观**：4 套风格、玻璃深浅滑块、积雪飘雪、纯白文字、4 色自定义与字号。
- **常规**：点击穿透、悬停暂停、右侧工具栏、显示例句、**跳过已学**、复习包含已学、播放顺序（顺序 / 随机 / 随机不重复）与切词间隔。
- **词库**：多词库勾选 **混合播放**、实时 **模糊检索**（忽略空格与音调圈码，支持 1 次编辑容错与可选「包含例句」），双击结果直达悬浮窗预览。
- **收藏**：多收藏夹分组（新建/删除）、已学管理、**专项复习**与恢复未学。

---

## 本地构建

```powershell
# 环境：.NET 8 SDK（Windows）
cd wpf/VocabHuggingMe
dotnet build -c Release

# 发布独立免安装版（win-x64）
dotnet publish -c Release -r win-x64 --self-contained true -o ../../outputs/VocabHuggingMe-WPF-win-x64
```

---

## 分支说明与致谢

- `main`：上游原版 v1.4.3 同步基线
- `plus`：JavaFX 增强版（含 `learning.db` H2 MVStore 与历史说明）
- `wpf`：**当前分支** — .NET 8 / WPF + WPF-UI 原生桌面版
- 开源协议：沿用上游 [GPL-3.0](LICENSE)。第三方词库授权独立计算，请留意 [PLUS.md](PLUS.md)。
