# Kaleidoscope.UI — 跨平台 UI 控件库总入口

本目录按**平台**分为两个互不依赖的工程。**程序集名与命名空间保持不变**
（仍是 `Kaleidoscope.UI` / `Kaleidoscope.UI.WinForms`），宿主代码零改动，只改 csproj 引用路径。

| 平台 | 目录 | 程序集 | 目标框架 | 详细文档 |
| --- | --- | --- | --- | --- |
| WPF | `WPF/` | `Kaleidoscope.UI` | net472 + net8.0-windows | [WPF/README.md](WPF/README.md) |
| WinForms | `WinForms/` | `Kaleidoscope.UI.WinForms` | net472 + net8.0-windows | [WinForms/README.md](WinForms/README.md) |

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

两工程互不引用，宿主按自己平台只引一个即可。
