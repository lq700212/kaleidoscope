// =========================================================================
// KxThemeTokens：双栈语义色板 Token 层（V1.0.0 骨架首建）
//
// 【干什么】WinForms 侧的语义色单一事实源：IsDark 开关 + 语义键→Color 取值 +
//   Changed 静态事件——ShellDialogForm 等控件按语义键取色，不写死色值；
//   WPF 侧键板（Kaleidoscope.UI Themes/DefaultLight|Dark.xaml）按同语义键对齐，
//   两栈配色同源（改一处语义值，两栈文档同步）。
//
// 【为什么】宿主 HJVision 原版 WinForms 的 SubClass/AppTheme.cs（V4.4.13 起）
//   就是这个形态（IsDark+Changed+语义键值表），WPF 版 ThemeLight|Dark 双字典是
//   同一套色板的另一栈表达——两栈色板键名语义一一对应（调研实证），Token 层把
//   "对应关系"固化成代码，防两栈漂移。深色=方案A「深夜中控」、浅色=方案C
//   「渐变活力」（与 WPF Docs/ui_redesign_mockups.html 同源定稿）。
//
// 【怎么接】控件 OnThemeApply 钩子里按 Get(FormBg) 等语义键取色刷自身；
//   订阅 Changed 做换肤刷新——【铁律（原版 AppTheme 血泪）】静态事件订阅方必须
//   在窗体 Disposed 双出口退订，否则窗体被静态事件根住=内存泄漏（原版文件头
//   有专门红线段，ShellDialogForm 已内置正确订阅/退订模板）。
//
// 【色值来源】原版 AppTheme 色板键值表（WinForms 侧真机定稿值）——与 WPF
//   ThemeLight|Dark.xaml 同键同语义。库不复制全部键（当前骨架只放 ShellDialogForm
//   用到的），扩键时两侧同步。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Kaleidoscope.UI.WinForms;

/// <summary>语义色键（WinForms 侧枚举；与 WPF 键板语义一一对应，见类头）。</summary>
public enum KxToken
{
    /// <summary>窗体底色（WPF：ThemeWindowBg）。</summary>
    FormBg,
    /// <summary>面板/卡片底（WPF：ThemePanelBg）。</summary>
    PanelBg,
    /// <summary>标题栏渐变起点（WPF：ThemeDlgTitleGradientBrush 起点色）。</summary>
    TitleGradFrom,
    /// <summary>标题栏渐变终点（WPF：ThemeDlgTitleGradientBrush 终点色）。</summary>
    TitleGradTo,
    /// <summary>标题栏文字（WPF：Brush.TopbarFg）。</summary>
    TitleFg,
    /// <summary>正文前景（WPF：ThemeTextFg）。</summary>
    Fore,
    /// <summary>弱化前景（WPF：ThemeMutedFg）。</summary>
    Muted,
    /// <summary>边框/描边（WPF：ThemeBorder）。</summary>
    Border,
    /// <summary>输入框底（WPF：ThemeInputBg）。</summary>
    InputBg,
    /// <summary>主色单色（WPF：ThemePrimaryBrush）。</summary>
    Accent,
    /// <summary>OK 语义字（WPF：ThemeOkFgBrush）。</summary>
    StatusOk,
    /// <summary>警告语义字（WPF：ThemeWarnFgBrush）。</summary>
    StatusWarn,
    /// <summary>NG 语义字（WPF：ThemeNgTextBrush）。</summary>
    StatusNg,
    /// <summary>关闭钮悬停红（Win32 惯例，两主题同值）。</summary>
    CloseHover,
    /// <summary>主按钮底（胶囊按钮常态底色；V1.1.0 新增，与 <see cref="Accent"/> 同族但独立可调）。</summary>
    ButtonPrimaryBg,
    /// <summary>主按钮悬停底（胶囊按钮 hover 态；V1.1.0 新增）。</summary>
    ButtonPrimaryHoverBg,
    /// <summary>主按钮按下底（胶囊按钮 pressed 态；V1.1.0 新增）。</summary>
    ButtonPrimaryPressBg,
    /// <summary>次按钮底（胶囊按钮次要档；V1.1.0 新增）。</summary>
    ButtonSecondaryBg,
    /// <summary>次按钮悬停底（V1.1.0 新增）。</summary>
    ButtonSecondaryHoverBg,
    /// <summary>次按钮按下底（V1.1.0 新增）。</summary>
    ButtonSecondaryPressBg,
    /// <summary>输入框描边（胶囊输入框未聚焦态；V1.1.0 新增）。</summary>
    InputBorder,
    /// <summary>输入框聚焦描边（胶囊输入框得焦态；V1.1.0 新增）。</summary>
    InputBorderFocus,
    /// <summary>输入框只读底（V1.1.0 新增）。</summary>
    InputReadOnlyBg,
}

