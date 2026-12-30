using System;
using System.Drawing;
using System.Windows.Forms;
using Kaleidoscope.Security;

namespace LicenseIssuer
{
    /// <summary>
    /// 授权签发工具主窗体（厂商内部专用；不随主程序 / 现场部署包分发）。
    ///
    /// 【做什么】把客户端发来的"设备码"粘进来 → 选永久/试用 → 一键签出"激活码"给客户。
    ///   设备码 = 前缀-&lt;指纹8hex&gt;-&lt;挑战8hex&gt;-&lt;校验4hex&gt;（如 AGING-…，由主程序激活窗展示），
    ///   激活码 = Base32(ECDsa 签名 + payload)，只有持私钥的本工具能生成。
    ///
    /// 【为什么长这样】签发是一次"抄码→粘贴→回传"的人工流程，界面目标只有三个：
    ///   ① 粘错码立刻看得见（实时解析出产品/指纹/挑战，与客户报的对不上就当场发现）；
    ///   ② 签出的码一眼可核对（只读输出框 + 复制按钮 + 产品/指纹回显）；
    ///   ③ 私钥状态常驻可见（路径/是否存在/是否 DPAPI 保护），避免"以为在用真私钥其实没读到"。
    ///   不做多文档/批量队列——现场签发量是每天几单，多一个功能多一处出错面。
    ///
    /// 【私钥红线】私钥文件（LicenseSignKey.dat）= 全部激活码的信任根：
    ///   · 绝不入库、绝不随任何部署包分发；丢失=以后无法续签（已发出的码仍有效）；
    ///   · 本工具启动时只读不写；【生成新密钥对】会让已发激活码全部失效，按钮带二次确认；
    ///   · 【保护私钥】把旧明文私钥原地升级为 DPAPI(CurrentUser)——拷到别的 Windows 用户/机器解不开。
    ///
    /// 【线程】全部操作是纯 CPU 计算（签名几毫秒），直接在 UI 线程跑；
    ///   不做后台线程是刻意选择：避免"复制时结果还没出来"的竞态，签发量也不需要。
    /// </summary>
    public sealed class IssuerForm : Form
    {
        // ════════════ 配色（与主程序浅色主题一致，不引外部主题库） ════════════
        private static readonly Color BannerColor = Color.FromArgb(0, 103, 192);
        private static readonly Color BannerTextColor = Color.White;
        private static readonly Color PanelBack = Color.White;
        private static readonly Color LabelColor = Color.FromArgb(60, 60, 60);
        private static readonly Color MutedColor = Color.FromArgb(110, 110, 110);
        private static readonly Color OkColor = Color.FromArgb(22, 140, 70);
        private static readonly Color WarnColor = Color.FromArgb(190, 90, 0);

        // ════════════ 控件 ════════════
        private TextBox _txtDeviceCode;
        private Label _lblParsed;
        private RadioButton _rdoPermanent;
        private RadioButton _rdoTrial;
        private NumericUpDown _nudDays;
        private Button _btnIssue;
        private TextBox _txtCode;
        private Button _btnCopy;
        private Label _lblKeyStatus;
        private Label _lblKeyPath;
        private Button _btnProtect;
        private Button _btnGenerate;
        private Label _lblMessage;
        private readonly ToolTip _toolTip = new ToolTip();

        /// <summary>构造窗体：全部界面代码手写（无 .Designer 分部），避免设计器重排打乱注释里的布局图。</summary>
        public IssuerForm()
        {
            BuildUi();
            RefreshKeyStatus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _toolTip.Dispose();
            base.Dispose(disposing);
        }

        // ════════════════════════════════════════════════════════════════════
        //  界面搭建
        //  布局（ClientSize 640×580，自上而下）：
        //  ┌──────────────────────────────────────────────────────────┐
        //  │ pnlBanner 蓝横幅 52px：授权签发工具（厂商内部专用）          │
        //  ├──────────────────────────────────────────────────────────┤
        //  │ ① 客户端设备码（粘贴整段）                                  │
        //  │    [ txtDeviceCode 多行 62px ]                            │
        //  │    lblParsed 实时解析：产品 / 指纹 / 挑战                   │
        //  │ ② 授权类型                                                │
        //  │    (•) 永久授权   ( ) 试用授权  [30] 天                    │
        //  │ ③ 生成                                                    │
        //  │    [ 生成激活码 ]                                          │
        //  │    [ txtCode 只读多行 96px ]                               │
        //  │    [ 复制激活码 ]                                          │
        //  │ ── 分隔线 ──────────────────────────────────────────────── │
        //  │ lblKeyStatus 私钥状态（绿=可用，橙=缺失/明文）              │
        //  │ lblKeyPath   私钥文件完整路径（单行省略，悬停看全文）        │
        //  │ [ 保护私钥 ]  [ 生成新密钥对… ]                             │
        //  │ lblMessage 操作结果行                                      │
        //  └──────────────────────────────────────────────────────────┘
        // ════════════════════════════════════════════════════════════════════
        private void BuildUi()
        {
            Text = "授权签发工具（厂商内部）";
            ClientSize = new Size(640, 580);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PanelBack;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 134);
            AutoScaleMode = AutoScaleMode.Font;

