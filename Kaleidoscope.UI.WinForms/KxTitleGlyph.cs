// =========================================================================
// KxTitleGlyph：标题栏图标字形族（V1.5.0 新增，自宿主 HJVision AppTheme 下沉）
//
// 【干什么】15 种 GDI+ 手绘的"标题栏图标"（钥匙/交换/齿轮/信号/相机/云/区域/激光/
//   振动/闪电/图表/地球/工具/LOGO/芯片），配合半透明白色圆角胶囊使用，供
//   <see cref="KxDialogChrome"/> 的渐变标题条与任意宿主自绘标题区复用。
//
// 【为什么不用 emoji / 字体图标（宿主两轮复验的血泪结论，勿推翻）】
//   TextRenderer + Segoe UI Emoji 渲染单色字形有三宗罪：小字号锯齿重、ClearType
//   次像素彩边（红/蓝污染金色字形）、环孔糊成色点；AddString 提取 emoji 字形会拿到
//   .notdef 方框。唯一稳定路线 = GDI+ 几何自绘：坐标按浏览器渲染的 emoji 字形几何
//   一比一推导，填充式（非线条）才有 emoji 的粗壮感。
//
// 【怎么接】
//     KxTitleGlyph.DrawBadge(g, new Rectangle(14, 8, 18, 18), KxTitleGlyphKind.Key);
//   DrawBadge 会先画 18×18、圆角 5 的半透明白胶囊（rgba(255,255,255,.22)），
//   再在胶囊内画字形；只想要字形就用 Draw(g, pill, kind)（pill 传 18×18 的位置框）。
//
// 【坐标系】所有字形方法都以传入的 <paramref name="pill"/> 左上角为基准做相对布局，
//   按 18×18 设计。传更大的矩形时字形不会自动缩放（图标本身是"小徽标"语义，
//   需要大图标请用图片资源，不要放大手绘字形）。
//
// 【配色】字形主色是硬编码的品牌色（金色钥匙、白色工具/芯片等）——它们只出现在
//   深/浅主题都相同的品牌渐变标题条上，白/金恒可读，不属于宿主色板语义。
//
// 【线程】纯绘制函数，任意线程可调。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 标题栏图标字形档位（V1.5.0）。<see cref="None"/> = 不画图标（标题文字左移）。
/// </summary>
public enum KxTitleGlyphKind
{
    /// <summary>无图标。</summary>
    None = 0,
    /// <summary>钥匙（权限/登录/密钥页）。</summary>
    Key,
    /// <summary>交换箭头（通讯/换型/数据交换页）。</summary>
    Swap,
    /// <summary>齿轮（设置/参数页）。</summary>
    Gear,
    /// <summary>信号波（网络/通讯状态页）。</summary>
    Signal,
    /// <summary>相机（相机配置/取像页）。</summary>
    Camera,
    /// <summary>云（MES/云端/远程页）。</summary>
    Cloud,
    /// <summary>区域框选（ROI/检测区域页）。</summary>
    Region,
    /// <summary>激光束（激光/打标页）。</summary>
    Laser,
    /// <summary>振动波（振动/传感器页）。</summary>
    Vibration,
    /// <summary>闪电（触发/IO/能量页）。</summary>
    Bolt,
    /// <summary>柱状图（报表/统计页）。</summary>
    Chart,
    /// <summary>地球（网络拓扑/IP 配置页）。</summary>
    Globe,
    /// <summary>锤子+扳手（开发者工具/维护页）。</summary>
    Tool,
    /// <summary>图片图块（LOGO/品牌资源页）。</summary>
    Logo,
    /// <summary>芯片（PLC/控制器页）。</summary>
    Chip,
}

/// <summary>
/// 标题栏图标字形族（GDI+ 手绘，18×18 设计基准）。用法见类文件头。
/// </summary>
public static class KxTitleGlyph
{
    /// <summary>图标胶囊的标准边长（px，与宿主 mockup .dlg-title .ic 一致）。</summary>
    public const int BadgeSize = 18;

