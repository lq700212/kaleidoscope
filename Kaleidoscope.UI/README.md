# Kaleidoscope.UI — 跨平台 UI 控件库

把各宿主项目重复手抄的"骨架级 UI 资产"收口成库：**圆角窗骨架、按钮/输入族、语义键板、状态徽标、
卡片/KPI、表格、导航、图标按钮、日期时间选择器……** 一处在库里改，九个宿主一起变。

| | |
| --- | --- |
| 控件类 | **62 个**（WPF 30 / WinForms 32） |
| 可复用样式键 | **172 个**（其中 56 个带中文别名可直接检索） |
| 在用的宿主 | CureLine · HJVision · HJVision-WPF · AIris · IrisVision · Sinan · ProductionStatistics · YoloDetector · RFIDPostPro |
| 目标框架 | 两工程均 `net472` + `net8.0-windows` 双目标，程序集名与命名空间不变 |

## 我要做什么 → 去哪

| 我想… | 入口 |
| --- | --- |
| **先看控件长什么样** | **[控件画廊 GALLERY.md](GALLERY.md)** —— 17 张实拍图，按场景分组 |
| 在 WPF 里接库 | [WPF/README.md](WPF/README.md)（完整口径）+ [WPF/AGENT_UI_GUIDE.md](WPF/AGENT_UI_GUIDE.md)（3 分钟决策树） |
| 在 WinForms 里接库 | [WinForms/README.md](WinForms/README.md) |
| 找"我要做个 X"用哪个控件 | `python WPF/tools/kx_ui_index.py --find "状态灯"`，或 [agent-index/UI_INDEX.md](agent-index/UI_INDEX.md) |
| 改库（新控件下沉、改口径） | [WPF/README.md](WPF/README.md) 的「下沉纪律」+ 本文件末尾「改库后要做什么」 |

<p align="center">
  <img src="docs/gallery/00-dialog.png" width="46%" alt="圆角弹窗骨架">
  &nbsp;&nbsp;
  <img src="docs/gallery/04-cards.png" width="46%" alt="卡片与 KPI">
</p>

<p align="center">
  <sub>左：<code>ChromeDialogWindow</code> 圆角弹窗（26 份手抄骨架的收口）　　右：<code>KxCard</code> / <code>KpiCard</code> / <code>KxIconBox</code></sub>
</p>

---

## 两个平台工程

本目录按**平台**分为两个互不依赖的工程。**程序集名与命名空间保持不变**
（仍是 `Kaleidoscope.UI` / `Kaleidoscope.UI.WinForms`），宿主代码零改动，只改 csproj 引用路径。

| 平台 | 目录 | 程序集 | 目标框架 | 详细文档 |
| --- | --- | --- | --- | --- |
| WPF | `WPF/` | `Kaleidoscope.UI` | net472 + net8.0-windows | [WPF/README.md](WPF/README.md) |
| WinForms | `WinForms/` | `Kaleidoscope.UI.WinForms` | net472 + net8.0-windows | [WinForms/README.md](WinForms/README.md) |
| **共享** | `Shared/` | （不单独出程序集） | 两平台 csproj **链接同一份源文件** | 下文「跨栈共享层」 |
| **控件画廊** | `docs/gallery/` | （图片，不入程序集） | — | [GALLERY.md](GALLERY.md) |
| **Agent 索引** | `agent-index/` | （生成物，不入程序集） | — | `UI_INDEX.md` / `cards/` / `overrides.json` |

## 30 秒接入

**WPF**（两步：合并字典 + 弹窗换基类）

```xml
<!-- ① App.xaml：缺省键板 + 样式族 -->
<ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/DefaultLight.xaml"/>
<ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ChromeStyles.xaml"/>
<ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/FreshStyles.xaml"/>
<ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ShellStyles.xaml"/>
```