/// <summary>
/// 双栈语义色板 Token 层（静态类；线程纪律：UI 线程读写，Changed 事件在
/// SetIsDark 调用线程触发——WinForms 控件收到后自行 Invoke 到 UI 线程）。
/// </summary>
public static class KxThemeTokens
{
    private static bool _isDark;

    /// <summary>
    /// 色板版本号（V1.3.1 新增）：`SetIsDark` / `SetToken` / `NotifyChanged` 每次改动自增。
    /// <para>【为什么要有】自绘控件要跟随换肤，但又**不能订阅静态 `Changed`**——
    /// 控件实例被静态事件根住 = 整窗内存泄漏（本类文件头的血泪铁律）。版本号给出一条
    /// 零订阅的跟随路径：控件在 `OnPaint` 里比对自己的缓存版本，发现变了就重取色，
    /// 控件销毁后没有任何静态引用残留。</para>
    /// </summary>
    private static int _version;

    /// <summary>当前色板版本号（只增不减；配合 `OnPaint` 惰性比对实现零订阅换肤）。</summary>
    public static int Version => _version;

    /// <summary>当前是否深色主题（缺省 false=浅色方案C；与原版 AppTheme.IsDark 同语义）。</summary>
    public static bool IsDark => _isDark;

    /// <summary>
    /// 主题切换事件（静态）。【血泪铁律】订阅方（窗体/控件）必须在 OnFormClosed/
    /// Disposed 双出口退订——静态事件根住实例=整窗泄漏（原版 AppTheme.cs 文件头
    /// 红线段同款；ShellDialogForm 内置正确模板，直接继承的窗零操心）。
    /// </summary>
    public static event EventHandler? Changed;