    /// <summary>图标胶囊的圆角半径（px）。</summary>
    public const int BadgeRadius = 5;

    /// <summary>
    /// 按档位分派到对应字形绘制（<see cref="KxTitleGlyphKind.None"/> = 空操作）。
    /// </summary>
    /// <param name="g">绘制表面（内部会自行 Save/Restore 平滑模式）。</param>
    /// <param name="pill">图标位置框（标准 18×18；字形按左上角相对布局）。</param>
    /// <param name="kind">图标档位。</param>
    public static void Draw(Graphics g, Rectangle pill, KxTitleGlyphKind kind)
    {
        switch (kind)
        {
            case KxTitleGlyphKind.Key: DrawKeyGlyph(g, pill); break;
            case KxTitleGlyphKind.Swap: DrawSwapGlyph(g, pill); break;
            case KxTitleGlyphKind.Gear: DrawGearGlyph(g, pill); break;
            case KxTitleGlyphKind.Signal: DrawSignalGlyph(g, pill); break;
            case KxTitleGlyphKind.Camera: DrawCamGlyph(g, pill); break;
            case KxTitleGlyphKind.Cloud: DrawCloudGlyph(g, pill); break;
            case KxTitleGlyphKind.Region: DrawRegionGlyph(g, pill); break;
            case KxTitleGlyphKind.Laser: DrawLaserGlyph(g, pill); break;
            case KxTitleGlyphKind.Vibration: DrawVibGlyph(g, pill); break;
            case KxTitleGlyphKind.Bolt: DrawBoltGlyph(g, pill); break;
            case KxTitleGlyphKind.Chart: DrawChartGlyph(g, pill); break;
            case KxTitleGlyphKind.Globe: DrawGlobeGlyph(g, pill); break;
            case KxTitleGlyphKind.Tool: DrawToolGlyph(g, pill); break;
            case KxTitleGlyphKind.Logo: DrawLogoGlyph(g, pill); break;
            case KxTitleGlyphKind.Chip: DrawChipGlyph(g, pill); break;
            default: break;
        }
    }