```xml
<!-- ② 弹窗：XAML 根换标签，code-behind 基类同步改，骨架（圆角/标题条/三钮/ESC）全有 -->
<ui:ChromeDialogWindow x:Class="YourApp.SomeWindow"
    xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
    Title="标题" Width="720" Height="560" Resizeable="True">
```

**WinForms**（引工程，控件直接 new）

```csharp
var btn = new KxPillButton { Text = "人工补录", Variant = KxPillVariant.Ok, Size = new Size(88, 30) };
var input = new KxPillInput { PlaceholderText = "请输入序列号" };
```

## Agent 语义索引（agent-index，V1.14.2 / V2.10.2）

> **AI Agent 找控件的第一入口**：库内标识符是英文（`KxStatusDot` / `BrandGridHeader`），
> 宿主需求是中文（"状态灯""表格列头"），`agent-index` 就是这座桥。

```powershell
# 中文需求 → 控件名 + 匹配分 + 卡片路径（未命中才允许自绘）
python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --find "工位卡片 状态灯"

# 改过控件/样式键/overrides 后重建，并跑门禁（别名覆盖 / 悬空条目 / 注释过时）
python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --build
python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check
```

| 文件 | 用途 | 谁改 |
| --- | --- | --- |
| `agent-index/UI_INDEX.md` | 单页速查（全部控件 + 可检索样式键 + 中文别名） | 脚本生成，**勿手改** |
| `agent-index/cards/{wpf,winforms}/*.md` | 详情卡（意图 / 依赖属性 / 最小用法 / 源码位置） | 脚本生成，**勿手改** |
| `agent-index/ui-index.json` | 机器数据（`--find` 的输入） | 脚本生成，**勿手改** |
| `agent-index/overrides.json` | **唯一手工文件**：中文别名 + 一句话意图 + 不要用于 | 人 / Agent，新增控件时补一条 |

- 控件与样式键清单不另写解析器：`kx_ui_index.py` 复用 `kx_ui_audit.collect_library_classes/styles`。
- 语义优先从源码注释抽（`【干什么】【怎么用】【为什么】`），所以**写清这三段等于自动写好索引**；
  `overrides.json` 只放源码里没有的信息。
- 未写别名的样式键不进 `--find` 排序（避免主题 Brush 噪声），仍可在 `ui-index.json` 里 grep。
- `--check` 返回非 0 即索引已腐烂（改名/删除控件没同步），提交前必须修到 0。

## 控件画廊（图怎么来的）

[GALLERY.md](GALLERY.md) 里的图**不是设计稿**，是库里两个离屏渲染工具对真实控件的截图：

```powershell
# WPF 侧（离屏 RenderTargetBitmap，2× 像素，不开窗抢焦点）
dotnet build Kaleidoscope.UI/tools/KxGallery/KxGallery.csproj
Kaleidoscope.UI/tools/KxGallery/bin/Debug/net472/KxGallery.exe Kaleidoscope.UI/docs/gallery

# WinForms 侧（真窗体 PrintWindow，重叠控件的 Z 序才不会被画反）
dotnet build Kaleidoscope.UI/tools/KxGalleryWin/KxGalleryWin.csproj
Kaleidoscope.UI/tools/KxGalleryWin/bin/Debug/net472/KxGalleryWin.exe Kaleidoscope.UI/docs/gallery
```

- 图里的控件顺序与 `GALLERY.md` 表格**逐行对应**；加一组图 = 在 `Program.cs` 里加一段 `Section(...)`。
- 工具只依赖库源码本身，不依赖任何宿主，**改完库顺手重跑一遍**就能确认"样子没变坏"。

## 跨栈共享层（V1.7.0 / V2.6.0）

算法/纯逻辑放 `Shared/`，两平台 csproj 用
`<Compile Include="..\Shared\XXX.cs" Link="Shared/XXX.cs" />` 链接**同一个文件**
（不复制、不各自维护一套），与库既有"源码只有一份"策略一致。