    /// <summary>切主题（true=深夜中控 A 方案 / false=渐变活力 C 方案）并广播。</summary>
    public static void SetIsDark(bool dark)
    {
        if (_isDark == dark) return;
        _isDark = dark;
        _version++;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    // ---- 色板（方案A 深色 / 方案C 浅色；取自原版 AppTheme 定稿值）----

    private static readonly Dictionary<KxToken, Color> _light = new()
    {
        [KxToken.FormBg] = Color.FromArgb(0xFF, 0xF7, 0xF6, 0xFF),      // －－bg 渐变活力底
        [KxToken.PanelBg] = Color.White,                                // －－panel 纯白
        [KxToken.TitleGradFrom] = Color.FromArgb(0xFF, 0x63, 0x66, 0xF1), // 靛青
        [KxToken.TitleGradTo] = Color.FromArgb(0xFF, 0x22, 0xB1, 0xCF), // 青薄荷
        [KxToken.TitleFg] = Color.White,
        [KxToken.Fore] = Color.FromArgb(0xFF, 0x24, 0x1F, 0x3D),        // －－fg 深靛字
        [KxToken.Muted] = Color.FromArgb(0xFF, 0x81, 0x78, 0xA3),       // －－muted
        [KxToken.Border] = Color.FromArgb(0xFF, 0xE6, 0xE4, 0xF4),      // －－border
        [KxToken.InputBg] = Color.FromArgb(0xFF, 0xFA, 0xFA, 0xFF),     // 输入框**实底**（V1.3.1：TextBox 不支持透明，原 Transparent 会让套壳异常）
        [KxToken.Accent] = Color.FromArgb(0xFF, 0x63, 0x66, 0xF1),
        [KxToken.StatusOk] = Color.FromArgb(0xFF, 0x0B, 0x7A, 0x55),
        [KxToken.StatusWarn] = Color.FromArgb(0xFF, 0x7A, 0x4D, 0x05),
        [KxToken.StatusNg] = Color.FromArgb(0xFF, 0xCF, 0x43, 0x43),
        [KxToken.CloseHover] = Color.FromArgb(0xFF, 0xE8, 0x11, 0x23),  // Win32 惯例红
        // ---- V1.1.0 胶囊控件族新增键（浅色档）----
        [KxToken.ButtonPrimaryBg] = Color.FromArgb(0xFF, 0x34, 0x98, 0xDB),       // 52,152,219
        [KxToken.ButtonPrimaryHoverBg] = Color.FromArgb(0xFF, 0x45, 0xA6, 0xE4),
        [KxToken.ButtonPrimaryPressBg] = Color.FromArgb(0xFF, 0x2C, 0x86, 0xC3),
        [KxToken.ButtonSecondaryBg] = Color.FromArgb(0xFF, 0xEC, 0xF0, 0xF5),     // 236,240,245
        [KxToken.ButtonSecondaryHoverBg] = Color.FromArgb(0xFF, 0xE2, 0xE8, 0xEF),
        [KxToken.ButtonSecondaryPressBg] = Color.FromArgb(0xFF, 0xD5, 0xDD, 0xE6),
        [KxToken.InputBorder] = Color.FromArgb(0xFF, 0xC8, 0xD2, 0xE1),           // 200,210,225
        [KxToken.InputBorderFocus] = Color.FromArgb(0xFF, 0x34, 0x98, 0xDB),
        [KxToken.InputReadOnlyBg] = Color.FromArgb(0xFF, 0xF0, 0xF2, 0xF5),       // 240,242,245
    };

    private static readonly Dictionary<KxToken, Color> _dark = new()
    {
        [KxToken.FormBg] = Color.FromArgb(0xFF, 0x0B, 0x15, 0x26),      // 深夜中控三层底
        [KxToken.PanelBg] = Color.FromArgb(0xFF, 0x10, 0x1A, 0x2E),
        [KxToken.TitleGradFrom] = Color.FromArgb(0xFF, 0x1E, 0x3A, 0x8A), // 弹窗标题专用深蓝
        [KxToken.TitleGradTo] = Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE), // 青
        [KxToken.TitleFg] = Color.White,
        [KxToken.Fore] = Color.FromArgb(0xFF, 0xE8, 0xEF, 0xF9),
        [KxToken.Muted] = Color.FromArgb(0xFF, 0x8E, 0xA6, 0xC5),
        [KxToken.Border] = Color.FromArgb(0xFF, 0x22, 0x31, 0x4F),
        [KxToken.InputBg] = Color.FromArgb(0xFF, 0x0A, 0x13, 0x22),     // 输入框实底（同 HJVision 深色 InputBg）
        [KxToken.Accent] = Color.FromArgb(0xFF, 0x3E, 0x8B, 0xFF),
        [KxToken.StatusOk] = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81),
        [KxToken.StatusWarn] = Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B),
        [KxToken.StatusNg] = Color.FromArgb(0xFF, 0xFF, 0x8F, 0x8F),
        [KxToken.CloseHover] = Color.FromArgb(0xFF, 0xE8, 0x11, 0x23),
        // ---- V1.1.0 胶囊控件族新增键（深色档）----
        [KxToken.ButtonPrimaryBg] = Color.FromArgb(0xFF, 0x3E, 0x8B, 0xFF),
        [KxToken.ButtonPrimaryHoverBg] = Color.FromArgb(0xFF, 0x55, 0x9C, 0xFF),
        [KxToken.ButtonPrimaryPressBg] = Color.FromArgb(0xFF, 0x2F, 0x76, 0xE0),
        [KxToken.ButtonSecondaryBg] = Color.FromArgb(0xFF, 0x3E, 0x3E, 0x44),
        [KxToken.ButtonSecondaryHoverBg] = Color.FromArgb(0xFF, 0x4A, 0x4A, 0x52),
        [KxToken.ButtonSecondaryPressBg] = Color.FromArgb(0xFF, 0x33, 0x33, 0x39),
        [KxToken.InputBorder] = Color.FromArgb(0xFF, 0x44, 0x44, 0x48),
        [KxToken.InputBorderFocus] = Color.FromArgb(0xFF, 0x3E, 0x8B, 0xFF),
        [KxToken.InputReadOnlyBg] = Color.FromArgb(0xFF, 0x33, 0x33, 0x38),
    };

    /// <summary>
    /// 宿主色板覆盖层（V1.3.1 新增）。
    /// <para>【为什么要有】本类的缺省色板是"从宿主 AppTheme 抄来的快照"，宿主侧色值一改
    /// （HJVision 这类主题库仍在演进）就会双源漂移：库控件跟着旧快照走、宿主控件跟着
    /// 新色板走，同一窗里两块颜色对不上。正解不是让库追着宿主改色板，而是把
    /// **宿主自己的主题事实源注入进来**——库只提供语义键，值归宿主。</para>
    /// <para>优先级：覆盖层 &gt; 库内缺省色板；未覆盖的键继续用缺省值（零破坏接入）。</para>
    /// </summary>
    private static readonly Dictionary<KxToken, Color> _lightOverride = new();

    /// <summary>深色主题的宿主覆盖层（语义与 <see cref="_lightOverride"/> 相同）。</summary>
    private static readonly Dictionary<KxToken, Color> _darkOverride = new();

    /// <summary>
    /// 覆盖一个语义键在某主题下的取值（null = 恢复该主题下的库内缺省值）。
    /// <para>【怎么接】宿主的主题桥接层在启动时按自己的色板一次性注入
    /// （深/浅两套同时给），之后库控件的 `Get(Token)` 就拿宿主的权威值；
    /// 宿主换肤时改完注入值再调 <see cref="NotifyChanged"/> 让已建控件重刷。</para>
    /// <para>【线程】UI 线程调用（与 <see cref="SetIsDark"/> 同纪律）。</para>
    /// </summary>
    /// <param name="token">语义键。</param>
    /// <param name="light">浅色主题下的取值；null = 该主题继续用库内缺省值。</param>
    /// <param name="dark">深色主题下的取值；null = 该主题继续用库内缺省值。</param>
    public static void SetToken(KxToken token, Color? light, Color? dark)
    {
        // 逐主题独立覆盖：宿主只关心深色、浅色沿用库缺省也合法（传 null 即可）。
        if (light.HasValue) _lightOverride[token] = light.Value; else _lightOverride.Remove(token);
        if (dark.HasValue) _darkOverride[token] = dark.Value; else _darkOverride.Remove(token);
        // 版本自增让已建控件在下一帧 OnPaint 自动重取色（零订阅，无泄漏）。
        _version++;
    }

    /// <summary>
    /// 清空全部宿主覆盖，回到库内缺省色板（测试/宿主退出主题接管时用）。
    /// <para>清空后不会自动广播，调用方按需再调 <see cref="NotifyChanged"/>。</para>
    /// </summary>
    public static void ResetOverrides()
    {
        _lightOverride.Clear();
        _darkOverride.Clear();
    }

    /// <summary>
    /// 强制广播 <see cref="Changed"/>（V1.3.1 新增）。
    /// <para>【为什么需要】`SetIsDark` 同值时不广播（防无谓重绘），但宿主"批量覆盖色板后
    /// 主题没变、颜色变了"的场合必须重刷——这时调本方法，语义比"先反转再切回"干净。</para>
    /// </summary>
    public static void NotifyChanged()
    {
        _version++;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>按语义键取当前主题色（改主题后重取即新值；宿主覆盖层优先）。</summary>
    public static Color Get(KxToken token)
    {
        // 先查宿主覆盖层（V1.3.1）：宿主有自己主题事实源时以宿主为准，
        // 库内缺省色板退化为"宿主没接管时的离线兜底"。
        var overrides = _isDark ? _darkOverride : _lightOverride;
        if (overrides.TryGetValue(token, out var overridden)) return overridden;

        var table = _isDark ? _dark : _light;
        return table.TryGetValue(token, out var c) ? c : Color.Magenta;   // 缺键.Magenta 可见性兜底（防静默黑）
    }

    /// <summary>标题栏 45° 渐变画刷（每次新建；GDI 刷不缓存防主题切换残留）。</summary>
    public static LinearGradientBrush CreateTitleBrush(Rectangle rect)
    {
        return new LinearGradientBrush(rect, Get(KxToken.TitleGradFrom), Get(KxToken.TitleGradTo), 45f);
    }
}
