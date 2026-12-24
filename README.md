<p align="center">
  <img src="english_hugging_icon.png" width="128" height="128" alt="Vocab Hugging Me Logo" />
</p>

# Vocab Hugging Me

**摸鱼也能背单词的 Windows 透明桌面悬浮窗。**

基于 [Yulinanami/english-hugging-me v1.4.3](https://github.com/Yulinanami/english-hugging-me/tree/v1.4.3) Fork 并重做桌面端，使用 **C# / .NET 8 + WPF + WPF-UI** 原生构建，**零抓屏、零卡顿、100% 支持截图**。

---

## 下载即用（Windows x64 免安装）

前往右侧 **[Releases](https://github.com/ShikiForever/vocab-hugging-me/releases)** 下载 **`VocabHuggingMe-WPF-win-x64.zip`**（自带 .NET 8 运行时，无需安装任何环境），解压后双击 `VocabHuggingMe.exe` 即可运行。

- 双击右下角**系统托盘图标**打开设置面板。
- 数据保存在 `%USERPROFILE%\VocabHuggingMeWpf\settings.json`，会自动读取 `%USERPROFILE%\VocabHuggingMeWpf\vocabulary\` 与程序目录下的 JSON 词库。

---

## 核心特性

### 1. 两套独立悬浮窗风格 + 近端反光（全部可截图）
在 **「设置 → 外观」** 一键切换：
- **纯净水晶边框（默认）**：零冰霜、中心 **100% 纯透明穿透**；新版边框采用 `1px` 深灰外描边（`#87404040`）+ `1px` 柔白内高光（`#83FFFFFF`）与斜向反光带，修复了浅色背景下的发浅与发虚问题，并开启 `UseLayoutRounding` / `SnapsToDevicePixels` 物理像素对齐。
- **近端反光（可开关）**：玻璃模式下，鼠标移近时边缘双细描边会跟随指针泛起银白与深灰的柔和反光；关闭后边缘保持均匀。
- **经典黑色遮罩**：半透明圆角黑底卡片。

### 2. 顶部积雪与动态飘雪（可开关）
- 重做贴合圆角肩部的立体冷灰渐变积雪曲线，雪花由 WPF `CompositionTarget.Rendering` 驱动，在积雪**上方**丝滑飘落并自然融入雪堆。

### 3. 桌面字幕级清晰文字
- 同一 `FormattedText` 几何路径绘制 `#101018`（80% 不透明度、`1.25 px` 圆角细边）+ 锐利前景彩色填充，移除容易引起透明层发虚的软件文字阴影，四周留足安全边距不裁切。
- 保留 **4 项独立文字颜色**（单词 / 词性 / 释义 / 短语）与字号设置（默认 `30 / 24`），并支持「纯白文字」一键切换。

### 4. 点击穿透 + 右侧对齐竖排工具栏
- 双窗口分层设计：`OverlayWindow` 负责点击穿透，`HandlesWindow` 负责拖拽、缩放与按钮交互，零冲突。
- 鼠标移入暂停切词、移开恢复；右上角 **6 颗拖拽圆点** 与下方 **竖排胶囊（`∧` / `∨` / `☆` / `✓`）** 共享同一 XAML `StackPanel` 列，**0.00 px 绝对居中对齐**。
- **`☆` 按钮支持右键菜单**：一键勾选所属收藏夹或现场新建收藏夹；操作后 3 秒内左侧弹出反馈与 **撤销** 按钮。
- 预览词条时右上角收藏 / 已学按钮同步作用于当前展示词条（`Displayed`）。

### 5. 内置日语语法与变形词库
- 发布包直接内置 6 套日语语法 / 变形词库（共 **761 条**）：
  - `JLPT-N5-语法.json`（166 条）、`JLPT-N4-语法.json`（128 条）、`JLPT-N3-语法.json`（132 条）、`JLPT-N2-语法.json`（133 条）、`JLPT-N1-语法.json`（124 条）
  - `日语基础变形.json`（78 条）
- 仓库 `vocabulary/` 目录同时包含英语（初中 ~ SAT）与日语（JLPT N1~N5）词库。
- 语法与变形条目支持 **接续 / 说明 / 备注 / 相关词条 / 例句假名与关键词高亮**，并使用稳定的 `StudyKey`（`@{Kind}/{Id}`）保存收藏与已学记录，编辑词条内容也不会丢失进度。

### 6. 浅色设置面板与完整学习管理（4 标签页）
- **常规**：**开机自启动**（含单实例互斥保护，避免重复启动）、点击穿透、悬停暂停、右侧工具栏、显示例句、**跳过已学**、复习包含已学、播放顺序（顺序 / 随机 / 随机不重复）与切词间隔。
- **词库**：完整词库表格（自适应显示单词/语法列头、收藏星标、已学勾选）、批量操作、带滚动条的 **词条详情** 面板、多词库 **混合播放**，以及实时 **模糊检索**（支持按词条、读音、**接续** 与释义检索，忽略空格与音调圈码，支持 1 次编辑容错与可选「包含例句」）。
- **收藏**：多收藏夹分组（新建/删除）、已学管理、**专项复习**与恢复未学。
- **外观**：2 套风格、**近端反光开关**、背景深浅滑块、积雪飘雪、纯白文字、4 色自定义与字号。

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

## Q&A

**Q：悬浮窗（背景、边框或右侧按钮）有时清晰、有时发灰或模糊怎么办？**

A：请先确认已更新到最新版本（已修复浅色背景变浅与像素对齐问题）。若仍偶发整屏亮度/灰阶跳变，可能是显卡的 **内容自适应亮度**（如 AMD 核显的 **Vari-Bright**）或 **Windows HDR** 所致，可前往 **Windows 设置 → 系统 → 屏幕** 关闭 **HDR** 或在显卡驱动中关闭 **Vari-Bright**。

---

## 分支说明与致谢

- `wpf`：**默认分支** — .NET 8 / WPF + WPF-UI 原生桌面版
- `main`：上游原版 v1.4.3 同步基线
- 开源协议：沿用上游 [GPL-3.0](LICENSE)。第三方词库授权独立计算。
