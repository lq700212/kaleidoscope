using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Kaleidoscope.UI.WinForms;

namespace KxGalleryWin
{
    /// <summary>
    /// WinForms 侧画廊截图（验证版：先只出一组按钮，确认主题 Token 与自绘链路可用）。
    /// </summary>
    internal static class Program
    {
        /// <summary>画布底色：与 WPF 画廊一致，白底控件边缘才看得出来。</summary>
        private static readonly Color CanvasBg = Color.FromArgb(0xF7, 0xF8, 0xFB);

        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var outDir = args.Length > 0
                    ? Path.GetFullPath(args[0])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "out");
                Directory.CreateDirectory(outDir);

                Shot(outDir, "win-01-buttons", 780, 132, panel =>
                {
                    panel.Controls.Add(Pill("确定", KxPillVariant.Default, 20, 20));
                    panel.Controls.Add(Pill("取消", KxPillVariant.Ghost, 120, 20));
                    panel.Controls.Add(Pill("保存", KxPillVariant.Ok, 220, 20));
                    panel.Controls.Add(Pill("删除", KxPillVariant.Danger, 320, 20));
                    panel.Controls.Add(Pill("警告", KxPillVariant.Warn, 420, 20));

                    panel.Controls.Add(Pill("成功描边", KxPillVariant.OkLine, 20, 70));
                    panel.Controls.Add(Pill("危险描边", KxPillVariant.DangerLine, 120, 70));
                    panel.Controls.Add(Pill("圆角矩形", KxPillVariant.Default, 220, 70, KxPillShape.Rounded));
                });

                Shot(outDir, "win-02-inputs", 780, 128, panel =>
                {
                    var input = new KxPillInput
                    {
                        PlaceholderText = "请输入载体编号",
                        Size = new Size(220, 32),
                        Location = new Point(20, 20),
                    };
                    input.Text = "0244";
                    panel.Controls.Add(input);

                    var combo = new KxPillComboBox
                    {
                        DropDownStyle = ComboBoxStyle.DropDownList,
                        Size = new Size(180, 32),
                        Location = new Point(260, 20),
                    };
                    combo.Items.AddRange(new object[] { "自动模式", "手动模式", "维护模式" });
                    combo.SelectedIndex = 0;
                    panel.Controls.Add(combo);

                    panel.Controls.Add(new KxPillDisplay
                    {
                        Text = "只读展示",
                        Size = new Size(140, 32),
                        Location = new Point(460, 20),
                    });

                    var rounded = new KxPillInput
                    {
                        Size = new Size(220, 32),
                        Location = new Point(20, 72),
                    };
                    rounded.Text = "第二个输入框";
                    panel.Controls.Add(rounded);
                });

                Shot(outDir, "win-03-cards", 780, 296, panel =>
                {
                    var card = new KxGroupCard("设备通讯")
                    {
                        Size = new Size(420, 240),
                        Location = new Point(24, 44),
                    };
                    panel.Controls.Add(card);
                    card.EnsureTitlePill();   // 必须在 Add 之后调（此时 Parent 才非空）

                    // 标题胶囊是挂在父容器上的独立控件；WinForms 后加的控件在更下层，
                    // 这里反射把它提到最前，否则胶囊跨出卡片上边框的那半截会被卡片盖住。
                    var pillField = typeof(KxGroupCard).GetField("_titlePill",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    (pillField?.GetValue(card) as Control)?.BringToFront();
                    card.SendToBack();   // 卡片让到最底层，跨在边框上的标题胶囊才不被盖

                    var innerInput = new KxPillInput
                    {
                        PlaceholderText = "读写器 IP",
                        Size = new Size(340, 32),
                        Location = new Point(20, 28),
                    };
                    innerInput.Text = "192.168.0.171";
                    card.Controls.Add(innerInput);

                    var ok = new KxStatusPill { Location = new Point(20, 80) };
                    ok.SetState(KxStatusKind.Ok, "运行中");
                    card.Controls.Add(ok);

                    var ng = new KxStatusPill { Location = new Point(150, 80) };
                    ng.SetState(KxStatusKind.Ng, "通讯异常");
                    card.Controls.Add(ng);

                    var warn = new KxStatusPill { Location = new Point(20, 118) };
                    warn.SetState(KxStatusKind.Warn, "待确认");
                    card.Controls.Add(warn);

                    var muted = new KxStatusPill { Location = new Point(150, 118) };
                    muted.SetState(KxStatusKind.Muted, "已停用");
                    card.Controls.Add(muted);

                    card.Controls.Add(new KxPillButton
                    {
                        Text = "应用",
                        Variant = KxPillVariant.Ok,
                        Size = new Size(88, 30),
                        Location = new Point(20, 170),
                    });
                });

                Console.WriteLine("done -> " + outDir);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAILED: " + ex);
                Environment.Exit(1);
            }
        }

        /// <summary>一张图 = 一个离屏窗体（真实句柄，自绘控件才会 OnPaint）。</summary>
        private static void Shot(string outDir, string name, int width, int height, Action<Panel> build)
        {
            using (var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                // PrintWindow 对完全移出屏幕的窗口会返回黑图（DWM 不给内容），
                // 所以放在屏幕左上角闪一下：抓完立即 Hide，不激活（ShowWithoutActivation）。
                Location = new Point(0, 0),
                ShowInTaskbar = false,
                ClientSize = new Size(width, height),
                BackColor = CanvasBg,
            })
            {
                var panel = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = CanvasBg,
                    Padding = new Padding(0),
                };
                form.Controls.Add(panel);
                // 统一中文字体：GDI+ DrawToBitmap 下默认字体缺部分中文字形（"删" 会画成方块）
                form.Font = new Font("Microsoft YaHei UI", 9F);
                build(panel);

                form.Show();
                // 抓图前清焦点：文本控件得焦时内容会被全选（蓝底），不是"长相"的一部分
                form.ActiveControl = null;
                Application.DoEvents();
                panel.Refresh();
                Application.DoEvents();

                var path = Path.Combine(outDir, name + ".png");
                using (var bmp = new Bitmap(width, height))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        // 用 PrintWindow 而不是 DrawToBitmap：后者对相互重叠的子控件
                        // （KxGroupCard 的标题胶囊跨在卡片边框上）会画反 Z 序，胶囊被卡片盖住。
                        var hdc = g.GetHdc();
                        try
                        {
                            NativeMethods.PrintWindow(form.Handle, hdc, NativeMethods.PW_RENDERFULLCONTENT);
                        }
                        finally
                        {
                            g.ReleaseHdc(hdc);
                        }
                    }
                    bmp.Save(path, ImageFormat.Png);
                }

                form.Hide();
                Console.WriteLine("  " + path);
            }
        }

        private static KxPillButton Pill(string text, KxPillVariant variant, int x, int y,
            KxPillShape shape = KxPillShape.Capsule) =>
            new KxPillButton
            {
                Text = text,
                Variant = variant,
                PillShape = shape,
                Size = new Size(88, 30),
                Location = new Point(x, y),
            };

        /// <summary>窗口截图 API（Z 序正确，重叠控件不会被画反）。</summary>
        private static class NativeMethods
        {
            public const uint PW_RENDERFULLCONTENT = 0x00000002;

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
        }
    }
}