            // —— 顶部蓝横幅
            Panel pnlBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BackColor = BannerColor,
            };
            Label lblTitle = new Label
            {
                Text = "授权签发工具（厂商内部专用）",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = BannerTextColor,
                Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold, GraphicsUnit.Point, 134),
            };
            pnlBanner.Controls.Add(lblTitle);
            Controls.Add(pnlBanner);

            // —— 主体（手动绝对定位：窗口固定大小，比 TableLayoutPanel 更好对齐注释里的布局图）
            const int left = 24;
            const int width = 592;   // 640 - 24*2

            Label lblStep1 = new Label
            {
                Text = "① 客户端设备码（从激活窗复制整段粘贴）",
                Left = left, Top = 68, Width = width, Height = 20,
                ForeColor = LabelColor,
            };
            Controls.Add(lblStep1);

            _txtDeviceCode = new TextBox
            {
                Left = left, Top = 92, Width = width, Height = 62,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point, 134),
            };
            _txtDeviceCode.TextChanged += (s, e) => ParseDeviceCodePreview();
            Controls.Add(_txtDeviceCode);

            _lblParsed = new Label
            {
                Text = "解析结果：等待粘贴设备码…",
                Left = left, Top = 160, Width = width, Height = 20,
                ForeColor = MutedColor,
            };
            Controls.Add(_lblParsed);

            Label lblStep2 = new Label
            {
                Text = "② 授权类型",
                Left = left, Top = 194, Width = width, Height = 20,
                ForeColor = LabelColor,
            };
            Controls.Add(lblStep2);

            _rdoPermanent = new RadioButton
            {
                Text = "永久授权",
                Left = left, Top = 218, Width = 110, Height = 24,
                Checked = true,
                ForeColor = LabelColor,
            };
            _rdoPermanent.CheckedChanged += (s, e) => SyncDaysEnabled();
            Controls.Add(_rdoPermanent);

            _rdoTrial = new RadioButton
            {
                Text = "试用授权",
                Left = left + 120, Top = 218, Width = 110, Height = 24,
                ForeColor = LabelColor,
            };
            _rdoTrial.CheckedChanged += (s, e) => SyncDaysEnabled();
            Controls.Add(_rdoTrial);

            _nudDays = new NumericUpDown
            {
                Left = left + 236, Top = 218, Width = 70, Height = 24,
                Minimum = 1, Maximum = 255, Value = 30,
                Enabled = false,   // 默认永久授权，试用天数置灰
            };
            Controls.Add(_nudDays);

            Label lblDays = new Label
            {
                Text = "天（1~255）",
                Left = left + 312, Top = 222, Width = 100, Height = 20,
                ForeColor = MutedColor,
            };
            Controls.Add(lblDays);

            Label lblStep3 = new Label
            {
                Text = "③ 生成激活码",
                Left = left, Top = 258, Width = width, Height = 20,
                ForeColor = LabelColor,
            };
            Controls.Add(lblStep3);

            _btnIssue = new Button
            {
                Text = "生成激活码",
                Left = left, Top = 282, Width = 140, Height = 32,
                BackColor = BannerColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
            };
            _btnIssue.FlatAppearance.BorderSize = 0;
            _btnIssue.Click += (s, e) => IssueCode();
            Controls.Add(_btnIssue);

            _txtCode = new TextBox
            {
                Left = left, Top = 322, Width = width, Height = 96,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BackColor = Color.FromArgb(248, 248, 248),
                Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point, 134),
            };
            Controls.Add(_txtCode);

            _btnCopy = new Button
            {
                Text = "复制激活码",
                Left = left, Top = 426, Width = 140, Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = LabelColor,
                Enabled = false,   // 没生成前不可复制
            };
            _btnCopy.FlatAppearance.BorderColor = Color.FromArgb(190, 190, 190);
            _btnCopy.Click += (s, e) => CopyCode();
            Controls.Add(_btnCopy);

            // —— 分隔线 + 私钥状态区
            Panel pnlSep = new Panel
            {
                Left = left, Top = 470, Width = width, Height = 1,
                BackColor = Color.FromArgb(220, 220, 220),
            };
            Controls.Add(pnlSep);

            _lblKeyStatus = new Label
            {
                Text = "私钥状态：读取中…",
                Left = left, Top = 480, Width = width, Height = 20,
                ForeColor = MutedColor,
                AutoEllipsis = true,   // 单行尾部省略：Label 非 AutoSize 时文本超宽会自动换行，第二行会被高度裁掉
            };
            Controls.Add(_lblKeyStatus);

            // 路径独立一行：状态文案 + 路径拼在一条里会贴着 592px 上限，路径稍长就整段换行消失
            _lblKeyPath = new Label
            {
                Text = "",
                Left = left, Top = 502, Width = width, Height = 18,
                ForeColor = MutedColor,
                AutoEllipsis = true,
            };
            Controls.Add(_lblKeyPath);

            _btnProtect = new Button
            {
                Text = "保护私钥（DPAPI）",
                Left = left, Top = 528, Width = 150, Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = LabelColor,
            };
            _btnProtect.FlatAppearance.BorderColor = Color.FromArgb(190, 190, 190);
            _btnProtect.Click += (s, e) => ProtectKey();
            Controls.Add(_btnProtect);

            _btnGenerate = new Button
            {
                Text = "生成新密钥对…",
                Left = left + 162, Top = 528, Width = 150, Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = WarnColor,
            };
            _btnGenerate.FlatAppearance.BorderColor = Color.FromArgb(220, 190, 160);
            _btnGenerate.Click += (s, e) => GenerateKeyPair();
            Controls.Add(_btnGenerate);

            _lblMessage = new Label
            {
                Text = "",
                Left = left + 324, Top = 534, Width = width - 324, Height = 20,
                ForeColor = MutedColor,
                TextAlign = ContentAlignment.MiddleRight,
            };
            Controls.Add(_lblMessage);
        }

        // ════════════════════════════════════════════════════════════════════
        //  业务动作
        // ════════════════════════════════════════════════════════════════════

        /// <summary>
        /// 实时解析设备码并回显（不弹窗、不阻塞输入）。
        /// 目的：粘错产品/粘错行时，签发人当场就能发现"解析结果与客户报的对不上"，
        /// 而不是签出一张客户激活不了的码再来回追。
        /// </summary>
        private void ParseDeviceCodePreview()
        {
            string text = (_txtDeviceCode.Text ?? "").Trim();
            if (text.Length == 0)
            {
                _lblParsed.Text = "解析结果：等待粘贴设备码…";
                _lblParsed.ForeColor = MutedColor;
                return;
            }
            ushort pid; string fp8, ch8;
            if (!LicenseCodec.TryParseDeviceCode(text, out pid, out fp8, out ch8))
            {
                _lblParsed.Text = "解析结果：格式不正确（应形如 前缀-XXXXXXXX-XXXXXXXX-XXXX）";
                _lblParsed.ForeColor = WarnColor;
                return;
            }
            _lblParsed.Text = "解析结果：" + LicenseCodec.GetProductName(pid)
                + "  指纹 " + fp8 + "  挑战 " + ch8;
            _lblParsed.ForeColor = OkColor;
        }

        /// <summary>永久/试用切换时联动天数输入框（永久无天数，置灰防误填）。</summary>
        private void SyncDaysEnabled()
        {
            _nudDays.Enabled = _rdoTrial.Checked;
        }

        /// <summary>
        /// 签发激活码：设备码解析 → payload → ECDsa 签名 → Base32。
        /// 失败一律 MessageBox 展示原因（私钥缺失/设备码非法），绝不静默出空码。
        /// </summary>
        private void IssueCode()
        {
            _btnCopy.Enabled = false;
            _txtCode.Text = "";
            try
            {
                string deviceCode = (_txtDeviceCode.Text ?? "").Trim();
                if (deviceCode.Length == 0)
                {
                    ShowMessage("请先粘贴客户端设备码", true);
                    return;
                }
                if (!LicenseIssuerCore.HasPrivateKey())
                {
                    ShowMessage("私钥文件不存在，无法签发", true);
                    MessageBox.Show(this,
                        "签发私钥不存在：\r\n" + LicenseIssuerCore.KeyFilePath
                        + "\r\n\r\n请先把厂商备份的 LicenseSignKey.dat 放到该目录（或用 --import-key 导入）。",
                        "私钥缺失", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                bool permanent = _rdoPermanent.Checked;
                int days = permanent ? 0 : (int)_nudDays.Value;

                ushort pid; string fp8, ch8;
                string code = LicenseIssuerCore.IssueActivationCode(
                    deviceCode, permanent, days, null, out pid, out fp8, out ch8);

                _txtCode.Text = code;
                _btnCopy.Enabled = true;
                ShowMessage(permanent ? "已生成永久授权码" : ("已生成 " + days + " 天试用授权码"), false);
            }
            catch (Exception ex)
            {
                ShowMessage("签发失败", true);
                MessageBox.Show(this, ex.Message, "签发失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>复制激活码到剪贴板（空内容不给复制，按钮已按生成状态置灰）。</summary>
        private void CopyCode()
        {
            try
            {
                string code = (_txtCode.Text ?? "").Trim();
                if (code.Length == 0) return;
                Clipboard.SetText(code);
                ShowMessage("激活码已复制到剪贴板", false);
            }
            catch (Exception ex)
            {
                ShowMessage("复制失败", true);
                MessageBox.Show(this, ex.Message, "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>把旧明文私钥升级为 DPAPI 保护（幂等；失败不动原文件）。</summary>
        private void ProtectKey()
        {
            try
            {
                if (!LicenseIssuerCore.HasPrivateKey())
                {
                    MessageBox.Show(this, "私钥文件不存在：\r\n" + LicenseIssuerCore.KeyFilePath,
                        "私钥缺失", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (LicenseIssuerCore.IsProtectedKeyFile())
                {
                    MessageBox.Show(this, "私钥已是 DPAPI 保护格式，无需重复操作。",
                        "已经保护", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                bool ok = LicenseIssuerCore.ProtectKeyFile();
                if (ok)
                {
                    MessageBox.Show(this,
                        "已升级为 DPAPI(CurrentUser) 保护：\r\n该私钥文件此后只有当前 Windows 用户能读取。",
                        "保护成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(this,
                        "升级失败（文件不是明文格式，或写入失败）。\r\n原文件未做任何改动。",
                        "保护失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                RefreshKeyStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "保护失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 生成新 P-256 密钥对（换钥 = 已发激活码全部失效）。
        /// 双重确认：这里只用于"全新产品初始化 / 私钥确认泄漏必须换钥"，日常绝不点。
        /// </summary>
        private void GenerateKeyPair()
        {
            if (LicenseIssuerCore.HasPrivateKey())
            {
                MessageBox.Show(this,
                    "本工具目录已存在私钥：\r\n" + LicenseIssuerCore.KeyFilePath
                    + "\r\n\r\n换密钥对会让【所有已发激活码失效】，且需重新编译全部产品。\r\n"
                    + "如确需换钥：先备份并手工删除该文件，再执行本操作。",
                    "拒绝覆盖", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(this,
                    "将生成全新的 P-256 密钥对并显示新公钥。\r\n"
                    + "换钥后，所有产品必须把 LicenseCodec.PubKeyB64 换成新公钥并重新编译，\r\n"
                    + "此前签发的激活码全部作废。\r\n\r\n确定继续？",
                    "换密钥对（危险操作）", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            try
            {
                string pub = LicenseIssuerCore.GenerateKeyPair();
                _txtCode.Text = "PUBKEY=" + pub;
                _btnCopy.Enabled = true;
                RefreshKeyStatus();
                MessageBox.Show(this,
                    "密钥对已生成，私钥已 DPAPI 保护写入：\r\n" + LicenseIssuerCore.KeyFilePath
                    + "\r\n\r\n请把下面公钥回填 LicenseCodec.PubKeyB64 并重编全部使用方：\r\n\r\n" + pub,
                    "生成成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "生成失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 刷新底部私钥状态（状态一行、路径一行）。
        /// 【为什么拆两行】状态文案 + 完整路径拼成一条时已贴近 Label 宽度上限（592px），
        /// 路径稍长就触发 Label 自动换行，而 Label 只有一行高——整段路径被裁掉只剩前面的破折号。
        /// 拆开后路径独占整行（仍设 AutoEllipsis 单行省略保底），悬停路径行可看完整文本。
        /// </summary>
        private void RefreshKeyStatus()
        {
            string pathText = "路径：" + LicenseIssuerCore.KeyFilePath;
            _lblKeyPath.Text = pathText;
            _toolTip.SetToolTip(_lblKeyPath, pathText);

            bool exists = LicenseIssuerCore.HasPrivateKey();
            bool protectedKey = LicenseIssuerCore.IsProtectedKeyFile();
            if (!exists)
            {
                _lblKeyStatus.Text = "私钥状态：缺失";
                _lblKeyStatus.ForeColor = WarnColor;
                _btnProtect.Enabled = false;
            }
            else if (protectedKey)
            {
                _lblKeyStatus.Text = "私钥状态：可用（DPAPI 保护）";
                _lblKeyStatus.ForeColor = OkColor;
                _btnProtect.Enabled = false;
            }
            else
            {
                _lblKeyStatus.Text = "私钥状态：可用（明文，建议点【保护私钥】）";
                _lblKeyStatus.ForeColor = WarnColor;
                _btnProtect.Enabled = true;
            }
            _btnGenerate.Enabled = !exists;   // 有私钥时不提供"生成新密钥对"（防误点覆盖）
        }

        private void ShowMessage(string text, bool isError)
        {
            _lblMessage.Text = text;
            _lblMessage.ForeColor = isError ? Color.FromArgb(190, 40, 40) : OkColor;
        }
    }
}