    /// <summary>
    /// 画"半透明白色圆角胶囊 + 字形"的完整图标徽标（标题栏 .dlg-title .ic 同款）。
    /// <para>胶囊色 rgba(255,255,255,.22)——只用于品牌渐变标题条（深浅主题下渐变都是
    /// 饱和蓝→青，白色半透明胶囊恒可读）。</para>
    /// </summary>
    /// <param name="g">绘制表面。</param>
    /// <param name="bounds">胶囊位置与尺寸（标准 18×18；传其他尺寸会按该尺寸画胶囊，
    /// 但内部字形仍是 18×18 固定几何，建议恒传 <see cref="BadgeSize"/> 见方）。</param>
    /// <param name="kind">图标档位（None = 空操作）。</param>
    public static void DrawBadge(Graphics g, Rectangle bounds, KxTitleGlyphKind kind)
    {
        if (kind == KxTitleGlyphKind.None) return;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath pillPath = KxRoundPath.RoundRect(bounds.Width, bounds.Height, BadgeRadius))
            {
                // RoundRect 以 (0,0) 为原点构建，平移到目标位置再填。
                using (Matrix m = new Matrix())
                {
                    m.Translate(bounds.Left, bounds.Top);
                    pillPath.Transform(m);
                }
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(56, 255, 255, 255)))
                    g.FillPath(pb, pillPath);
            }
            Draw(g, bounds, kind);
        }
        catch { /* 图标绘制异常不反噬宿主标题栏 */ }
        finally { g.Restore(st); }
    }

    // ================= 15 种字形（下沉自 HJVision AppTheme，几何参数勿改） =================
        public static void DrawKeyGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // 环心在胶囊内 (7.2,7.2)：字形盒约 (3.3..15.3)，居中略偏左上=emoji 原字形的重心。
                float cx = pill.Left + 7.2f, cy = pill.Top + 7.2f;
                g.TranslateTransform(cx, cy);
                // -45°（GDI 正角=顺时针，负 45 即视觉逆时针）：竖直钥匙（头在上、柄朝 +y 下、
                // 齿朝 -x）旋转后=柄朝右下 45°、齿朝左下——与 mockup 🔑 姿态一致。
                g.RotateTransform(-45f);
                Color gold = Color.FromArgb(0xFF, 0xC9, 0x4A);
                using (SolidBrush br = new SolidBrush(gold))
                {
                    // ① 环头：外圆 r3.9 + 孔 r1.9 两个子路径，FillMode.Alternate 交叉计数成环
                    //    （环厚 2.0=emoji 粗环观感）。**不能**把柄并进同一路径：Alternate 下柄与
                    //    外圆交叠区计数=2 会挖成孔，故环与柄齿分两次 FillPath（同色交叠无痕）。
                    using (GraphicsPath bow = new GraphicsPath())
                    {
                        bow.AddEllipse(-3.9f, -3.9f, 7.8f, 7.8f);
                        bow.AddEllipse(-1.9f, -1.9f, 3.8f, 3.8f);
                        g.FillPath(br, bow);
                    }
                    // ② 柄+两齿：一个多边形轮廓（柄宽 2.5、可见段 2.4→10.4；齿垂直柄朝 -x，
                    //    长 2.6、厚 1.7；齿2 占满柄端=emoji 齿位）。**柄起点 y=2.4 是关键**：
                    //    首版从 y=0（环心平面）起画，柄左缘 x=-1.25 伸进孔区（孔 r1.9）把孔的
                    //    右半盖掉——8x 目检实锤"环孔只剩左月牙、像实心圆疙瘩"；从孔外(2.4>
                    //    1.9)起画，孔完整露出，柄只与环带交叠（同色无痕）。旋转后柄端落在
                    //    胶囊 (14.6,14.6) 附近，齿尖朝左下。
                    using (GraphicsPath shank = new GraphicsPath())
                    {
                        shank.AddPolygon(new PointF[] {
                            new PointF( 1.25f,  2.4f),    // 柄右缘顶（孔外，环带区内同色起笔）
                            new PointF( 1.25f, 10.4f),    // 柄右缘末端
                            new PointF(-3.85f, 10.4f),    // 柄端面左=齿2 外端下（齿2 占满端面）
                            new PointF(-3.85f,  8.7f),    // 齿2 外端上
                            new PointF(-1.25f,  8.7f),    // 齿2 根上，回收柄左缘
                            new PointF(-1.25f,  6.3f),    // 齿1 下缘
                            new PointF(-3.85f,  6.3f),    // 齿1 外端下
                            new PointF(-3.85f,  4.6f),    // 齿1 外端上
                            new PointF(-1.25f,  4.6f),    // 齿1 根上
                            new PointF(-1.25f,  2.4f),    // 柄左缘顶，闭合
                        });
                        g.FillPath(br, shank);
                    }
                }
            }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"⇄"字形（mockup .dlg-title .ic：T3 列表选择弹窗的换型图标）：
        /// 两条反向箭头（上箭头向右、下箭头向左）= 型号 A↔B 互换语义。GDI 几何自绘
        /// 禁 emoji（V4.4.3 教训：ClearType 彩边/锯齿/非 BMP 字形翻车），与钥匙字形同
        /// 一套白 78% 填充画法，18×18 胶囊内 10px 字面。
        /// 几何（胶囊局部坐标，pill 18×18）：上箭头干线 y=6.6，从 x4.5 到 x13.5，
        /// 箭头三角在右端；下箭头干线 y=11.4，从 x13.5 到 x4.5，三角在左端；线宽 1.7。
        /// </summary>
        public static void DrawSwapGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                using (Pen pl = new Pen(br, 1.7f) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
                {
                    // 上箭头：干线（左→右）+ 右端三角（尖朝右）
                    g.DrawLine(pl, -4.5f, -2.4f, 4.2f, -2.4f);
                    using (GraphicsPath tri = new GraphicsPath())
                    {
                        tri.AddPolygon(new PointF[]
                        {
                            new PointF( 4.2f, -4.4f),   // 三角上翼
                            new PointF( 4.2f, -0.4f),   // 三角下翼
                            new PointF( 7.2f, -2.4f),   // 尖
                        });
                        g.FillPath(br, tri);
                    }
                    // 下箭头：干线（右→左）+ 左端三角（尖朝左）
                    g.DrawLine(pl, 4.5f, 2.4f, -4.2f, 2.4f);
                    using (GraphicsPath tri2 = new GraphicsPath())
                    {
                        tri2.AddPolygon(new PointF[]
                        {
                            new PointF(-4.2f,  0.4f),   // 三角上翼
                            new PointF(-4.2f,  4.4f),   // 三角下翼
                            new PointF(-7.2f,  2.4f),   // 尖
                        });
                        g.FillPath(br, tri2);
                    }
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"⚙"字形（mockup .dlg-title .ic：T4 表格配置页的设置图标，主设置/
        /// IP表/点检/DataHub 等共用）。GDI 几何自绘：中心环（外圆 r4.6+孔 r2.0 Alternate
        /// 挖孔）+ 8 齿小矩形绕圈（i*45° 旋转画齿，齿=外缘 4.6~6.4 的径向短块），与钥匙/
        /// 换型同套白 78% 填充画法。分两次 FillPath：环与齿是独立闭合体，交替规则下合一
        /// 路径会互挖。
        /// </summary>
        public static void DrawGearGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    // ① 中心环：外圆+孔两子路径，FillMode.Alternate 成环（齿另画，防互挖）
                    using (GraphicsPath ring = new GraphicsPath())
                    {
                        ring.AddEllipse(-4.6f, -4.6f, 9.2f, 9.2f);
                        ring.AddEllipse(-2.0f, -2.0f, 4.0f, 4.0f);
                        g.FillPath(br, ring);
                    }
                    // ② 8 齿：径向小矩形（r 4.6→6.6，宽 2.6），i*45° 旋转逐个画
                    for (int i = 0; i < 8; i++)
                    {
                        GraphicsState ts = g.Save();
                        g.RotateTransform(i * 45f);
                        g.FillRectangle(br, -1.3f, -6.6f, 2.6f, 2.0f);   // 齿块（-y 方向外伸）
                        g.Restore(ts);
                    }
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"📡"字形（mockup .dlg-title .ic：PLC 通讯测试的信号图标，等效画法=
        /// 发信点 + 两道上行信号弧）。GDI 几何自绘：底部实心圆点（发信源）+ 两条同心弧
        /// （弧心在点上、半径 3.2/5.8，朝上 90°±42° 张角），白 78% 填充/描边，与钥匙/齿轮同套。
        /// </summary>
        public static void DrawSignalGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                using (Pen pl = new Pen(br, 1.5f))
                {
                    g.FillEllipse(br, -1.8f, 1.6f, 3.6f, 3.6f);   // 发信点
                    g.DrawArc(pl, -3.2f, -3.4f, 6.4f, 6.4f, 240, 60);   // 内弧（朝上张角 60°）
                    g.DrawArc(pl, -5.8f, -6.0f, 11.6f, 11.6f, 244, 52); // 外弧
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"📷"字形（mockup .dlg-title .ic：相机快测的相机图标，等效画法=
        /// 圆角机身 + 镜头圆环 + 顶部取景器凸块）。GDI 几何自绘，白 78% 填充/描边。
        /// 机身 12×9 圆角 2.5（居中偏下 0.5），镜头环外圆 r2.6 挖孔 r1.3（Alternate），
        /// 凸块在机身上缘 y-4.5 处 4×1.8。
        /// </summary>
        public static void DrawCamGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    // 机身：圆角矩形
                    using (GraphicsPath body = new GraphicsPath())
                    {
                        float bw = 12.5f, bh = 9.2f, rad = 2.4f;
                        float l = -bw / 2f, t = -bh / 2f + 0.6f;
                        body.AddArc(l, t, rad * 2, rad * 2, 180, 90);
                        body.AddArc(l + bw - rad * 2, t, rad * 2, rad * 2, 270, 90);
                        body.AddArc(l + bw - rad * 2, t + bh - rad * 2, rad * 2, rad * 2, 0, 90);
                        body.AddArc(l, t + bh - rad * 2, rad * 2, rad * 2, 90, 90);
                        body.CloseFigure();
                        g.FillPath(br, body);
                    }
                    // 取景器凸块
                    g.FillRectangle(br, -2.1f, -5.1f, 4.2f, 2.0f);
                    // 镜头孔：挖孔圆（底色=胶囊半透明白底上再叠主题渐变——这里直接用
                    // 比机身略暗的白挖不出对比，改画"胶囊底色圆+环线"：先铺一个深色小圆再环描）
                }
                using (Pen ring = new Pen(Color.FromArgb(120, Color.White), 1.4f))
                {
                    g.DrawEllipse(ring, -2.5f, -1.4f, 5.0f, 5.0f);   // 镜头环（描线镂空观感）
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"☁"字形（mockup .dlg-title .ic：MES 数据表查看的云端图标，经典
        /// 云=大圆+小圆+底部矩形并集再整体挖底）。GDI 几何自绘，白 78% 填充。
        /// </summary>
        public static void DrawCloudGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    // 三段并集：左小圆 r2.2@(-2.6,0.6)、右大圆 r3.0@(1.8,0)、底矩形(-5.4,1.0)→(5.2,4.4)
                    g.FillEllipse(br, -4.8f, -1.6f, 4.4f, 4.4f);
                    g.FillEllipse(br, -1.2f, -3.0f, 6.0f, 6.0f);
                    g.FillRectangle(br, -4.8f, 0.4f, 9.6f, 3.8f);
                    // 底边圆角：底矩形下缘补两枚小圆角块（左右各一半径 1.6 圆）——省略也够像云
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"⬚"字形（mockup .dlg-title .ic：T5 画布工作台=范围限定/显示标识的
        /// 检测框图标，等效画法=虚线圆角方框 + 左上角实心角点）。GDI 几何自绘。
        /// </summary>
        public static void DrawRegionGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    // 虚线方框（4.6×4.6 圆角 1，Dash 短划）
                    using (Pen pl = new Pen(br, 1.3f) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(pl, -4.6f, -3.8f, 9.2f, 8.4f);
                    // 左上角实心角点（ROI 拖拽把手语义）
                    g.FillRectangle(br, -5.8f, -5.0f, 3.0f, 3.0f);
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标字形三件（G4 仪器设备组）：激光=竖光束+落点横线、震动=双波浪、
        /// 耐压=闪电折线。GDI 几何自绘，白 78% 填充/描边，与钥匙/齿轮同套。
        /// </summary>
        public static void DrawLaserGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                using (Pen pl = new Pen(br, 1.6f))
                {
                    g.FillRectangle(br, -1.1f, -6.4f, 2.2f, 9.0f);   // 光束
                    g.FillRectangle(br, -4.6f, 3.2f, 9.2f, 1.9f);    // 落点横线（工件面）
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        public static void DrawVibGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (Pen pl = new Pen(new SolidBrush(Color.FromArgb(200, Color.White)), 1.5f))
                {
                    // 双波浪（震动波）：两段 60° 相位差的正弦近似=贝塞尔
                    g.DrawBezier(pl, -6.2f, 1.2f, -3.4f, -3.6f, -0.8f, 3.6f, 1.4f, -1.2f);
                    g.DrawBezier(pl, 0.4f, 1.2f, 3.2f, -3.6f, 5.8f, 3.6f, 6.2f, -1.2f);
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        public static void DrawBoltGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(new PointF[]
                    {
                        new PointF( 0.8f, -6.4f),   // 顶
                        new PointF(-3.8f,  0.8f),   // 左腰
                        new PointF(-0.4f,  0.8f),   // 中折左
                        new PointF(-0.8f,  6.4f),   // 底尖
                        new PointF( 3.8f, -0.8f),   // 右腰
                        new PointF( 0.4f, -0.8f),   // 中折右
                    });
                    g.FillPath(br, path);
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标字形两件：柱状图（📊 视觉报表：底线+三根高低柱）、地球（🌐 网络配置：
        /// 外圆+赤道横线+经线椭圆弧）。GDI 几何自绘，白 78%。
        /// </summary>
        public static void DrawChartGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    g.FillRectangle(br, -5.4f, 4.4f, 10.8f, 1.6f);   // 底线
                    g.FillRectangle(br, -4.2f, -0.6f, 2.6f, 4.4f);   // 柱1（半高）
                    g.FillRectangle(br, -1.3f, -3.2f, 2.6f, 7.0f);   // 柱2（高）
                    g.FillRectangle(br,  1.6f, -1.8f, 2.6f, 5.6f);   // 柱3（中）
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        public static void DrawGlobeGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                using (Pen pl = new Pen(br, 1.3f))
                {
                    g.DrawEllipse(pl, -5.2f, -5.2f, 10.4f, 10.4f);       // 球体
                    g.DrawLine(pl, -5.2f, 0f, 5.2f, 0f);                 // 赤道
                    g.DrawEllipse(pl, -2.2f, -5.2f, 4.4f, 10.4f);        // 经线（正面）
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// 标题图标胶囊"🛠"字形（mockup 2129 行 mFormDevPanel 的 .dlg-title .ic）。
        ///
        /// 【设计取舍·V4.4.340 目检返工】最初画"锤子+扳手交叉"（两柄在下成 X、两工具头在上），
        /// 18px 下放大实测像"人形"（两条腿+头部+中央环带），语义完全跑偏。
        /// 现改为**单把开口扳手 45° 斜放**：柄 + C 形开口头，18px 下轮廓最干净，
        /// 仍是"工具"语义（与 🛠 同族），且不和标题文字抢注意力。
        ///
        /// 几何（未旋转坐标系，原点=胶囊中心，最后整体转 -45° 让头朝右上）：
        ///   柄：2.3×7.2 竖条，从 -0.6 向下到 6.6；
        ///   头：外径 6.2 的 C 形环带，中心 (0,-2.6)；开口 = 弧不画满（缺口 70°），
        ///        **不能拿底色盖缺口**——胶囊底是半透明渐变，盖不住会露补丁。
        /// 白色 78% 填充，与钥匙/齿轮等 12 种图标同一套语言；字形整体约 12×12。
        /// </summary>
        public static void DrawToolGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                g.TranslateTransform(cx, cy);
                g.RotateTransform(-45f);      // 头朝右上、柄伸向左下（经典扳手摆放）
                using (SolidBrush br = new SolidBrush(Color.FromArgb(200, Color.White)))
                {
                    // ① 柄：下端收一点圆角，避免 45° 旋转后尖端发毛
                    g.FillRectangle(br, -1.15f, -0.6f, 2.3f, 6.4f);
                    using (GraphicsPath tail = new GraphicsPath())
                    {
                        tail.AddArc(-1.15f, 4.6f, 2.3f, 2.3f, 0f, 180f);
                        g.FillPath(br, tail);
                    }

                    // ② 开口头：外弧 290° + 内弧反向 290°，闭合后即 C 形环带（缺口 70°）
                    using (GraphicsPath jaw = new GraphicsPath())
                    {
                        jaw.AddArc(-3.1f, -5.7f, 6.2f, 6.2f, -55f, 290f);      // 外弧：缺口朝上(-90°±35°)
                        jaw.AddArc(-1.55f, -4.15f, 3.1f, 3.1f, 235f, -290f);   // 内弧：反向闭合环带
                        jaw.CloseFigure();
                        g.FillPath(br, jaw);
                    }
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// LOGO 替换页标题图标（V4.4.348，mockup .dlg-title .ic 的"图片图块"🖼 等效）：
        /// 圆角小方块轮廓 + 内部右下小山形 + 左上小圆点（太阳）——经典"图片"图标几何，
        /// 白色填充/描边（与其它标题字形同一套白 78% 语言），18×18 胶囊内居中。
        /// GDI+ 填充自绘禁 emoji（ui-conventions §十一）。
        /// </summary>
        public static void DrawLogoGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                Color ink = Color.FromArgb(210, Color.White);
                // ① 图块外框：5.4×5.4 圆角 1.4 的描边方块（居中）
                using (Pen frame = new Pen(ink, 1.3f))
                using (GraphicsPath box = KxRoundPath.RoundRectPath(
                    new Rectangle((int)Math.Round(cx - 4.6f), (int)Math.Round(cy - 4.6f), 10, 10), 2))
                {
                    g.DrawPath(frame, box);
                }
                using (SolidBrush br = new SolidBrush(ink))
                {
                    // ② 左上太阳点：r1.2 实心圆
                    g.FillEllipse(br, cx - 2.6f, cy - 2.4f, 2.4f, 2.4f);
                    // ③ 右下山形：三角填充（底边贴框内下缘，顶尖偏右上）
                    using (GraphicsPath hill = new GraphicsPath())
                    {
                        hill.AddPolygon(new PointF[]
                        {
                            new PointF(cx - 3.4f, cy + 3.4f),
                            new PointF(cx + 0.6f, cy - 1.2f),
                            new PointF(cx + 3.4f, cy + 3.4f),
                        });
                        g.FillPath(br, hill);
                    }
                }
            }
            catch { }
            finally { g.Restore(st); }
        }

        /// <summary>
        /// PLC 测试页标题图标（V4.4.348，mockup 的 PLC 模块/芯片形）：中央圆角方块（芯片本体）
        /// + 两侧各三根针脚短线——芯片图标的几何等效，白色描边+填充，与其它标题字形同语言。
        /// 单件轮廓最干净（§二十四：18px 里别画两件工具交叉）。
        /// </summary>
        public static void DrawChipGlyph(Graphics g, Rectangle pill)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pill.Left + pill.Width / 2f, cy = pill.Top + pill.Height / 2f;
                Color ink = Color.FromArgb(210, Color.White);
                // ① 芯片本体：6×6 圆角 1.5 实心方块
                using (SolidBrush br = new SolidBrush(ink))
                using (GraphicsPath body = KxRoundPath.RoundRectPath(
                    new Rectangle((int)Math.Round(cx - 3f), (int)Math.Round(cy - 3f), 6, 6), 1))
                {
                    g.FillPath(br, body);
                }
                // ② 左右各三根针脚：1.3 宽短线，从本体边伸出去 2.6
                using (Pen pin = new Pen(ink, 1.3f))
                {
                    for (int i = -1; i <= 1; i++)
                    {
                        float py = cy + i * 2.4f;
                        g.DrawLine(pin, cx - 3f - 0.4f, py, cx - 3f - 3f, py);   // 左侧针脚
                        g.DrawLine(pin, cx + 3f + 0.4f, py, cx + 3f + 3f, py);   // 右侧针脚
                    }
                }
            }
            catch { }
            finally { g.Restore(st); }
        }
}
