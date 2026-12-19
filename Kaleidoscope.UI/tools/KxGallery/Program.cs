using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kaleidoscope.UI.Views;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace KxGallery
{
    /// <summary>
    /// 控件画廊截图生成器（离屏渲染）。
    ///
    /// 【干什么】创建 Application → 合并库的主题字典 → 逐组构造控件 → RenderTargetBitmap 存 PNG。
    /// 【为什么开 Application】控件里的 {DynamicResource Brush.*} 要在 Application.Resources 里找键；
    ///   不建 Application 直接 new 控件，DynamicResource 全部解析失败，画出来是空白/黑块。
    /// 【为什么不 Show 窗口】RenderTargetBitmap 只要求元素 Measure/Arrange 过，不必进可视化树根窗口；
    ///   离屏跑不会抢焦点、不会闪窗口，CI/远程桌面都能稳定出图。
    /// 【怎么扩展】在 Run 里加一次 Section(...) 调用即可，一组 = 一张 PNG；
    ///   图里的控件顺序要与 GALLERY.md 的表格逐行对应（文档按"从左到右"标注）。
    /// </summary>
    internal static class Program
    {
        /// <summary>渲染倍率：2 = 按 192 DPI 输出，GitHub 上缩略图和点开看都清晰。</summary>
        private const int Scale = 2;

        /// <summary>画布底色：比纯白略灰，白底控件（KxCard / 输入框）边缘才看得出来。</summary>
        private static readonly Brush CanvasBg = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFB));

        private static Application _app;

        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
            _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            LoadThemeDictionaries(_app);

            var outDir = args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "out");
            Directory.CreateDirectory(outDir);

            Build.Dialog(outDir);
            Build.Buttons(outDir);
            Build.Status(outDir);
            Build.Inputs(outDir);
            Build.Cards(outDir);
            Build.Grid(outDir);
            Build.Typography(outDir);
            Build.Tabs(outDir);
            Build.IconButtons(outDir);
            Build.Navigation(outDir);
            Build.Donut(outDir);
            Build.DateTime(outDir);
            Build.Stage(outDir);
            Build.Capsule(outDir);
            Build.SelectBox(outDir);

            Console.WriteLine("done -> " + outDir);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAILED: " + ex);
                Environment.Exit(1);
            }
        }

        /// <summary>合并库的主题字典：缺省浅色键板 + 三套样式族（顺序与宿主 App.xaml 一致）。</summary>
        private static void LoadThemeDictionaries(Application app)
        {
            string[] uris =
            {
                "pack://application:,,,/Kaleidoscope.UI;component/Themes/DefaultLight.xaml",
                "pack://application:,,,/Kaleidoscope.UI;component/Themes/ChromeStyles.xaml",
                "pack://application:,,,/Kaleidoscope.UI;component/Themes/FreshStyles.xaml",
                "pack://application:,,,/Kaleidoscope.UI;component/Themes/ShellStyles.xaml",
            };
            foreach (var uri in uris)
            {
                app.Resources.MergedDictionaries.Add(
                    new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) });
            }
        }

        // ================= 渲染与排版基础设施 =================

        /// <summary>渲染一组：调用方只负责往 panel 里塞行，底色/边距/输出路径统一在这里。</summary>
        private static void Section(string outDir, string name, int width, int height, Action<StackPanel> build)
        {
            var panel = new StackPanel { Margin = new Thickness(28) };
            build(panel);

            var root = new Border { Background = CanvasBg, Child = panel };
            var path = Path.Combine(outDir, name + ".png");
            Render(root, path, width, height);
            Console.WriteLine("  " + path);
        }

        /// <summary>元素 → PNG。Measure/Arrange 用逻辑尺寸，RenderTargetBitmap 按 Scale 放大像素。</summary>
        private static void Render(FrameworkElement element, string path, int width, int height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();

            var bmp = new RenderTargetBitmap(width * Scale, height * Scale, 96 * Scale, 96 * Scale,
                PixelFormats.Pbgra32);
            bmp.Render(element);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path))
            {
                encoder.Save(fs);
            }
        }

        /// <summary>横排一行（放不下自动换行，避免手工算坐标）。</summary>
        private static WrapPanel Row(double bottomGap = 18, params UIElement[] children)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, bottomGap) };
            foreach (var c in children)
            {
                row.Children.Add(c);
            }
            return row;
        }

        /// <summary>竖排一块（卡片内用）。</summary>
        private static StackPanel Col(params UIElement[] children)
        {
            var col = new StackPanel();
            foreach (var c in children)
            {
                col.Children.Add(c);
            }
            return col;
        }

        /// <summary>给每个控件加右间距，避免挤压（WrapPanel 没有 Gap 属性）。</summary>
        private static T Gap<T>(T element, double right = 12) where T : FrameworkElement
        {
            element.Margin = new Thickness(0, 0, right, 0);
            return element;
        }

        /// <summary>取库内样式键（缺键时直接抛，暴露"文档写了但库里没有"，不要静默出空图）。</summary>
        private static Style St(string key)
        {
            var s = _app.TryFindResource(key) as Style;
            if (s == null)
            {
                throw new InvalidOperationException("样式键不存在：" + key);
            }
            return s;
        }

        // ================= 控件构造助手（等价于宿主里的一行 XAML） =================

        private static Button Btn(string styleKey, string text) =>
            Gap(new Button { Content = text, Style = St(styleKey), MinWidth = 88 });

        private static Border Chip(string tag, string text) =>
            Gap(new Border
            {
                Style = St("KxChip"),
                Tag = tag,
                Child = new TextBlock { Text = text, Style = St("KxChipText") },
            }, 10);

        private static Border StatusChip(string tag, string text) =>
            Gap(new Border
            {
                Style = St("StatusChip"),
                Tag = tag,
                Child = new TextBlock { Text = text, Style = St("StatusChipText") },
            }, 10);

        private static Ellipse Dot(string tag) =>
            Gap(new Ellipse { Style = St("KxStatusDot"), Tag = tag, Width = 10, Height = 10 }, 10);

        private static Border InfoBox(string tag, string text) =>
            Gap(new Border
            {
                Style = St("KxInfoBox"),
                Tag = tag,
                Child = new TextBlock { Text = text },
            }, 12);

        private static TextBlock Text(string styleKey, string text) =>
            Gap(new TextBlock { Style = St(styleKey), Text = text });

        private static TextBox Input(string text, double width = 190) =>
            Gap(new TextBox { Style = St("KxTextBox"), Text = text, Width = width });

        private static ToggleButton Switch(bool on) =>
            Gap(new ToggleButton { Style = St("KxSwitch"), IsChecked = on, Width = 92 }, 14);

        private static Geometry Geo(string path) => Geometry.Parse(path);

        private static KxIconButton IconBtn(string pathText, KxIconMotion motion, string tip) =>
            Gap(new KxIconButton
            {
                Icon = Geo(pathText),
                ClickMotion = motion,
                ToolTip = tip,
                Foreground = _app.TryFindResource("Brush.Shell.Fg") as Brush,
                HoverForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                GlowBrush = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                RingBrush = _app.TryFindResource("Brush.Shell.PrimaryRing") as Brush,
                RippleBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
            }, 10);

        /// <summary>环形图数据项：库用弱类型反射读属性名，所以这里必须是 public 属性。</summary>
        private sealed class Segment
        {
            public double Value { get; set; }
            public Brush Brush { get; set; }
            public string Label { get; set; }
            public string Detail { get; set; }
            public string PercentText { get; set; }
        }

        // ================= 各组图 =================

        /// <summary>
        /// 演示弹窗：继承 ChromeDialogWindow 即可，骨架（圆角/标题条/三钮/阴影留白）全部由基类给。
        /// 宿主真实写法：XAML 根标签换成 &lt;ui:ChromeDialogWindow&gt;、code-behind 基类同步改。
        /// </summary>
        private sealed class DemoDialog : ChromeDialogWindow
        {
            public DemoDialog()
            {
                Title = "设备参数";
                Subtitle = "读写器一 · 192.168.0.171";
                Width = 660;
                Height = 352;
                Resizeable = true;
                ShowMaxButton = false;
                ShowInTaskbar = false;
                ShowActivated = false;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = -20000;
                Top = -20000;
                // 浅色主题必须显式给标题底（库的 TitleBar 在 TitleBackground 为 null 时会 ClearValue）
                TitleBackground = _app.TryFindResource("Brush.HeaderGrad") as Brush;

                var body = new StackPanel { Margin = new Thickness(24, 18, 24, 0) };
                body.Children.Add(new FormField
                {
                    Label = "设备名称",
                    LabelWidth = 96,
                    Required = true,
                    Content = new TextBox { Style = St("KxTextBox"), Text = "读写器一" },
                });
                body.Children.Add(new FormField
                {
                    Label = "服务地址",
                    LabelWidth = 96,
                    Margin = new Thickness(0, 14, 0, 0),
                    Content = new TextBox { Style = St("KxTextBox"), Text = "192.168.0.171 : 6001" },
                });
                body.Children.Add(new TextBlock
                {
                    Style = St("HintText"),
                    Text = "圆形标题条、窗口三钮、投影留白、ESC 取消都由基类提供，宿主不需要手抄骨架。",
                    Margin = new Thickness(0, 16, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                });
                body.Children.Add(new Border
                {
                    Style = St("KxInfoBox"),
                    Tag = "Pri",
                    Margin = new Thickness(0, 16, 0, 0),
                    Child = new TextBlock { Text = "提示条：KxInfoBox 直接放在弹窗内容里，深浅主题自动跟随。" },
                });

                var footer = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 20, 0, 0),
                };
                footer.Children.Add(Btn("KxSecondaryButton", "取消"));
                footer.Children.Add(Btn("KxPrimaryButton", "保存"));
                body.Children.Add(footer);

                Content = body;
            }
        }

        private static class Build
        {
            /// <summary>
            /// 00 弹窗壳：库最核心的一件（26 份手抄骨架的收口）。
            /// 弹窗必须按"真实窗口"渲染——标题条/阴影在 Window 模板里，不在 Content 里；
            /// 所以这里真 Show 一次（移出屏幕、不激活），布局完成后 RenderTargetBitmap 抓整窗。
            /// </summary>
            public static void Dialog(string outDir)
            {
                var dlg = new DemoDialog();
                dlg.Show();

                // 等模板应用 + 首次布局完成（Loaded 之前 ActualWidth 还是 0）
                dlg.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                dlg.UpdateLayout();

                var w = (int)Math.Round(dlg.ActualWidth);
                var h = (int)Math.Round(dlg.ActualHeight);
                var path = Path.Combine(outDir, "00-dialog.png");

                // 分层透明窗口的阴影留白是 alpha=0：直接 RenderTargetBitmap 会得到透明像素
                // （GitHub 深色主题下显示成黑框）。这里先用画布色铺底，再把窗口视觉画上去。
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(CanvasBg, null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(new VisualBrush(dlg), null, new Rect(0, 0, w, h));
                }

                var bmp = new RenderTargetBitmap(w * Scale, h * Scale, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
                bmp.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using (var fs = File.Create(path))
                {
                    encoder.Save(fs);
                }

                dlg.Close();
                Console.WriteLine("  " + path);
            }
            /// <summary>01 按钮族：Kx 六档 + Fresh 三档；幽灵钮/系统三钮放深色标题条上（它们的配色为深色底设计）。</summary>
            public static void Buttons(string outDir) => Section(outDir, "01-buttons", 780, 244, panel =>
            {
                panel.Children.Add(Row(18,
                    Btn("KxPrimaryButton", "确定"),
                    Btn("KxSecondaryButton", "取消"),
                    Btn("KxDangerButton", "删除"),
                    Btn("KxOkButton", "保存"),
                    Btn("KxWarnButton", "警告"),
                    Btn("KxSuccessButton", "成功")));

                panel.Children.Add(Row(18,
                    Btn("FreshPrimaryButton", "主操作"),
                    Btn("FreshButton", "普通"),
                    Btn("FreshDangerButton", "危险")));

                // 幽灵钮与窗口三系统钮是"深色标题条上"的口径（Brush.Ghost* 是白色半透明），
                // 放到浅色画布上会看不见——这里给一块品牌渐变底，与真实使用场景一致。
                var titleStrip = new Border
                {
                    Background = _app.TryFindResource("Brush.HeaderGrad") as Brush,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(16, 10, 16, 10),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = Row(0,
                        Btn("PrimaryGhostButton", "主色幽灵"),
                        Btn("GhostButton", "幽灵钮"),
                        SysBtn("KxTitleMinButton", "—"),
                        SysBtn("KxTitleMaxButton", "▢"),
                        SysBtn("KxTitleCloseButton", "✕")),
                };
                panel.Children.Add(titleStrip);
            });

            /// <summary>02 状态与徽标：两种胶囊形状 + 状态灯 + 提示条。</summary>
            public static void Status(string outDir) => Section(outDir, "02-status", 780, 234, panel =>
            {
                panel.Children.Add(Row(18,
                    Chip("Ok", "运行中"), Chip("Warn", "待确认"), Chip("Ng", "故障"),
                    Chip("Err", "失败"), Chip("Pri", "已选中")));

                panel.Children.Add(Row(18,
                    StatusChip("Ok", "PASS"), StatusChip("Warn", "HOLD"),
                    StatusChip("Ng", "NG"), StatusChip("Err", "ERROR"), StatusChip("Pri", "INFO")));

                panel.Children.Add(Row(18,
                    Dot("Ok"), Dot("Warn"), Dot("Ng"), Dot("Pri")));

                panel.Children.Add(Row(0,
                    InfoBox("Ok", "全部设备在线"),
                    InfoBox("Warn", "2 个工位未映射"),
                    InfoBox("Ng", "MES 连接断开"),
                    InfoBox("Pri", "当前为演示数据")));
            });

            /// <summary>03 输入族：文本框 / 密码 / 下拉 / 日期 / 数字 / 开关 / 勾选。</summary>
            public static void Inputs(string outDir) => Section(outDir, "03-inputs", 780, 244, panel =>
            {
                panel.Children.Add(Row(20,
                    Input("请输入载体编号"),
                    Pwd(),
                    Gap(new NumericUpDownLite { Text = "12", Width = 110 })));

                panel.Children.Add(Row(20,
                    Gap(Combo(), 14),
                    Gap(new DatePicker { Style = St("KxDatePicker"), SelectedDate = new DateTime(2026, 12, 14) })));

                panel.Children.Add(Row(0,
                    Switch(true),
                    Switch(false),
                    Gap(new CheckBox { Content = "启用", Style = St("KxCheckBox") }, 16),
                    Gap(new RadioButton { Content = "自动", Style = St("KxRadioButton"), IsChecked = true }, 16),
                    Gap(new RadioButton { Content = "手动", Style = St("KxRadioButton") })));
            });

            /// <summary>04 卡片与指标：KxCard / KpiCard / KxIconBox / KxShadowCard。</summary>
            public static void Cards(string outDir) => Section(outDir, "04-cards", 1120, 226, panel =>
            {
                panel.Children.Add(Row(0,
                    Gap(Card(), 18),
                    Gap(Kpi(), 18),
                    Gap(IconBoxCard(), 18),
                    Gap(ShadowCard())));
            });

            /// <summary>05 表格：DataGrid 三键（列头 / 行 / 单元格）。</summary>
            public static void Grid(string outDir) => Section(outDir, "05-grid", 780, 272, panel =>
            {
                var grid = new DataGrid
                {
                    Width = 660,
                    Height = 200,
                    AutoGenerateColumns = false,
                    CanUserAddRows = false,
                    HeadersVisibility = DataGridHeadersVisibility.Column,
                    ColumnHeaderStyle = St("BrandGridHeader"),
                    RowStyle = St("BrandGridRow"),
                    CellStyle = St("BrandGridCell"),
                    GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                    ItemsSource = new[]
                    {
                        new GridRow("0244", "1 号站", "2026-12-14 08:12:31", "已上报"),
                        new GridRow("0245", "3 号站", "2026-12-14 08:12:44", "待确认"),
                        new GridRow("0246", "7 号站", "2026-12-14 08:13:02", "已上报"),
                        new GridRow("0247", "12 号站", "2026-12-14 08:13:19", "重发中"),
                    },
                };
                grid.Columns.Add(new DataGridTextColumn { Header = "载体编号", Binding = new System.Windows.Data.Binding("Carrier"), Width = 150 });
                grid.Columns.Add(new DataGridTextColumn { Header = "工位", Binding = new System.Windows.Data.Binding("Station"), Width = 120 });
                grid.Columns.Add(new DataGridTextColumn { Header = "读取时间", Binding = new System.Windows.Data.Binding("Time"), Width = 230 });
                grid.Columns.Add(new DataGridTextColumn { Header = "上报状态", Binding = new System.Windows.Data.Binding("State"), Width = 160 });
                panel.Children.Add(grid);
            });

            /// <summary>06 表单标签体系：两种标签列宽 + 必填星标 + 提示文字 + 表单行控件。</summary>
            public static void Typography(string outDir) => Section(outDir, "06-typography", 780, 280, panel =>
            {
                panel.Children.Add(Row(18,
                    Text("FormLabel118", "载体编号"),
                    Text("FormLabel86", "工位"),
                    Text("RequiredMark", "*"),
                    Text("SectionTitle", "基础配置"),
                    Text("HintText", "修改后需保存生效"),
                    Text("HintWarnText", "该值超出允许范围")));

                // FormField：标签列 + 必填星标 + 右侧编辑器（EditorHeight 控制行高）
                panel.Children.Add(Row(14,
                    Gap(new FormField
                    {
                        Label = "设备名称",
                        LabelWidth = 118,
                        Required = true,
                        Width = 360,
                        Content = new TextBox { Style = St("KxTextBox"), Text = "读写器一" },
                    }, 20),
                    Gap(new FormField
                    {
                        Label = "IP 地址",
                        LabelWidth = 86,
                        Width = 300,
                        Content = new TextBox { Style = St("KxTextBox"), Text = "192.168.0.171" },
                    })));

                panel.Children.Add(Row(0,
                    Text("HintText", "HintText：弱化提示，用于字段下方的补充说明。")));
            });

            /// <summary>07 页签与分段：常规 Tab / 双行班次页签 / 单选胶囊。</summary>
            public static void Tabs(string outDir) => Section(outDir, "07-tabs", 780, 330, panel =>
            {
                var tabs = new TabControl { Style = St("BrandTabControl"), Width = 520, Height = 120 };
                tabs.Items.Add(new TabItem
                {
                    Header = "总览",
                    Style = St("BrandTabItem"),
                    Content = new TextBlock { Text = "页签内容区", Margin = new Thickness(16, 12, 16, 12) },
                });
                tabs.Items.Add(new TabItem { Header = "设备", Style = St("BrandTabItem") });
                tabs.Items.Add(new TabItem { Header = "记录", Style = St("BrandTabItem") });

                panel.Children.Add(Row(20, tabs));

                panel.Children.Add(Row(20,
                    Gap(ShiftTab("白班", "08:00 - 20:00", true), 12),
                    Gap(ShiftTab("夜班", "20:00 - 08:00", false), 12)));

                panel.Children.Add(Row(0,
                    Gap(Segment("全部", true), 8),
                    Gap(Segment("已上报", false), 8),
                    Gap(Segment("失败", false))));
            });

            /// <summary>08 图标按钮与工具组：四种动效 + 玻璃工具组 + 四个语义按钮。</summary>
            public static void IconButtons(string outDir) => Section(outDir, "08-iconbuttons", 780, 236, panel =>
            {
                panel.Children.Add(Row(24,
                    IconBtn("M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2", KxIconMotion.None, "无动效"),
                    IconBtn("M12,2 L22,12 L12,22 L2,12 Z", KxIconMotion.Spin, "旋转"),
                    IconBtn("M12,2 L15,9 L22,9 L16.5,13.5 L18.5,21 L12,17 L5.5,21 L7.5,13.5 L2,9 L9,9 Z",
                        KxIconMotion.Wobble, "摇摆"),
                    IconBtn("M4,4 H20 V20 H4 Z", KxIconMotion.Nod, "点头")));

                // 工具组：把 2~5 个小控件装进一个玻璃胶囊
                var group = new KxToolGroup
                {
                    Spacing = 2,
                    Padding = new Thickness(3),
                    Background = _app.TryFindResource("Brush.Shell.Panel2Bg") as Brush,
                    BorderBrush = _app.TryFindResource("Brush.Shell.Border") as Brush,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                group.Items.Add(IconBtn("M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2", KxIconMotion.Spin, "刷新"));
                group.Items.Add(IconBtn("M4,4 H20 V20 H4 Z", KxIconMotion.None, "设置"));
                group.Items.Add(IconBtn("M12,2 L22,12 L12,22 L2,12 Z", KxIconMotion.Wobble, "配对"));
                panel.Children.Add(Row(24, Gap(group, 20)));

                // 库内四个顶栏语义按钮（主题 / 刷新 / 设置 / 手机配对）
                var theme = new KxThemeSwitchButton
                {
                    IsDarkTheme = false,
                    Foreground = _app.TryFindResource("Brush.Shell.FgDim") as Brush,
                    HoverForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                    GlowBrush = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                    RingBrush = _app.TryFindResource("Brush.Shell.PrimaryRing") as Brush,
                    RippleBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                };
                panel.Children.Add(Row(0, Gap(theme, 14), Gap(Refresh(), 14), Gap(Settings(), 14), Gap(PairPhone())));
            });

            /// <summary>09 导航：命令式导航按钮（选中态 + 普通态）。</summary>
            public static void Navigation(string outDir) => Section(outDir, "09-navigation", 780, 192, panel =>
            {
                var bar = new Border
                {
                    Background = _app.TryFindResource("Brush.Shell.Panel2Bg") as Brush,
                    BorderBrush = _app.TryFindResource("Brush.Shell.Border") as Brush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(6),
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                var items = new StackPanel { Orientation = Orientation.Horizontal };
                items.Children.Add(Nav("总览", true));
                items.Children.Add(Nav("工位", false));
                items.Children.Add(Nav("记录", false));
                items.Children.Add(Nav("设置", false));
                bar.Child = items;

                panel.Children.Add(Row(0, bar));
            });

            /// <summary>10 环形图：按值切段 + 中心文字由宿主叠 TextBlock。</summary>
            public static void Donut(string outDir) => Section(outDir, "10-donut", 780, 236, panel =>
            {
                var donut = new KxDonutChart
                {
                    Width = 180,
                    Height = 180,
                    Thickness = 22,
                    GapDegrees = 2,
                    FallbackBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                    EmptyTrackBrush = _app.TryFindResource("Brush.Shell.RingBg") as Brush,
                    Segments = new List<Segment>
                    {
                        new Segment { Value = 1180, Brush = _app.TryFindResource("Brush.Shell.OkGrad") as Brush, Label = "已上报", Detail = "1,180 条", PercentText = "91.9%" },
                        new Segment { Value = 76, Brush = new SolidColorBrush(Color.FromRgb(0xF0, 0xA2, 0x36)), Label = "待确认", Detail = "76 条", PercentText = "5.9%" },
                        new Segment { Value = 28, Brush = new SolidColorBrush(Color.FromRgb(0xE1, 0x5B, 0x52)), Label = "失败", Detail = "28 条", PercentText = "2.2%" },
                    },
                };

                // 中心文字：库不画，宿主叠一层（与真实用法一致）
                var center = new TextBlock
                {
                    Text = "1,284",
                    FontSize = 26,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = _app.TryFindResource("Brush.Shell.Fg") as Brush,
                };
                var stack = new Grid { Width = 180, Height = 180 };
                stack.Children.Add(donut);
                stack.Children.Add(center);

                panel.Children.Add(Row(0, Gap(stack, 24), Legend()));
            });

            /// <summary>11 日期时间：整框选择器 + 日历网格 + 时钟表盘。</summary>
            public static void DateTime(string outDir) => Section(outDir, "11-datetime", 780, 420, panel =>
            {
                panel.Children.Add(Row(24, new KxDateTimePicker()));

                var cal = new KxCalendarGrid { Width = 300, Height = 280 };
                var dial = new KxClockDial { Width = 220, Height = 220 };
                panel.Children.Add(Row(0, Gap(cal, 24), dial));
            });

            /// <summary>12 取像舞台：网格底纹 + 扫描光带（静态帧）。</summary>
            public static void Stage(string outDir) => Section(outDir, "12-stage", 780, 340, panel =>
            {
                var stage = new KxImageStage
                {
                    Width = 460,
                    Height = 280,
                    IdleText = "等待相机画面",
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                panel.Children.Add(Row(0, Gap(stage, 24), StageNotes()));
            });

            /// <summary>13 胶囊容器：任意宽度都真半圆（禁手写 CornerRadius=99）。</summary>
            public static void Capsule(string outDir) => Section(outDir, "13-capsule", 780, 226, panel =>
            {
                panel.Children.Add(Row(20,
                    Gap(new KxCapsuleBorder
                    {
                        Background = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                        Padding = new Thickness(18, 8, 18, 8),
                        Child = new TextBlock { Text = "窄胶囊" },
                    }, 14),
                    Gap(new KxCapsuleBorder
                    {
                        Background = _app.TryFindResource("Brush.Shell.DimOkBg") as Brush,
                        Padding = new Thickness(46, 8, 46, 8),
                        Child = new TextBlock { Text = "宽胶囊：两端仍是半圆，不是椭圆急收弧" },
                    }, 14)));

                panel.Children.Add(Row(0,
                    new KxCapsuleBorder
                    {
                        Width = 10,
                        Height = 120,
                        Axis = KxCapsuleAxis.Width,
                        Background = _app.TryFindResource("Brush.Shell.PrimaryGrad") as Brush,
                        HorizontalAlignment = HorizontalAlignment.Left,
                    }));
            });

            /// <summary>14 圆角下拉：KxSelectBox 输入框 + 下拉卡片结构（KxShadowCard + KxSelectItem）。</summary>
            public static void SelectBox(string outDir) => Section(outDir, "14-select", 780, 250, panel =>
            {
                var modes = new[] { "自动模式", "手动模式", "维护模式" };

                // 放在 StackPanel 里必须显式 Left：KxShadowCard 默认 Stretch，
                // 被父宽度拉宽后投影层会比固定 CardWidth 的内容卡更宽，出现“双层白卡”。
                var select = new KxSelectBox
                {
                    Width = 230,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    ItemsSource = modes,
                    SelectedIndex = 0,
                };

                // Popup 是独立 HWND，离屏 RenderTargetBitmap 抓不到展开态；
                // 这里用同一个 KxShadowCard + KxSelectItem 还原展开卡片的静态样子。
                var items = new StackPanel();
                items.Children.Add(new KxSelectItem { Content = "自动模式" });
                items.Children.Add(new KxSelectItem { Content = "手动模式", IsSelected = true });
                items.Children.Add(new KxSelectItem { Content = "维护模式" });

                var card = new KxShadowCard
                {
                    CardWidth = 230,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(4),
                    Content = items,
                };

                var left = Col(
                    select,
                    new TextBlock
                    {
                        Text = "输入框：圆角框 + 矢量箭头\n悬停/聚焦/展开叠 AccentBrush 描边",
                        Style = St("HintText"),
                        Margin = new Thickness(0, 12, 0, 0),
                    });

                var right = Col(
                    card,
                    new TextBlock
                    {
                        Text = "下拉卡片：KxShadowCard 独立投影留白 + KxSelectItem 圆角条目\n选中态 = SelectedBrush + SelectedForegroundBrush",
                        Style = St("HintText"),
                    });

                panel.Children.Add(Row(0, Gap(left, 36), right));
            });

            // ---------------- 组内小件 ----------------

            private static Button SysBtn(string styleKey, string glyph) =>
                new Button
                {
                    Content = glyph,
                    Style = St(styleKey),
                    Width = 44,
                    Height = 34,
                };

            private static PasswordInput Pwd()
            {
                var pwd = new PasswordInput { Width = 190 };
                pwd.Password = "123456";
                return Gap(pwd, 12);
            }

            private static ComboBox Combo()
            {
                var combo = new ComboBox { Style = St("KxComboBox"), Width = 190, SelectedIndex = 0 };
                combo.Items.Add("自动模式");
                combo.Items.Add("手动模式");
                combo.Items.Add("维护模式");
                return combo;
            }

            private static Border Card()
            {
                var stack = Col(
                    Text("SectionTitle", "24 号工位"),
                    Gap(new TextBlock
                    {
                        Text = "今日读取 1,284 件 · 上报成功率 99.6%",
                        Style = St("HintText"),
                        Margin = new Thickness(0, 6, 0, 0),
                    }, 0));
                return new Border { Style = St("KxCard"), Width = 300, Child = stack };
            }

            private static Border Kpi()
            {
                var stack = Col(
                    Text("KpiLabel", "今日读取"),
                    Text("KpiValue", "1,284"),
                    Text("KpiSub", "较昨日 +8.2%"));
                return new Border { Style = St("KpiCard"), Width = 220, Child = stack };
            }

            private static Border IconBoxCard()
            {
                var iconBox = new Border
                {
                    Style = St("KxIconBox"),
                    Child = new TextBlock { Text = "◈", FontSize = 14 },
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                var outer = new Border
                {
                    Style = St("KxCard"),
                    Width = 200,
                    Child = Col(iconBox,
                        Gap(new TextBlock
                        {
                            Text = "图标方块 + 卡片",
                            Style = St("HintText"),
                            Margin = new Thickness(0, 10, 0, 0),
                        }, 0)),
                };
                return outer;
            }

            /// <summary>KxShadowCard：圆角 + 独立投影层 + 自动阴影留白（Popup/浮层卡片用）。</summary>
            private static KxShadowCard ShadowCard()
            {
                var stack = Col(
                    Text("SectionTitle", "浮动卡片"),
                    Gap(new TextBlock
                    {
                        Text = "自动留白 + 独立投影层",
                        Style = St("HintText"),
                        Margin = new Thickness(0, 6, 0, 0),
                    }, 0));
                return new KxShadowCard
                {
                    CardWidth = 200,
                    Padding = new Thickness(14, 12, 14, 12),
                    Content = stack,
                };
            }

            private static ToggleButton ShiftTab(string main, string sub, bool on)
            {
                var btn = new ToggleButton
                {
                    Style = St("KxShiftTab"),
                    IsChecked = on,
                    Content = Col(
                        new TextBlock { Text = main, FontSize = 15, FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = sub, FontSize = 11, Opacity = 0.72, Margin = new Thickness(0, 2, 0, 0) }),
                };
                return btn;
            }

            private static RadioButton Segment(string text, bool on) =>
                new RadioButton { Style = St("KxLangButton"), Content = text, IsChecked = on };

            private static Button Nav(string text, bool active)
            {
                var btn = new KxNavButton
                {
                    Content = text,
                    IsActive = active,
                    Width = 92,
                    Height = 36,
                    Margin = new Thickness(2, 0, 2, 0),
                    HoverBackground = _app.TryFindResource("Brush.Shell.HoverBg") as Brush,
                    HoverForeground = _app.TryFindResource("Brush.Shell.Fg") as Brush,
                    ActiveBackground = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                    ActiveForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                };
                return btn;
            }

            private static KxRefreshButton Refresh() => new KxRefreshButton
            {
                Foreground = _app.TryFindResource("Brush.Shell.FgDim") as Brush,
                HoverForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                GlowBrush = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                RingBrush = _app.TryFindResource("Brush.Shell.PrimaryRing") as Brush,
                RippleBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
            };

            private static KxSettingsButton Settings() => new KxSettingsButton
            {
                Foreground = _app.TryFindResource("Brush.Shell.FgDim") as Brush,
                HoverForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                GlowBrush = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                RingBrush = _app.TryFindResource("Brush.Shell.PrimaryRing") as Brush,
                RippleBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
            };

            private static KxPairPhoneButton PairPhone() => new KxPairPhoneButton
            {
                Foreground = _app.TryFindResource("Brush.Shell.FgDim") as Brush,
                HoverForeground = _app.TryFindResource("Brush.Shell.Primary") as Brush,
                GlowBrush = _app.TryFindResource("Brush.Shell.DimPriBg") as Brush,
                RingBrush = _app.TryFindResource("Brush.Shell.PrimaryRing") as Brush,
                RippleBrush = _app.TryFindResource("Brush.Shell.Primary") as Brush,
            };

            /// <summary>环形图旁边的图例：真实宿主用 ListBox + SetHoverAt 反向驱动，这里只画静态版。</summary>
            private static StackPanel Legend()
            {
                var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (name, value, color) in new[]
                {
                    ("已上报", "1,180", Color.FromRgb(0x3F, 0xA9, 0x5F)),
                    ("待确认", "76", Color.FromRgb(0xF0, 0xA2, 0x36)),
                    ("失败", "28", Color.FromRgb(0xE1, 0x5B, 0x52)),
                })
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
                    row.Children.Add(new Ellipse
                    {
                        Width = 10,
                        Height = 10,
                        Fill = new SolidColorBrush(color),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 10, 0),
                    });
                    row.Children.Add(new TextBlock
                    {
                        Text = name + "  " + value,
                        Width = 120,
                        Foreground = _app.TryFindResource("Brush.Shell.Fg") as Brush,
                    });
                    col.Children.Add(row);
                }
                return col;
            }

            /// <summary>舞台旁的要点说明（图里的文字，说明该控件的适用边界）。</summary>
            private static StackPanel StageNotes() => Col(
                new TextBlock
                {
                    Text = "相机画面舞台",
                    Style = St("SectionTitle"),
                    Margin = new Thickness(0, 0, 0, 10),
                },
                new TextBlock
                {
                    Text = "· 底 + 网格 + 扫描光带三件合一\n" +
                           "· 喂帧：FrameSource 绑定 或 ShowFrame()\n" +
                           "· 有帧自动停扫描，清帧回空态\n" +
                           "· 纯 WPF 适用；HWND 空域场景不适用",
                    Style = St("HintText"),
                    LineHeight = 22,
                });

            /// <summary>DataGrid 行数据（属性名与列 Binding 对应）。</summary>
            private sealed class GridRow
            {
                public GridRow(string carrier, string station, string time, string state)
                {
                    Carrier = carrier;
                    Station = station;
                    Time = time;
                    State = state;
                }

                public string Carrier { get; }
                public string Station { get; }
                public string Time { get; }
                public string State { get; }
            }
        }
    }
}
