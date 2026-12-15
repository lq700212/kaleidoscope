# Kaleidoscope.UI.WinForms

> WinForms 侧的圆角/胶囊控件族（与 `Kaleidoscope.UI`（WPF 版）平行）。
> **给宿主一句话**：想让 WinForms 界面的按钮/输入框/下拉框变成胶囊、弹窗变成圆角，
> 引本工程 + 调两个入口即可，**不用自己写 Region 裁剪**。
>
> **找控件先查索引**：`python ../WPF/tools/kx_ui_index.py --find "<中文需求>"`
> （中文别名 → 控件名；命中读 `../agent-index/cards/winforms/<名字>.md`）。
> **看效果**：[`../GALLERY.md`](../GALLERY.md) 的「WinForms 侧」段（胶囊按钮 / 圆角输入 / 分组卡片实拍）。

## 为什么有这个库

WinForms 里"圆角"有三个坑，全是实测踩出来的（2026-12-03，IrisVision 圆角改造）：

| 坑 | 现象 | 结论 |
| --- | --- | --- |
| **Region 裁不动系统边框** | 给 TextBox 套 Region，`FixedSingle` 的那条边框线**仍是直角**（裁完还留半截残线，比不裁更难看） | TextBox / ComboBox 必须**自绘** |
| **Region 裁不动系统箭头** | 给 ComboBox 套 Region，下拉箭头**仍是直角**（箭头那个直角方块特别显眼） | ComboBox 必须**自绘**（整体替换） |
| **Region 裁掉系统标题栏** | 给 `FixedDialog` 弹窗套 Region，**系统标题栏整条消失**（只剩客户区） | 要圆角的弹窗必须 `FormBorderStyle=None` + **自绘标题栏** |

另外两个实测结论：

- **自绘控件必须自己套 Region**：自绘只画了圆角路径，四角外是"空洞"，
  不裁会露出底层色块（深色主题下表现为黑角残影）。
- **大容器不能裁**：布局容器（Panel / TableLayoutPanel）裁成胶囊后，
  整窗会被一个巨大圆弧切开、内容被切掉一块。

## 内容清单（V1.1.0，V1.5.0 / V1.6.0 增补）