| 文件 | 内容 | 两栈入口 |
| --- | --- | --- |
| `Shared/KxFrostCore.cs` | 毛玻璃内核：`KxFrostSettings`（ScaleDown/Radius/Passes/TintArgb + `ForTheme`）+ `KxFrostCore.Process / Downscale / BoxBlur / ApplyTint`；零 UI 框架依赖、零 `System.Drawing`，只吃 BGRA32 `byte[]` | WinForms `WinForms/KxFrost.cs`、WPF `WPF/Views/KxWpfFrost.cs` |
| `Shared/KxIconButtonCore.cs` | 图标按钮动效关键帧/缓动/时长/涟漪与光弧几何 | 两栈 `KxIconButton` |
| `Shared/KxIconGeometry.cs` | 图标 24 网格坐标 + path 文本（齿轮等形状的唯一事实源） | 两栈 |
| `Shared/KxClockDialCore.cs` / `KxCalendarGridCore.cs` / `KxDateTimePickerLayout.cs` | 日期时间控件的表盘几何、42 格日历、尺寸常量 | 两栈 `KxDateTimePicker` |

**新增共享文件的红线**：只放不依赖 WinForms/WPF 类型的代码（`byte[]`、`Span<>`、纯数学）；
一旦 `using System.Drawing` 或 `System.Windows.Media`，它就只能活在某一个平台的工程里。

## 构建

```powershell
# WPF（双目标 net472 + net8.0-windows）
dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj --nologo

# WinForms（双目标 net472 + net8.0-windows）
dotnet build Kaleidoscope.UI/WinForms/Kaleidoscope.UI.WinForms.csproj --nologo
```

**离线工控机裁剪目标框架**：在宿主仓库根的 `Directory.Build.props` 设一行
`<KaleidoscopeUITargetFrameworks>net472</KaleidoscopeUITargetFrameworks>`
（WinForms 侧为 `KaleidoscopeWinFormsTargetFrameworks`），restore/build 就只走 net472，零 NuGet 包；
宿主 csproj 的 `ProjectReference` 写法完全不变。

## V1.6.0 目录重构迁移（老宿主必读）

旧结构：两个平台工程并列在仓库根（`Kaleidoscope.UI/` 与 `Kaleidoscope.UI.WinForms/`）。
新结构：两个工程都收进 `Kaleidoscope.UI/` 下，按平台分子目录。

**只改 csproj 引用路径**，`using`、类型名、DLL 名一律不变：

```xml
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WPF\Kaleidoscope.UI.csproj" />
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj" />
```

## 改库后要做什么

| 改了什么 | 必须同步 |
| --- | --- |
| 新增/改名控件、样式键，或改可复用行为 | `agent-index/overrides.json` 补一条 → `kx_ui_index.py --build` + `--check`（0 FAIL） |
| 外观/形态有变化 | 重跑两个画廊工具，覆盖 `docs/gallery/`（否则 GALLERY.md 的图会说谎） |
| 任何改动 | 本文件相关小节 + `CHANGELOG.md` + 平台的 `README.md`（WPF 的「内容清单」/键契约） |

## 怎么选

- 做 **WPF** 界面（圆角窗基类、标题条、键板样式族）→ 进 [`WPF/`](WPF/README.md)
- 做 **WinForms** 界面（圆角下拉框、胶囊按钮/状态胶囊、组框卡、弹窗外壳、圆角输入框）
  → 进 [`WinForms/`](WinForms/README.md)
- 要 **全屏毛玻璃/模糊背景**（模态弹窗压暗底层）→ 两栈各一行：WinForms `KxFrost`、
  WPF `KxWpfFrost`；算法同一份 `Shared/KxFrostCore.cs`，参数与观感天然一致
- 只想**看效果再决定** → 先翻 [GALLERY.md](GALLERY.md)

两工程互不引用，宿主按自己平台只引一个即可。
