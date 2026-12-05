# Kaleidoscope.UI — 跨平台 UI 控件库总入口

本目录按**平台**分为两个互不依赖的工程。**程序集名与命名空间保持不变**
（仍是 `Kaleidoscope.UI` / `Kaleidoscope.UI.WinForms`），宿主代码零改动，只改 csproj 引用路径。

| 平台 | 目录 | 程序集 | 目标框架 | 详细文档 |
| --- | --- | --- | --- | --- |
| WPF | `WPF/` | `Kaleidoscope.UI` | net472 + net8.0-windows | [WPF/README.md](WPF/README.md) |
| WinForms | `WinForms/` | `Kaleidoscope.UI.WinForms` | net472 + net8.0-windows | [WinForms/README.md](WinForms/README.md) |
| **共享** | `Shared/` | （不单独出程序集） | 两平台 csproj **链接同一份源文件** | 下文「跨栈共享层」 |

## 跨栈共享层（V1.7.0 / V2.6.0）

算法/纯逻辑放 `Shared/`，两平台 csproj 用
`<Compile Include="..\Shared\XXX.cs" Link="Shared/XXX.cs" />` 链接**同一个文件**
（不复制、不各自维护一套），与库既有"源码只有一份"策略一致。

当前有：

| 文件 | 内容 | 两栈入口 |
| --- | --- | --- |
| `Shared/KxFrostCore.cs` | 毛玻璃内核：`KxFrostSettings`（ScaleDown/Radius/Passes/TintArgb + `ForTheme`）+ `KxFrostCore.Process / Downscale / BoxBlur / ApplyTint`；零 UI 框架依赖、零 `System.Drawing`，只吃 BGRA32 `byte[]` | WinForms `WinForms/KxFrost.cs`、WPF `WPF/Views/KxWpfFrost.cs`（各自只负责截屏 / 位图搬运 / 放大） |

**新增共享文件的红线**：只放不依赖 WinForms/WPF 类型的代码（`byte[]`、`Span<>`、纯数学）；
一旦 `using System.Drawing` 或 `System.Windows.Media`，它就只能活在某一个平台的工程里。

## V1.6.0 目录重构迁移（引用方必读）

旧结构：两个平台工程并列在仓库根（`Kaleidoscope.UI/` 与 `Kaleidoscope.UI.WinForms/`）。
新结构：两个工程都收进 `Kaleidoscope.UI/` 下，按平台分子目录。

**只改 csproj 引用路径**，`using`、类型名、DLL 名一律不变：

```xml
<!-- WPF 宿主 -->
<!-- 旧：..\ThirdParty\kaleidoscope\Kaleidoscope.UI\Kaleidoscope.UI.csproj -->
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WPF\Kaleidoscope.UI.csproj" />

<!-- WinForms 宿主 -->
<!-- 旧：..\ThirdParty\kaleidoscope\Kaleidoscope.UI.WinForms\Kaleidoscope.UI.WinForms.csproj -->
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj" />
```

目标框架裁剪属性名与语义不变：

- WPF：`KaleidoscopeUITargetFrameworks=net472`
- WinForms：`KaleidoscopeWinFormsTargetFrameworks=net472`

## 构建

```powershell
# WPF（双目标 net472 + net8.0-windows）
dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj --nologo

# WinForms（双目标 net472 + net8.0-windows）
dotnet build Kaleidoscope.UI/WinForms/Kaleidoscope.UI.WinForms.csproj --nologo
```

## 怎么选

- 做 **WPF** 界面（圆角窗基类、标题条、键板样式族）→ 进 [`WPF/`](WPF/README.md)
- 做 **WinForms** 界面（圆角下拉框、胶囊按钮/状态胶囊、组框卡、弹窗外壳、圆角输入框）
  → 进 [`WinForms/`](WinForms/README.md)
- 要 **全屏毛玻璃/模糊背景**（模态弹窗压暗底层）→ 两栈各一行：WinForms `KxFrost`、
  WPF `KxWpfFrost`；算法同一份 `Shared/KxFrostCore.cs`，参数与观感天然一致

两工程互不引用，宿主按自己平台只引一个即可。