| 类 | 干什么 | 典型用法 |
| --- | --- | --- |
| `KxRoundPath` | 圆角/胶囊路径构建（**唯一事实源**） | 圆角半径钳制、胶囊半径 = 短边一半 |
| `KxPillButton` | 自绘胶囊按钮（可换肤/描边/悬停态/**语义档 Variant**） | 主按钮、次按钮、OK/NG 语义按钮 |
| `KxPillPanel` | 自绘圆角/胶囊色块（+文字） | OK/NG 徽标、状态胶囊 |
| `KxPillDisplay` | 自绘圆角**只读**展示框 | 扫码枪 SN 显示框、只读参数位 |
| `KxPillComboBox` | 自绘圆角下拉框（自绘箭头 + **数据绑定/占位提示/项数封顶滚动**） | 型号/参数下拉 |
| `KxPillInput` | 自绘圆角输入框（外壳自绘 + 内嵌原生 TextBox） | 登录框、配置输入框 |
| `KxPillApplier` | 批量圆角应用器（给纯色控件裁 Region） | 一次调用给整窗套圆角 |
| `KxPillInputConverter` | 运行时给原生 TextBox **套壳** | 不想改 Designer 的宿主 |
| `KxRoundForm` | 圆角弹窗基类（无边框 + 自绘标题栏 + 三系统钮） | 所有弹窗的基类 |
| `KxCloseButton` | 自绘关闭按钮（✕ 自绘两条对角线，**悬停整块变红**） | 圆角弹窗右上角 |
| `KxTopCornerRegion` | 给标题栏套"顶部两角圆"的 Region | 圆角弹窗的标题栏 |
| `KxDropList` | **自绘圆角下拉列表**（ToolStripDropDown + 全自绘行 + 滚动条） | 圆角下拉的弹出列表 |
| `KxDropDownRound` | **给任意 `ToolStripDropDown` 套圆角外壳**（窗口 Region + 可选 AA 描边） | 自绘复杂下拉（多列/勾选/富项） |
| `KxPillLabel` | **自绘圆角/胶囊色块标签**（继承 Label） | OK/NG 徽标、状态灯 |
| `KxStatusPill` | **语义状态胶囊**（圆点+文字+自动量宽；配方 A 铺父底 / 配方 B 叠图硬裁） | 运行状态、通讯状态、NG 原因 |
| `KxGroupCard` | **组框卡**（圆角面板 + 悬浮胶囊标题，标题挂父容器跨边框） | 配置页分组、看板分区 |
| `KxTitleGlyph` | **标题图标族**（15 种 GDI+ 手绘字形 + DrawBadge 徽标） | 弹窗标题条、卡片、任意标题区 |
| `KxTitleBar` | **通用标题栏控件**（V1.8.5）：0° 横向渐变 + 图标/主副标题 + 可选内置系统三键 + 拖动/双击最大化 + 底部 1px 分隔线，全属性可覆盖；**V1.14.5 实现 `IKxBackdropProvider`**（`PaintBackdropBehind` 用本体同一段渐变给下级控件垫底）+ `PaintGradientSlice(g, targetInBar)` 开放渐变算法 + `HostArea` **恒 `Color.Transparent`**（`EnsureHostArea` 每次重建都设透明并挂 `Paint` 兜底切片）——宿主的图标按钮放进去**零配置**就与渐变逐像素连续 | 无边框自绘标题窗、UIForm 标题区覆盖层、普通渐变标题条 |
| `KxDialogChrome` | **挂件式弹窗外壳**（圆角+渐变标题条+图标+系统钮，零 SunnyUI、不改继承） | 存量 Form 一行 Attach |
| `KxThemeTokens` | 双栈语义色板（与 WPF 键板同语义键）+ **宿主覆盖层（V1.3.1：SetToken / ResetOverrides / Version）** | 取色唯一入口；宿主调色板从这里注入 |
| `KxFrost` | **屏幕毛玻璃背景**（V1.7.0：截屏 → 缩图 + 多遍盒式模糊 + 叠磨砂色，返回小图；V1.8.1 加 `CreateBackdropFromCapture` + 帧采样去重） | 全屏模态弹窗压暗底层；与 WPF `KxWpfFrost` 共用 `../Shared/KxFrostCore.cs` 内核 |
| `KxCaptureGuard` | **截图捕获排除守卫**（V1.8.1：`WDA_EXCLUDEFROMCAPTURE` + `DwmFlush`；V1.8.2 起只在**补帧截屏的那一瞬间**生效，默认不周期刷新，不会让弹窗长时间对截图工具不可见） | `KxFrostForm` 内部用；自定义截屏也可用 |
| `KxFrostForm` | **全屏毛玻璃弹窗基类**（V1.8.0：截屏/模糊/淡入淡出/关闭动画内置；V1.8.1 真·实时刷新；**V1.8.2 默认改按需刷新**：打开截首帧 + 最小化恢复/宿主 `RefreshLiveFrameNow()` 补帧，`LiveRefresh` 默认 false；显式开启才 300ms 周期） | 新弹窗从零写时继承；子类只管内容区 |
| `KxFrostDialog` | **存量弹窗一行包装**（V1.8.0：垫一个全屏毛玻璃 owner，弹窗本身零改动；V1.8.2：按需补帧——最小化移出屏幕暂停、恢复时补一帧，`dialog.Shown` 注册弹窗句柄避免自糊） | 设计器窗体/`FixedDialog` 不想改继承 |
| `KxClockDial` | **真实双针时钟表盘**（V1.12.0：单环 1~12 + 60 刻度 + 时针/分针，拖动选针、可转多圈跨日） | `KxDateTimePicker` 内部用；也可单独嵌在自定义弹层里 |
| `KxDateTimePicker` | **日期 + 时间一体选择器**（V1.12.0：自带 190×40 输入框 + 下拉卡片，日历 + 双针时钟） | 查询区间、计划时间等需要精确到分钟的表单 |
| `KxIconButton` | **圆形图标按钮**（V1.9.0：Spin/Wobble/Flip/Nod 语义动效 + 涟漪 + 按压回弹 + 悬停柔光/描边 + Badge 状态点 + IsNudging 提醒循环；V1.10.0 加角色等级文字；**V1.14.5 起垫底三级优先级**：① 宿主显式 `PadPainter`（`Action<Graphics,Rectangle>`）→ ② 沿父链自动找最近的 `IKxBackdropProvider`（`KxTitleBar` 已实现）→ ③ 父链第一个不透明纯色〔旧行为〕；任一级抛异常吞掉继续降级——**放在标题栏/渐变容器里不用写任何代码**） | 标题栏【登录】【设置】、工具栏图标入口 |
| `KxBackdropProvider` | **背景垫底提供者接口**（V1.14.5）：`IKxBackdropProvider.PaintBackdropBehind(g, target)` + 静态解析器 `KxBackdrop.FindProvider(control)`（沿父链上溯，最高 32 层防环）+ `KxBackdrop.ComputeOrigin(child, ancestor)`（父链累加 `Left/Top` 得相对原点，**不用 `PointToScreen`**——无窗口句柄时返回伪值）。`KxIconButton`/未来的自绘控件都通过它取"我背后的真实背景" | 自定义渐变/图片容器给子控件垫底（实现一次，全容器内控件通吃） |
| `KxSettingsButton` | **设置按钮预设**（V1.13.0：齿轮 + Spin，34px 壳 / 图标占比 0.6，与 WPF `Views.KxSettingsButton` 同源同参） | 标题栏【设置】、任意"打开设置"入口 |

## KxDateTimePicker 用法（V1.12.0，最省心版）

```csharp
var start = new KxDateTimePicker
{
    Location = new Point(24, 24),
    Value = DateTime.Now,          // 唯一必填
};
Controls.Add(start);

// 取值 / 监听（日期与时分即时写回，不用等"确定"）
DateTime? picked = start.Value;
start.ValueChanged += (s, e) => DoQuery(start.Value);
```

- **输入框尺寸已内建**（`Width=190`、`Height=40`，来自 `Shared/KxDateTimePickerLayout.cs`），
  宿主不要写尺寸；确实要改就显式赋 `Width` / `Height` 覆盖。
- 点整个输入框弹出卡片：左日历右时钟，底部「今天 / 现在」两键（**无「完成」键**：
  选择即生效），`Esc` 或点卡片外部收起。两键是 `KxPillButton` 自绘圆角
  （半径取 `KxDateTimePickerLayout.BottomButtonCornerRadius`，1px `InputBorder` 描边），
  悬停底色 `ButtonSecondaryHoverBg` 且描边转主色。
- 表盘只有一组 1~12 与长短双针：按下后拖哪根由距离决定（两针重合时内圈时针、外圈分针），
  时针转过 12 点自动翻转上午/下午，再转一圈到次日同一时刻；点顶部「上午 / 下午」标签平移 12 小时。
- 可选 `MinValue` / `MaxValue` / `DisplayFormat` / `PlaceholderText`，事件 `PopupOpened` / `PopupClosed`。
- 颜色全走 `KxThemeTokens`，需要跟宿主换肤时调 `KxThemeTokens.SetToken(...)`；控件不自带主题键。
- 两栈算法唯一事实来源是 `../Shared/KxClockDialCore.cs`，本栈只负责 GDI+ 绘制与鼠标事件。

## 【核心铁律】Region 与绘制路径必须完全一致（V1.3.0 定稿）

自绘控件同时做两件事：① 按路径 `FillPath` 画外观；② 按**同一个**路径设 `Region` 裁剪。
Region 是 **1-bit 硬裁剪**，两者差一点就会出问题：

| 口径 | 结果（实拍） |
| --- | --- |
| Region 半径比绘制大/小 | 端头错位 —— 序列号框只剩上半圆 |
| Region 尺寸比绘制大（外扩） | 超出控件矩形被系统裁切 → 切口留半透明淡边 —— MES 地址框右侧圆弧断开 |
| Region 尺寸比绘制小（内缩） | 描边被切、端头外露深色块 |
| **Region 与绘制完全一致** | **端头完整半圆、无锯齿、无残缺** ✓ |

配套三条：

1. **描边画在「内缩 1px 的路径」上**（`KxRoundPath.StrokePath`）——
   1px 的 `Pen` 画在路径中线上会有一半落在 Region 外 → 被硬裁成锯齿。
2. **胶囊分支判定按「半径 == 短边一半」**（不是 `d >= height`）——
   后者在 Region 与绘制尺寸差 1~2px 时会让两者走**不同分支** → 形状不同 → 端头错位。
3. **纯色控件不要用 Region 裁**（裁出来是"直线 + 一小段弧"的**假圆角**，
   视觉上是"鼓包"）→ 用库内自绘控件（`KxPillLabel` / `KxPillButton` / `KxPillPanel`）。

## 【核心铁律】字体所有权：借用引用绝不 Dispose（V1.6.2 定稿）

WinForms 控件**继承父容器字体时返回的是父容器/窗体的同一个 `Font` 对象引用**（不是克隆）。
自绘控件内部缓存"加粗副本"时必须区分两类：

| 来源 | 例子 | 归属 | 能否 Dispose |
| --- | --- | --- | --- |
| **借用引用** | `Font.Bold == true` 时直接缓存 `Font` | 父容器 / 窗体 / 宿主 | **绝对不能**（释放后 `parent.Font.Height` 抛「参数无效」） |
| **自建副本** | `new Font(Font, FontStyle.Bold)` | 本控件 | 可以（且应在字体变化/Dispose 时释放） |

判定所有权靠**显式布尔标志**（`KxPillButton._boldFontOwned`），不能靠"对象引用是否变化"
——前后两次 `Font` 不是同一对象时，旧对象仍可能是外部传入的借用引用。

> **事故背景（IrisVision `DeveloperModeForm` 实拍）**：GroupBox 设 10pt Bold → 内部
> `KxPillButton` 设 9pt → 旧实现把借用的 GroupBox 字体当加粗副本 Dispose → 随后
> `Label.AutoSize` 触发 `GroupBox.DisplayRectangle → Font.GetHeight` 抛
> `ArgumentException: 参数无效`，整个窗体构造失败。**新增自绘控件凡缓存字体，照此办理。**

## 下拉框：为什么是「外壳 Panel + 内嵌 ComboBox」（V1.3.0 实测定稿）

原生 ComboBox 的**编辑区、下拉箭头、焦点框全是系统绘制**的，
Region 裁不动、UserPaint 也盖不住。实测的四条硬伤：

| 现象 | 根因 | 本库方案 |
| --- | --- | --- |
| 自绘的圆角被擦成直角/空白 | 系统 WM_PAINT 在我们的 OnPaint **之后**执行 | 换外壳模式，彻底不与系统绘制共处 |
| 有焦点时多一圈 accent 蓝框 | 焦点框画在**非客户区** | 外壳自绘焦点态；内层隐藏 → 无焦点框 |
| 设 Height=28 实际只有 26 | ComboBox 高度被系统钳制（PreferredHeight=28） | 外壳高度不受钳制 |
| 端头外露深色块 / 描边被切成锯齿 | Region 与绘制路径半径不同心 | `OuterRegion` 与 `InnerPath` **同源** |

**外壳模式下内层 ComboBox 只承担数据与事件**，下列成员全部转发，宿主零改动：
`Items` / `SelectedIndex` / `SelectedItem` / `SelectedText` / `DropDownStyle` /
`DropDownWidth` / `ItemHeight` / `FormattingEnabled` / `SelectedIndexChanged`。

## 形状自动分档（`KxPillShape.Auto`，推荐批量套圆角时用）

胶囊 = 两端半圆，**视觉本质是"细长控件"**。硬套到别的形状上会出洋相：

| 控件 | 尺寸 | 硬裁胶囊的结果 | Auto 档的判定 |
| --- | --- | --- | --- |
| 按钮 | 88×30 | 正常胶囊 ✓ | 胶囊（高≤44、比例≤2.2） |
| 点位格子卡片 | 92×72 | **椭圆**（短边两端各切一大弧，像压扁的球）✗ | 圆角矩形（高>44） |
| 长条 | 300×40 | **椭圆** ✗ | 圆角矩形（比例>2.2） |
| 勾选框 | 13×13 方框 | **四角全缺** ✗ | **一律不裁**（方/圆控件） |

判据两条（`KxPillApplierOptions`）：
- `AutoMaxPillHeight`（默认 44）：控件越高越不可能是胶囊；
- `AutoShapeRatio`（默认 2.2）：长边/短边超过就不是胶囊。

## 弹窗圆角的标准做法（照抄即可）

```csharp
// ① 弹窗继承 KxRoundForm（标题栏/圆角/系统钮全内置）
// ② 已有横幅标题栏的弹窗（LoginForm 等）：
UiRound.EnsureCloseButton(this, pnlHeader);   // 右上角补关闭钮
KxTopCornerRegion.Apply(pnlHeader, 14);        // 标题栏顶部两角圆
// ③ 没有横幅的弹窗：MakeFormRound 一步到位（补标题栏 + 关闭钮 + 圆角 + 内容圆角）
```

**四个必须知道的坑（全是实拍踩出来的）**：

1. **窗体圆角会裁掉右上角**，而标题栏是子控件（独立 HWND）——必须给标题栏
   **单独套"顶部两角圆"的 Region**（`KxTopCornerRegion`），否则右上角一块颜色不对的方块。
2. **关闭钮不能 Dock=Right**（会贴到最右、正好落在圆角裁掉的区域里）；
   Dock 布局还忽略 Margin → 用 **Dock=None + 绝对定位**（距右 16px > 圆角半径 14）。
3. **关闭钮要自己铺底色**（`NormalBackColor` 传横幅实际色）：自绘控件不在 OnPaint 里
   铺底，WinForms 会用 BackColor 兜底，而 BackColor 可能被换肤刷成白色 → 白方块。
4. **关闭钮的 z-order 要在最上层**：横幅里的标题 Label 是 Dock=Fill（铺满整条），
   会把关闭钮盖住 → `SetChildIndex(btnClose, 0)`。

**再加三条 V1.3.0 的坑（同样有实拍坐实）**：

5. **自绘铺底色必须 `SmoothingMode.None`**：GDI+ 在抗锯齿模式下 `FillRectangle`
   会把边界像素做半透明混合 → 控件边缘出现 1px 浅色竖线（实拍：关闭钮左侧白线）。
6. **Region 必须与绘制路径同源**：`OuterRegion` 直接用 `InnerPath` 的路径，
   不得用 `RoundRect` 重建（半径二次钳制会产生偏移 → 描边被切、圆角缺一块）。
7. **系统弹出列表的圆角做不到**：ComboBoxLBox 会重设自己的 Region，
   四组方案（立刻套/延迟套/摘边框/子类化 WM_PAINT）实测全部失败 →
   用 `KxDropList` 自绘列表。

**再加两条 V1.3.0 的坑**：

8. **纯色控件用 Region 裁出的是"假圆角"**：系统按矩形画底色，Region 只是把四角
   "切掉"→ 边缘是直线 + 一小段圆弧，视觉上是**鼓包**（实拍：OK/NG 徽标端头）。
   真圆角必须**自绘**（`KxPillLabel` / `KxPillButton`）。
9. **内层原生控件要完全隐藏**（1×1 且在控件外）：放在外壳下方会露白条、
   进无障碍树（自动化会把它当独立控件暴露）、鼠标移上去误触发。

## 怎么接（两步）

### ① 引用

```xml
<!-- 老式 csproj（net472）：ProjectReference 会自动挑 net472 产物 -->
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj">
  <Project>{22222222-3333-4444-5555-666666666666}</Project>
  <Name>Kaleidoscope.UI.WinForms</Name>
</ProjectReference>
```

> **WinForms 宿主绝不要引用 `Kaleidoscope.UI`（WPF 版）**——那个工程的 XAML/BAML
> 资源只对 WPF 宿主有意义，引用它会白带一堆 BAML 资源进包（纯浪费）。
> 两栈视觉口径由 `KxThemeTokens` 的**同名语义键**对齐。

### ② 用

```csharp
using Kaleidoscope.UI.WinForms;

// ① 弹窗：继承 KxRoundForm，标题栏/圆角/关闭钮全内置
public partial class MyDialog : KxRoundForm
{
    public MyDialog() { InitializeComponent(); }
    protected override void OnFirstShow() { }        // 首显一次性装配
    protected override void OnAfterThemeApply() { }   // 换肤可重刷
}

// ② 已有窗体：批量套圆角（纯色控件裁 Region；系统边框控件自动跳过）
KxPillApplier.Apply(this, KxPillApplierOptions.CapsuleDefault);

// ③ 原生 TextBox 想变圆角但**不改 Designer**：运行时套壳
//    （原控件原地保留，事件/数据绑定/焦点/PasswordChar 全部不变）
KxPillInputConverter.ApplyAll(this);

// ④ 需要完全自绘时：直接用自绘控件（V1.3.1 起颜色缺省跟主题，不用逐个传）
var btn = new KxPillButton { Text = "确定" };
var input = new KxPillInput { PlaceholderText = "请输入序列号" };
var cmb = new KxPillComboBox { Location = ..., Size = ... };   // DropDownList 语义
cmb.Items.Add("Left"); cmb.SelectedIndex = 0;
string picked = cmb.Text;                                        // V1.3.1 起可用

// V1.6.0：数据绑定 + 占位 + 项数封顶（完整清单见下方 V1.6.0 小节）
cmb.DataSource = deviceList;
cmb.DisplayMember = "Name";
cmb.ValueMember = "Id";
cmb.PlaceholderText = "请选择设备";
cmb.MaxDropDownItems = 8;

// V1.7.0：全屏毛玻璃背景（模糊算法在 Shared/KxFrostCore.cs，与 WPF 侧同一份）
var backdrop = KxFrost.TryCreateBackdrop(this, KxFrostOptions.ForTheme(AppTheme.IsDark));
// 返回的是 1/ScaleDown 小图；绘制时用 KxFrost.Upscale(backdrop, targetSize) 或 GDI+ 拉伸
```

### ③ 宿主有自己的调色板？接主题桥（V1.3.1，必读）

车间现场的宿主几乎都有一套自己的主题（HJVision 是 `AppTheme`，IrisVision 是
`KxThemeTokens` 直用）。**不要改库源码去适配某个宿主**，在宿主主题切换处注入：

```csharp
// 宿主：主题切换时把自有调色板按语义键灌进库（深浅两套一起给）
AppTheme.Changed += (s, e) => SyncKxTokens(AppTheme.IsDark);

private static void SyncKxTokens(bool dark)
{
    // 浅色值 / 深色值成对给；库内部按当前 IsDark 自动取
    KxThemeTokens.SetToken(KxToken.FormBg,     AppTheme.FormBg(false),     AppTheme.FormBg(true));
    KxThemeTokens.SetToken(KxToken.PanelBg,    AppTheme.PanelBg(false),    AppTheme.PanelBg(true));
    KxThemeTokens.SetToken(KxToken.InputBg,    AppTheme.InputBg(false),    AppTheme.InputBg(true));
    KxThemeTokens.SetToken(KxToken.InputBorder,AppTheme.GridLine(false),   AppTheme.GridLine(true));
    KxThemeTokens.SetToken(KxToken.Accent,     AppTheme.Accent(false),     AppTheme.Accent(true));
    // …按需补充其余语义键（Fore/Muted/Border/StatusOk/Warn/Ng …）

    KxThemeTokens.SetIsDark(dark);   // 最后切深浅：自增 Version 并广播 Changed
}
```

**必须遵守的三条**：

1. **`SetToken` 给的是"两套值"**，不是"当前值"——宿主在浅色下调一次也要把深色值带上；
   否则深色切换后库仍拿浅色值。
2. **`SetIsDark` 放最后**：它负责自增 `Version`、广播 `Changed`；先切后设会让控件用
   旧色重绘一次（能看到闪一下）。
3. **`InputBg` 必须是实底**：`TextBox`/`ComboBox` 不支持透明底色，给 `Color.Transparent`
   会被库退回 `SystemColors.Window`（防御已内置，但视觉会与宿主不一致）。


## 全屏毛玻璃背景 `KxFrost`（V1.7.0）

**干什么**：把"当前屏幕内容"截下来 → 缩小 → 多遍盒式模糊 → 叠一层磨砂色，得到一张
低分辨率背景图。典型用途：全屏模态弹窗把底下的界面糊成雾面、只突出自己的表盘/卡片。
算法内核 `KxFrostCore` 在 `Kaleidoscope.UI/Shared/`，**WPF 侧 `KxWpfFrost` 链接同一份源文件**
（参数、观感天然一致，不存在两套实现漂移）。

**怎么用（一行）**：

```csharp
// 截图失败（锁屏 / 远程桌面）返回 null，宿主回退纯色即可
var backdrop = KxFrost.TryCreateBackdrop(this, KxFrostOptions.ForTheme(AppTheme.IsDark));
if (backdrop != null)
{
    _backdrop = KxFrost.Upscale(backdrop, ClientSize);   // 预放大，绘制时 DrawImageUnscaled 零插值
    backdrop.Dispose();                                  // Upscale 返回新图，小图用完即释放
}
```

**默认参数（实拍定档，别随手改）**：`2×` 缩图 · 半径 `3` · `2` 遍；
磨砂色浅色 α90 `(90,244,248,252)` / 深色 α100 `(100,20,26,36)`，由
`KxFrostOptions.ForTheme(isDark)` 给出。再淡看不出糊、再浓白底糊成纯白。
需要自定义就改 `KxFrostOptions` 的 `ScaleDown/Radius/Passes/Tint`（内部自动钳到安全范围）。

**分层**：`KxFrostCore` 只做纯 `byte[]` 算法（零 `System.Drawing`、零 UI 框架依赖，
net8 目标也能链接）；`KxFrost` 这一层负责截屏（`Graphics.CopyFromScreen`）、
`LockBits` 搬运（直接用 `BitmapData.Stride`）和 GDI+ `HighQualityBicubic` 放大。
`TryCreateBackdrop` 截屏失败返回 `null`、不抛异常；`CreateBackdrop` 失败抛异常。

## 全屏毛玻璃弹窗 `KxFrostForm` / `KxFrostDialog`（V1.8.0；V1.8.1 实时刷新；V1.8.2 默认按需刷新）

`KxFrost` 只给"一张模糊图"，背景绘制、淡入淡出、关闭动画还得宿主自己写。
V1.8.0 把这一整套沉淀成**两个开箱即用的弹窗入口**；V1.8.1 曾把"一次性快照"升级为真·实时毛玻璃，
**V1.8.2 按现场反馈改回"按需刷新"**——V1.8.1 的 300ms 周期有两个硬伤：
① 多层毛玻璃弹窗各自轮询、各自只排除自己，A 的截图把 B 截进背景、B 又截到 A 的新背景，帧帧不同 = **背景一直闪**；
② 每帧都要设 `WDA_EXCLUDEFROMCAPTURE`，窗口约 1/3 时间对截图工具不可见，两层叠加时**用户截图几乎必丢当前弹窗**。
所以默认只在"打开首帧 + 最小化恢复 + 宿主显式请求"时截屏；确需背景持续跟变的宿主可显式 `LiveRefresh=true`。

| 场景 | 用什么 |
| --- | --- |
| **新弹窗从零写**（自绘内容、全屏遮罩） | 继承 `KxFrostForm` |
| **存量弹窗不想动继承**（设计器画的 `FixedDialog`、带标题栏的普通 Form、`Bounds=WorkingArea` 的全屏窗） | `KxFrostDialog.ShowDialog(dlg, owner)` |

### ① 继承 `KxFrostForm`（新弹窗）

```csharp
public sealed class MyDialog : KxFrostForm
{
    public MyDialog()
    {
        // 内容区 560×560 在屏幕居中；所有控件坐标 = origin + 内容区坐标
        Point origin = CenterContent(new Size(560, 560));
        // …建控件…
    }

    // 截图完成、淡入开始前：启动开场动画 / 设焦点
    protected override void OnFrostReady() { }

    // 关闭请求已受理、淡出前：播"确定"确认动画（可选）
    protected override void OnFrostCloseRequested(DialogResult result) { }

    // 宿主有自己的主题系统时，把深浅色换算成磨砂色
    protected override KxFrostOptions FrostOptions =>
        KxFrostOptions.ForTheme(MyTheme.IsDark);

    // 关闭一律走基类（不要直接赋 DialogResult，否则跳过淡出且可能重复关闭）
    private void OnOk() => CloseWithResult(DialogResult.OK);
}
```

基类内置：全屏无边框 + `TopMost` + 跟随鼠标屏、整屏截图 → 模糊 → 淡入（约 120ms）、
`CloseWithResult` 的 130ms 确认窗口期 + 淡出 + 幂等（动画期间重复调用忽略）、
背景图与 Timer 在 `Dispose(bool)` 统一释放。
截图入口是**公开幂等**的 `PrepareBackdrop()`（`OnShown` 会自动调；需要"弹窗显示前先截"的场景
可提前主动调，见下方红线 3）。
可关：`FrostEnabled=false`（退纯色遮罩）、`FrostFade=false`（无动画）。

**按需刷新（V1.8.2 默认）**：`PrepareBackdrop()` 只截首帧；之后仅在
`ResumeLiveRefresh()`（最小化恢复）或宿主调用 `RefreshLiveFrameNow()` 时补帧。
**`LiveRefresh` 默认 false，`LiveRefreshActive` 默认恒 false 是刻意行为、不是故障**。
需要"背景持续跟变"的宿主可显式打开 `LiveRefresh=true`：淡入到 `Opacity=1` 后起 300ms
`System.Windows.Forms.Timer`，后台重截 → `KxFrost.CreateBackdropFromCapture` → `BeginInvoke` 换图；
静止画面靠 `SamplePixels`/`SamplesEqual` 采样去重，遮罩与弹窗自己靠 `KxCaptureGuard`
在**捕获层**排除（`WDA_EXCLUDEFROMCAPTURE`，作用域只包截屏那一下），不会"越糊越白"。
可调：`LiveRefreshIntervalMs`（120~5000，默认 300）、`RefreshLiveFrameNow()`（立刻补一帧）、
`SuspendLiveRefresh()`/`ResumeLiveRefresh()`（宿主移窗/最小化时用，恢复时补一帧）、
`RegisterExcludedWindow()`/`UnregisterExcludedWindow()`（把额外窗口排除出截图）。
**不支持 `WDA_EXCLUDEFROMCAPTURE` 的系统（Win7 / Win10 <19041）整块关周期刷新**，
退回一次性快照，绝不做"降频实时"。

### ② `KxFrostDialog.ShowDialog`（存量弹窗一行包装）

```csharp
// 改前
using (var dlg = new SettingsForm(cfg)) dlg.ShowDialog(this);

// 改后（只改这一行；dlg 的继承/边框/尺寸/控件/事件全部原样）
using (var dlg = new SettingsForm(cfg)) KxFrostDialog.ShowDialog(dlg, this);
```

内部先显示一个全屏 `KxFrostForm` 遮罩（`Show()` → **立即 `PrepareBackdrop()` 截图/模糊**，
弹窗出现前截到干净界面），再以它为 owner `dialog.ShowDialog(overlay)`——`StartPosition=CenterParent`
相对全屏遮罩天然等于屏幕居中，**不需要也不允许**改 dialog 的 `StartPosition/Location/Size`
（会破坏 `Bounds=WorkingArea` 这类自己定位的全屏窗）。只临时 `dialog.TopMost = true` 并在
`finally` 恢复。

**自带最小化按钮的弹窗自动获得"遮罩跟随"**：`ShowDialog` 订阅 `dialog.Resize`，弹窗最小化时
把遮罩**移到屏幕外**（`-32000,-32000`，尺寸不变）、恢复时移回原屏幕矩形（`SyncOverlayBounds`
幂等 + 已释放防御）；`finally` 先退订再关遮罩。**不能改成 `overlay.Hide()`**——遮罩是弹窗的
owner，Win32 规则"owner 隐藏会连带隐藏 owned windows"，弹窗会从任务栏一起消失、用户无法恢复。
**V1.8.1 起遮罩移出屏幕时同步 `SuspendLiveRefresh()`、移回时 `ResumeLiveRefresh()`**——
遮罩在屏幕外截图会截到桌面空白/黑块，暂停即可；**V1.8.2 默认模式下这次恢复补帧就是
"背景跟变"的唯一入口**（用户切回来看到的是最新背景）。
**V1.8.1 起自动注册弹窗句柄**：`dialog.Shown` 时 `overlay.RegisterExcludedWindow(dialog.Handle)`、
`finally` 退订——否则补帧/周期刷新会把弹窗本身糊进背景（弹窗边缘一圈亮光晕）。
**V1.8.2 起所有遮罩句柄进进程级共享排除表**（`OnHandleCreated` 登记、`OnHandleDestroyed`/`Dispose`
注销）：多层毛玻璃同时存在时一次排除全部遮罩，截到同一张干净底层；普通弹窗只进实例表。

宿主有自己的主题时，在主题初始化/切换处设一次即可，所有调用点不必逐个传参：

```csharp
KxFrostDialog.DefaultOptions = KxFrostOptions.ForTheme(MyTheme.IsDark);
```

### 红线（改这两个类先读）

1. **不要给已继承 `KxFrostForm` 的弹窗再套 `KxFrostDialog`**——会截两次屏、叠两层遮罩。
2. **不要用系统对话框**（`OpenFileDialog`/`FolderBrowserDialog`）——不是 `Form`、有自己的模态循环。
3. **截图必须在弹窗可见之前做**：`KxFrostForm` 的 `PrepareBackdrop()` 是公开幂等的（`OnShown`
   会自动调，只截一次）；`KxFrostDialog` 必须在 `overlay.Show()` 之后、`dialog.ShowDialog()`
   之前主动调一次。WinForms 的 `Shown` 在 `Show()` 返回后才触发——等 `OnShown` 再截，弹窗已经
   在屏幕上，白色边缘会被模糊半径向外扩散成一圈亮色光晕（看起来像给弹窗加了阴影）。
4. **`Form.Opacity` 合法区间 0~1**：淡入先算 `next` 再夹，直接 `+=` 会抛 `ArgumentException`。
5. **遮罩窗与背景图由库释放**，调用方只管 dialog（原 `using` 写法不变）。
6. **弹窗最小化必须让遮罩离场**（V1.8.0 实测）：遮罩是全屏 `TopMost` 窗口，弹窗最小化后它仍盖住
   桌面和任务栏（连任务栏图标都点不到）。`KxFrostDialog` 已订阅 `dialog.Resize` 并把遮罩移到屏幕外
   （`SyncOverlayBounds`）；**绝不要改成 `overlay.Hide()`**——owner 隐藏会连带隐藏 owned 弹窗，
   弹窗从任务栏消失、无法恢复（实测坐实）。
7. **背景刷新四条死穴（V1.8.2，改 `KxFrostForm` 前必读）**：
   ① **默认不跑周期定时器**（`LiveRefresh` 默认 false）——V1.8.1 的 300ms 周期实测导致
      "背景一直闪 + 用户截图时弹窗消失"（多层遮罩互相截入 + WDA 排除占空比过高），
      只有宿主确需背景持续跟变才显式打开。
   ② **必须等 `Opacity=1` 再启动周期刷新**——分层窗口淡入期间 `SetWindowDisplayAffinity`
      可能不生效，截出来会把遮罩自己框进去；`OnFadeTick` 到 1 才 `StartLiveRefresh()`。
   ③ **截图必须排除遮罩 + 所有弹窗**——否则每一帧都把上一帧的毛玻璃截进去，越糊越白
      （自反馈雪崩）。用 `KxCaptureGuard.Exclude(handles)`，**作用域只包 `CopyFromScreen`**
      （~10ms），采样/模糊放在作用域外；多层遮罩靠进程级共享排除表一次排除。
   ④ **不支持 `WDA_EXCLUDEFROMCAPTURE` 的系统（Win7 / Win10 <19041）整块关周期刷新**——
      退回一次性快照，绝不做"降频实时"（会把遮罩糊进背景）。
8. **`KxPillInputConverter` 的壳不参与外部 `Control.Scale`**（V1.8.1）：`KxPillShell` 重写了
   `GetScaledBounds` 返回当前 `Bounds`，几何只由目标 TextBox 驱动（`SyncShellBounds` 幂等）。
   **不要为了"让壳跟随缩放"删掉这个重写**——外部 Scale 再乘一次就是双重放大，壳会盖住旁边控件。
9. **不要给"系统复合控件的内部编辑框"套壳**（V1.8.3）：`ApplyShell` 已加
   `if (parent is UpDownBase || parent is ComboBox) return false;`。
   NumericUpDown / DomainUpDown 内部的 `UpDownEdit` 也是 TextBox 子类，会被 `Collect`
   递归捞到；它的父坐标只有 0~2，套壳后壳左缘（`tb.Left - inset`）会**伸出父控件左边界
   十几像素**，白底把 NumericUpDown 自己画的**左竖线整条盖白**（用户实拍："这个控件左侧
   边框被遮挡了"）。默认 9pt 时 Edit 高 13px（<16 被"太小不套"挡掉），
   一旦宿主屏幕适配/高 DPI 放大到 Edit ≥16px 就必现——**"只有某档分辨率才丢边框"先查这条**。

## V1.6.0 下拉框增强 + `KxDropDownRound`（圆角外壳通用化）

> 背景：宿主（HJVision）里"判定名单/触发字配置"这类复杂下拉是自绘
> `ToolStripDropDown + ToolStripControlHost + Panel`，面板画得再圆，外层 ToolStrip
> 窗口仍是直角矩形。V1.6.0 把这段圆角外壳能力通用化入库存为 `KxDropDownRound`，
> 同时把 `KxPillComboBox` / `KxDropList` 补齐到"能直接替换原生 ComboBox"的程度。

### `KxPillComboBox` 新增能力（只追加，不改既有签名与默认外观）

```csharp
var cmb = new KxPillComboBox { Width = 320, Height = 34 };

// ① 数据绑定（与原生 ComboBox 同语义）
cmb.DataSource    = deviceList;
cmb.DisplayMember = "Name";
cmb.ValueMember   = "Id";
cmb.SelectedValue = "dev2";          // 业务只读写 ValueMember

// ② 占位提示（SelectedIndex = -1 时显示，不影响 Text）
cmb.PlaceholderText  = "请选择设备";
cmb.PlaceholderColor = KxThemeTokens.Get(KxToken.HintFg);

// ③ 项数封顶（默认 8，对齐原生 ComboBox；超出后列表内滚动）
cmb.MaxDropDownItems = 8;
cmb.DropDownHeight   = 0;            // 0 = 按 ItemHeight × MaxDropDownItems 自动算

// ④ 批量填充与查找
cmb.BeginUpdate();
foreach (var x in source) cmb.Items.Add(x);
cmb.EndUpdate();
int i = cmb.FindStringExact("设备三");
int j = cmb.FindString("设备");

// ⑤ 事件（顺序与原生一致：SelectedIndexChanged → SelectionChangeCommitted → DropDownClosed）
cmb.SelectedIndexChanged    += (s, e) => { };
cmb.SelectedValueChanged    += (s, e) => { };
cmb.SelectionChangeCommitted += (s, e) => { };
cmb.DropDownClosed          += (s, e) => { };
```

显示文本统一走 `ItemFormatter > DisplayMember > ToString()` 链（`ItemFormatter` 是新增的
自定义格式化钩子，优先级最高）。**禁用态配色改跟主题**：底色 `InputReadOnlyBg`、
文字/箭头 `Muted`（旧版用 `SystemColors`，深色主题下会是一块浅灰补丁）。

### `KxDropList` 新增能力（`KxPillComboBox` 的弹出列表，也可单独用）

- `MaxVisibleItems`（默认 **10**）：超出后列表高度封顶，面板内滚动，不再随项数无限拉长。
- `DisplayMember` / `Formatter`：数据对象直接入列表，显示文本自动解析。
- **`Font`（V1.6.1）**：列表文字字体。**独立弹出窗口不在宿主控件树里，不显式传会退化成
  系统 9pt 字体**（比宿主小一号）；`KxPillComboBox` 自动透传宿主 `Font`，单独用 `KxDropList`
  时需自己设一次。
- `Closed` 事件：透传给 `KxPillComboBox.DropDownClosed`。
- 右侧 3px 滚动条 + 滚轮滚动 + 键盘选中项自动滚入视野（`EnsureSelectionVisible`）。
- 窗口级圆角：`KxDropDownRound.ApplyWindowRegion` 已内置，四角不再是直角。

### `KxDropDownRound`：任意 `ToolStripDropDown` 的圆角外壳

| 入口 | 用途 |
| --- | --- |
| `Apply(drop, content, radius96)` | 窗口 Region 裁角 + 面板圆角底 + AA 描边（自动配色） |
| `Apply(drop, content, radius96, scale, fill, border)` | 同上，宿主显式指定配色 |
| `ApplyWindowRegion(drop, content, radius96)` | **只裁窗口四角**（内容已自绘的列表用，避免重复画底） |
| `RefreshTheme(content)` | 主题切换后刷新填充/描边（挂了自动订阅的控件无需手动调） |

```csharp
// 复杂下拉：宿主自己拼内容面板
var drop = new ToolStripDropDown { AutoSize = false, Padding = Padding.Empty };
var panel = new Panel { Dock = DockStyle.Fill };
var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty };
drop.Items.Add(host);
KxDropDownRound.Apply(drop, panel, 8);   // 窗口四角 + 面板描边一次到位
```

**五个实现要点**（读源码前先知道）：

1. **Region 是 1-bit 硬裁剪，AA 描边要内缩 1px** —— 裁窗口四角靠 Region（唯一能透出下层的手段），
   视觉平滑靠面板内缩 1px 的 AA 描边，两者半径同源（`KxRoundPath`）。
2. **尺寸在 `Opened` / `SizeChanged` 重设** —— Show 之后 ToolStrip 会重算尺寸，构造期设一次不够。
3. **半径按 96DPI 设计值 × DPI 缩放** —— `scale` 传 0 自动读 `content.DeviceDpi`。
4. **弱键表存参数（`ConditionalWeakTable`）** —— 不占 `Panel.Tag`，控件释放即回收，重复 Apply 幂等。
5. **主题订阅在 `Disposed` 精确退订** —— 静态 `KxThemeTokens.Changed` 不根住已释放控件。

### 目录重构（引用方只改 csproj 一行）

WinForms 工程从 `Kaleidoscope.UI.WinForms/` 移入 `Kaleidoscope.UI/WinForms/`
（WPF 工程同步移入 `Kaleidoscope.UI/WPF/`），**程序集名与命名空间不变**：

```xml
<!-- 旧：..\ThirdParty\kaleidoscope\Kaleidoscope.UI.WinForms\Kaleidoscope.UI.WinForms.csproj -->
<ProjectReference Include="..\ThirdParty\kaleidoscope\Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj" />
```

### 验收记录（2026-12-04，临时 WinForms 探针）

29 项断言全 PASS：DataBinding 读写/`DisplayMember`/`ValueMember`、`FindString*`、占位提示、
禁用态、20 项封顶 8 行（实测 `h=162=8×20+2`）、`KxDropDownRound` Region 跟随尺寸、
深浅主题切换（含展开中列表跟色、深色禁用底 = `InputReadOnlyBg`）、滚动钳到 maxScroll、
命中点选第 3 行、**事件顺序 = `ValueChanged,IndexChanged,Committed,Closed`**、
三张截图目检（浅色/深色/展开中换肤）。

## V1.5.0 能力下沉：状态胶囊 / 组框卡 / 图标族 / 弹窗外壳挂件

> 来源：HJVision 自研四件套（`ThemeStatusPill` / `ThemePillButton` / `ThemeGroupCard` +
> 弹窗外壳能力）在 40+ 窗体跑熟后下沉。**只沉能力、不搬形状**：宿主零改继承链即可用。

```csharp
// ① 状态胶囊（4 档语义；宽度随文本自动量）
var pill = new KxStatusPill { Location = new Point(12, 8) };
parent.Controls.Add(pill);
pill.SetState(KxStatusKind.Ok, "运行中 · 节拍 1.2s");
pill.SetState(KxStatusKind.Ng, "通讯异常", 240);      // 第三参 = 宽度上限
pill.PillOverImage = true;                            // 叠在相机实时画面上时开（配方 B）

// ② 组框卡（悬浮胶囊标题跨在上边框）
var card = new KxGroupCard("设备通讯");
card.Size = new Size(420, 260);
parent.Controls.Add(card);
card.EnsureTitlePill();                               // ← 必须在 Add 之后调
card.SetTitle("设备通讯 · 3 台");                      // 运行中改标题

// ③ 标题图标（15 种；DrawBadge = 半透明白胶囊 + 字形）
KxTitleGlyph.DrawBadge(g, new Rectangle(14, 13, 18, 18), KxTitleGlyphKind.Gear);

// ④ 弹窗外壳挂件（一行给任意 Form 圆角 + 渐变标题条 + 系统钮）
public partial class MyDialog : Form {
    public MyDialog() {
        InitializeComponent();
        var chrome = KxDialogChrome.Attach(this);
        chrome.Glyph = KxTitleGlyphKind.Chart;
        chrome.Subtitle = "只读本机 SQLite · 与 MES 解耦";
        chrome.ShowMinimizeButton = true;
    }
}

// ⑤ 语义按钮（V1.5.0：Variant / Tag 兼容 / AutoLabel / 渐变尾色）
var ok = new KxPillButton { Text = "保存", Variant = KxPillVariant.Ok };
var ghost = new KxPillButton { Text = "取消", Variant = KxPillVariant.Ghost };
var tagOld = new KxPillButton { Text = "删除", Tag = "BtnDanger" };   // 旧宿主 Tag 档自动识别
var label = new KxPillButton { Text = "只读标签", AutoLabel = true }; // 无 Click = 纯展示胶囊
```

**四条注意**：

1. `KxGroupCard.EnsureTitlePill()` 必须在卡片 `Parent` 非空后调（构造期父容器为空，
   胶囊挂不出去）；`ParentChanged/LocationChanged` 库内已自动跟随。
2. `KxStatusPill.PillOverImage=true` 时它的父容器必须是"要透出的图像控件"
   （如 `PictureBox`），Region 硬裁后四角透出的是父控件画面；父容器是纯色面板时用默认配方 A。
3. `KxDialogChrome` 会把 `FormBorderStyle` 改成 `None`（圆角前提），内容区建议 `Dock=Fill`
   自动让位；绝对定位控件需宿主自行下移 `TitleBarHeight`。`Detach()` 还原原始边框。
4. 语义实底按钮（Ok/Danger/Warn）的渐变尾色库内自动派生；只有 Default 档需要
   `GradientEndColor` 时才手动给。

## 三条纪律

1. **胶囊半径恒 = 短边的一半**（`KxRoundPath.Capsule`）。
   禁写"半径 99"——WPF 会把横/纵分别钳到 宽/2、高/2，宽按钮会画成椭圆急收弧
   （HJVision / AIris / Sinan 三家宿主先后踩过）。本库统一按短边一半取，跨栈一致。
2. **自绘控件必须自己套 Region**（`KxPillButton` / `KxPillPanel` / `KxPillDisplay` /
   `KxPillInput` / `KxPillComboBox` 已内置）。不套会露黑角。
3. **布局容器不裁**（Panel / TableLayoutPanel / FlowLayoutPanel / GroupBox / TabControl）。
   要圆角的面板请显式用 `KxPillPanel`。

## 已知限制（V1.6.0）

- **`KxPillComboBox` 只支持 `DropDownList` 语义**（纯选择、不可输入）。内层原生
  `ComboBox` 被藏在 (-10,-10) 且仅 1×1，无法承担文本输入；宿主需要"可输入下拉"
  （如型号模糊匹配）时继续用原生 `ComboBox` + `KxPillInputConverter` 的圆角输入框，
  或在窗体层自己做组合控件。数据绑定（`DataSource/DisplayMember/ValueMember/SelectedValue`）
  已支持，但同样只在选择语义下有效。
- **`KxPillInputConverter` 不处理多行 `TextBox`**（保留原生边框与滚动行为），
  也不处理 `Sunny.UI.UITextBox` 这类复合控件（其内部是 `UIEdit`，套壳会打架）。
- **`KxPillButton` 的 Tag 语义档是"兼容读取"不是新契约**（V1.5.0 起）：
  `BtnGhost/BtnOkLine/BtnDangerLine/BtnOk/BtnDanger/BtnWarn` 六个旧宿主字符串能被识别，
  新代码请直接用强类型 `Variant`；未识别的 Tag 字符串按 `Default` 档处理（不会崩）。
- **`KxDialogChrome` 只接管"窗口外壳"**：不改宿主的 `FormBorderStyle` 之外属性、
  不搬动宿主已有绝对定位控件（内容区需宿主自行让位或 `Dock=Fill`），
  且与 `KxRoundForm` 二选一（同一窗体不要既继承基类又 Attach 挂件）。

## 与 WPF 侧的对应关系

| 场景 | WinForms（本库） | WPF（`Kaleidoscope.UI`） |
| --- | --- | --- |
| 胶囊圆角 | `KxRoundPath.Capsule` / `KxPillButton` / `KxPillInput` | `KxCapsuleBorder` 控件 |
| 圆角弹窗 | `KxRoundForm`（新窗基类）/ `KxDialogChrome.Attach`（存量窗挂件） | `ChromeDialogWindow`（WindowChrome + 圆角 Border） |
| 状态胶囊 | `KxStatusPill` + `KxStatusKind`（4 档语义） | 键板状态色 + `KxCapsuleBorder` 组合 |
| 组框/分区卡 | `KxGroupCard`（悬浮胶囊标题） | 键板 `CardBrush` + 样式化 Border |
| 标题图标 | `KxTitleGlyph.DrawBadge(...)`（15 种 GDI+ 字形） | 标题条 `TitleBar` 图标槽 |
| 圆角自检 | 路径构建口径（半径钳制在 `KxRoundPath` 内）+ 挂件 `GetWindowRgn` 自愈 | `KxRadiusAudit.Scan(...)` |
| 主题色 | `KxThemeTokens.Get(KxToken.X)` | 语义键 `Brush.Shell.X`（`DynamicResource`） |

## 构建

```powershell
# 老式 csproj 也行（MSBuild）
& "D:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" `
  Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj /p:Configuration=Debug /t:Build /nologo /v:m
# 或 dotnet build（SDK 风格多目标 net472 + net8.0-windows）
dotnet build Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj --nologo
```

**多目标坑位**：`LangVersion` 必须显式 12（net472 TFM 缺省 7.3 会炸文件范围命名空间）；
`Nullable` 在 net472 目标下警告流（不阻断，0 error 即过）。

## 宿主自检建议

Debug 构建在首窗与页面切换后调一次 `KxPillApplier.Apply(root)` 重刷，
把"圆角丢失"变成日志里的一条警告，而不是用户的一句抱怨——
（圆角会因控件尺寸变化而失配，`KxPillApplier` 的 `WatchResize` 默认已开）。
