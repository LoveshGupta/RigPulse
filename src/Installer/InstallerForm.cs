using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using LhmDashboard.Common;

namespace LhmDashboard.Setup
{
    public sealed class InstallerForm : Form
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private readonly TextBox _dirBox;
        private readonly ComboBox _ipCombo;
        private readonly TextBox _portBox;
        private readonly Label _endpointPreview;
        private readonly ModernToggleRow _chkWebServer;
        private readonly ModernToggleRow _chkFirewall;
        private readonly ModernToggleRow _chkShortcuts;
        private readonly ModernToggleRow _chkAutoStart;
        private readonly ModernToggleRow _chkLaunch;
        private readonly ModernProgressBar _progress;
        private readonly Label _statusLabel;
        private readonly Label _pctLabel;
        private readonly LinkLabel _detailsLink;
        private readonly TextBox _logBox;
        private readonly ModernButton _installBtn;
        private readonly ModernButton _cancelBtn;
        private readonly Button _minBtn;
        private readonly Button _closeBtn;

        private bool _detailsExpanded;
        private bool _installing;
        private const int BaseHeight = 560;
        private const int ExpandedHeight = 670;

        public InstallerForm()
        {
            Text = "RigPulse Setup";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(580, BaseHeight);
            DoubleBuffered = true;
            BackColor = Color.FromArgb(10, 13, 20);
            ForeColor = Color.FromArgb(232, 236, 244);
            Font = new Font("Segoe UI", 9.5f);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            string preferredIp = LhmConfigHelper.GetPreferredLocalIpv4();
            int freePort = LhmConfigHelper.FindFreePort(preferredIp, 8085);

            _minBtn = CreateTitleButton("—", new Point(504, 14));
            _minBtn.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _closeBtn = CreateTitleButton("✕", new Point(538, 14));
            _closeBtn.Click += (s, e) => { if (!_installing) Close(); };

            var title = new Label
            {
                Text = "RigPulse",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.FromArgb(240, 244, 252),
                BackColor = Color.Transparent,
                Location = new Point(74, 18),
                AutoSize = true
            };
            var subtitle = new Label
            {
                Text = "Bundled with LibreHardwareMonitor v0.9.6 · Auto Remote Web Server Setup",
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = Color.FromArgb(139, 148, 168),
                BackColor = Color.Transparent,
                Location = new Point(76, 46),
                AutoSize = true
            };

            // Card 1: Install Location
            var dirCard = new ModernCardPanel { Location = new Point(24, 84), Size = new Size(532, 78) };
            dirCard.Controls.Add(CreateSectionHeader("INSTALL LOCATION", new Point(16, 12)));

            _dirBox = new TextBox
            {
                Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RigPulse"),
                Location = new Point(16, 36),
                Width = 408,
                Height = 26,
                BackColor = Color.FromArgb(12, 16, 26),
                ForeColor = ForeColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.2f)
            };
            var browseBtn = new ModernButton
            {
                Text = "Browse",
                Location = new Point(432, 34),
                Size = new Size(84, 28),
                Font = new Font("Segoe UI", 8.8f)
            };
            browseBtn.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog { SelectedPath = _dirBox.Text })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _dirBox.Text = fbd.SelectedPath;
                }
            };
            dirCard.Controls.AddRange(new Control[] { _dirBox, browseBtn });

            // Card 2: Remote Web Server Configuration
            var netCard = new ModernCardPanel { Location = new Point(24, 174), Size = new Size(532, 112) };
            netCard.Controls.Add(CreateSectionHeader("REMOTE WEB SERVER (AUTO-DETECTED)", new Point(16, 12)));

            var lblIp = new Label
            {
                Text = "IP Address",
                Location = new Point(16, 36),
                AutoSize = true,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.2f)
            };
            _ipCombo = new ComboBox
            {
                Location = new Point(16, 54),
                Width = 220,
                DropDownStyle = ComboBoxStyle.DropDown,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(12, 16, 26),
                ForeColor = ForeColor,
                Font = new Font("Segoe UI", 9.2f)
            };
            List<string> ips = LhmConfigHelper.GetAvailableIpv4Addresses();
            foreach (string ip in ips)
                _ipCombo.Items.Add(ip);
            if (!_ipCombo.Items.Contains("*"))
                _ipCombo.Items.Add("*");
            _ipCombo.Text = preferredIp;
            _ipCombo.TextChanged += (s, e) => UpdateEndpointPreview();

            var lblPort = new Label
            {
                Text = "Free TCP Port",
                Location = new Point(250, 36),
                AutoSize = true,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.2f)
            };
            _portBox = new TextBox
            {
                Text = freePort.ToString(),
                Location = new Point(250, 55),
                Width = 90,
                BackColor = Color.FromArgb(12, 16, 26),
                ForeColor = ForeColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.2f)
            };
            _portBox.TextChanged += (s, e) => UpdateEndpointPreview();

            var probeBtn = new ModernButton
            {
                Text = "Detect Free Port",
                Location = new Point(350, 53),
                Size = new Size(166, 28),
                Font = new Font("Segoe UI", 8.8f)
            };
            probeBtn.Click += (s, e) =>
            {
                int found = LhmConfigHelper.FindFreePort((_ipCombo.Text ?? "").Trim(), 8085);
                _portBox.Text = found.ToString();
            };

            _endpointPreview = new Label
            {
                Location = new Point(16, 86),
                Size = new Size(500, 18),
                UseMnemonic = false,
                ForeColor = Color.FromArgb(46, 230, 166),
                Font = new Font("Consolas", 8.5f)
            };

            netCard.Controls.AddRange(new Control[] { lblIp, _ipCombo, lblPort, _portBox, probeBtn, _endpointPreview });

            // Card 3: Options
            var optCard = new ModernCardPanel { Location = new Point(24, 298), Size = new Size(532, 164) };
            optCard.Controls.Add(CreateSectionHeader("OPTIONS", new Point(16, 12)));

            _chkWebServer = new ModernToggleRow
            {
                Text = "Configure & start LibreHardwareMonitor Remote Web Server",
                Location = new Point(14, 34),
                Size = new Size(504, 24),
                Checked = true
            };
            _chkFirewall = new ModernToggleRow
            {
                Text = "Allow TCP port in Windows Firewall (LAN / remote access)",
                Location = new Point(14, 59),
                Size = new Size(504, 24),
                Checked = true
            };
            _chkShortcuts = new ModernToggleRow
            {
                Text = "Create Desktop and Start Menu shortcuts",
                Location = new Point(14, 84),
                Size = new Size(504, 24),
                Checked = true
            };
            _chkAutoStart = new ModernToggleRow
            {
                Text = "Start automatically at Windows sign-in (Scheduled Task)",
                Location = new Point(14, 109),
                Size = new Size(504, 24),
                Checked = false
            };
            _chkLaunch = new ModernToggleRow
            {
                Text = "Launch LibreHardwareMonitor & RigPulse after install",
                Location = new Point(14, 134),
                Size = new Size(504, 24),
                Checked = true
            };
            optCard.Controls.AddRange(new Control[] { _chkWebServer, _chkFirewall, _chkShortcuts, _chkAutoStart, _chkLaunch });

            // Progress & status area
            _statusLabel = new Label
            {
                Text = "Ready to install",
                Location = new Point(26, 474),
                Size = new Size(410, 18),
                ForeColor = Color.FromArgb(165, 178, 200),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.8f)
            };
            _pctLabel = new Label
            {
                Text = "0%",
                Location = new Point(440, 474),
                Size = new Size(52, 18),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(139, 148, 168),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 8.8f)
            };
            _detailsLink = new LinkLabel
            {
                Text = "Details",
                Location = new Point(498, 474),
                Size = new Size(58, 18),
                TextAlign = ContentAlignment.MiddleRight,
                LinkColor = Color.FromArgb(91, 140, 255),
                ActiveLinkColor = Color.FromArgb(46, 230, 166),
                BackColor = Color.Transparent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.5f)
            };
            _detailsLink.Click += (s, e) => ToggleDetails();

            _progress = new ModernProgressBar
            {
                Location = new Point(26, 496),
                Size = new Size(528, 8),
                Value = 0
            };

            _installBtn = new ModernButton
            {
                Text = "Install",
                IsPrimary = true,
                Location = new Point(436, 514),
                Size = new Size(118, 34)
            };
            _installBtn.Click += async (s, e) => await RunInstallAsync();

            _cancelBtn = new ModernButton
            {
                Text = "Cancel",
                IsPrimary = false,
                Location = new Point(332, 514),
                Size = new Size(94, 34)
            };
            _cancelBtn.Click += (s, e) => { if (!_installing) Close(); };

            _logBox = new TextBox
            {
                Location = new Point(24, 560),
                Size = new Size(532, 94),
                Multiline = true,
                ReadOnly = true,
                Visible = false,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(13, 17, 26),
                ForeColor = Color.FromArgb(156, 170, 196),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.2f)
            };

            Controls.AddRange(new Control[]
            {
                _minBtn, _closeBtn, title, subtitle,
                dirCard, netCard, optCard,
                _statusLabel, _pctLabel, _detailsLink, _progress,
                _cancelBtn, _installBtn, _logBox
            });

            UpdateEndpointPreview();
        }

        private Button CreateTitleButton(string text, Point loc)
        {
            var btn = new Button
            {
                Text = text,
                Location = loc,
                Size = new Size(28, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(156, 168, 190),
                Cursor = Cursors.Hand,
                TabStop = false,
                Font = new Font("Segoe UI", 9.5f)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(36, 46, 70);
            return btn;
        }

        private static Label CreateSectionHeader(string text, Point loc)
        {
            return new Label
            {
                Text = text,
                Location = loc,
                AutoSize = true,
                ForeColor = Color.FromArgb(124, 138, 166),
                Font = new Font("Segoe UI Semibold", 7.8f)
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < 80)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var gp1 = new GraphicsPath())
            {
                gp1.AddEllipse(-90, -110, 420, 280);
                using (var pgb1 = new PathGradientBrush(gp1))
                {
                    pgb1.CenterColor = Color.FromArgb(52, 46, 92, 210);
                    pgb1.SurroundColors = new[] { Color.Transparent };
                    g.FillPath(pgb1, gp1);
                }
            }
            using (var gp2 = new GraphicsPath())
            {
                gp2.AddEllipse(Width - 260, -90, 360, 260);
                using (var pgb2 = new PathGradientBrush(gp2))
                {
                    pgb2.CenterColor = Color.FromArgb(40, 46, 210, 166);
                    pgb2.SurroundColors = new[] { Color.Transparent };
                    g.FillPath(pgb2, gp2);
                }
            }

            using (var border = new Pen(Color.FromArgb(36, 48, 74), 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            DrawHeaderBadge(g, new RectangleF(24f, 18f, 40f, 40f));
        }

        private static void DrawHeaderBadge(Graphics g, RectangleF rect)
        {
            using (GraphicsPath path = DrawUtil.RoundedRect(rect, 10f))
            {
                using (var bg = new LinearGradientBrush(rect, Color.FromArgb(24, 34, 62), Color.FromArgb(14, 18, 30), 45f))
                    g.FillPath(bg, path);
                using (var pen = new Pen(Color.FromArgb(100, 91, 140, 255), 1.2f))
                    g.DrawPath(pen, path);
            }

            var arcRect = new RectangleF(rect.X + 8f, rect.Y + 8f, rect.Width - 16f, rect.Height - 16f);
            using (var track = new Pen(Color.FromArgb(55, 255, 255, 255), 2.5f))
            {
                track.StartCap = LineCap.Round;
                track.EndCap = LineCap.Round;
                g.DrawArc(track, arcRect, 135f, 270f);
            }
            using (var ab = new LinearGradientBrush(arcRect, Color.FromArgb(91, 140, 255), Color.FromArgb(46, 230, 166), 0f))
            using (var ap = new Pen(ab, 2.6f))
            {
                ap.StartCap = LineCap.Round;
                ap.EndCap = LineCap.Round;
                g.DrawArc(ap, arcRect, 135f, 210f);
            }
            using (var pp = new Pen(Color.FromArgb(46, 230, 166), 1.8f))
            {
                pp.LineJoin = LineJoin.Round;
                pp.StartCap = LineCap.Round;
                pp.EndCap = LineCap.Round;
                g.DrawLines(pp, new[]
                {
                    new PointF(rect.X + 12f, rect.Y + 21f),
                    new PointF(rect.X + 16f, rect.Y + 21f),
                    new PointF(rect.X + 19f, rect.Y + 14f),
                    new PointF(rect.X + 22f, rect.Y + 26f),
                    new PointF(rect.X + 25f, rect.Y + 19f),
                    new PointF(rect.X + 29f, rect.Y + 19f)
                });
            }
        }

        private void ToggleDetails()
        {
            _detailsExpanded = !_detailsExpanded;
            _logBox.Visible = _detailsExpanded;
            _detailsLink.Text = _detailsExpanded ? "Hide" : "Details";
            ClientSize = new Size(580, _detailsExpanded ? ExpandedHeight : BaseHeight);
            Invalidate();
        }

        private void UpdateEndpointPreview()
        {
            string ip = string.IsNullOrWhiteSpace(_ipCombo.Text) ? LhmConfigHelper.GetPreferredLocalIpv4() : _ipCombo.Text.Trim();
            int port;
            if (!int.TryParse((_portBox.Text ?? "").Trim(), out port) || port < 1024 || port > 65535)
                port = 8085;

            var cfg = new LhmEndpointConfig { ListenerIp = ip, ListenerPort = port, RunWebServer = true };
            _endpointPreview.Text = "RigPulse & Web Server URL:  " + cfg.ClientBaseUrl + "/data.json";
        }

        private async Task RunInstallAsync()
        {
            string dir = _dirBox.Text.Trim();
            string ip = string.IsNullOrWhiteSpace(_ipCombo.Text) ? LhmConfigHelper.GetPreferredLocalIpv4() : _ipCombo.Text.Trim();
            int port;
            if (!int.TryParse((_portBox.Text ?? "").Trim(), out port) || port < 1024 || port > 65535)
            {
                MessageBox.Show(this, "Please enter a valid TCP port between 1024 and 65535.", "Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(dir))
            {
                MessageBox.Show(this, "Please specify an installation folder.", "Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _installing = true;
            _installBtn.Enabled = false;
            _cancelBtn.Enabled = false;
            _closeBtn.Enabled = false;
            _logBox.Clear();

            var opts = new InstallOptions
            {
                InstallDir = dir,
                ListenerIp = ip,
                ListenerPort = port,
                ConfigureAndStartWebServer = _chkWebServer.Checked,
                AddFirewallRule = _chkFirewall.Checked,
                CreateShortcuts = _chkShortcuts.Checked,
                RegisterAutoStart = _chkAutoStart.Checked,
                LaunchAfterInstall = _chkLaunch.Checked
            };

            try
            {
                await Task.Run(() =>
                {
                    InstallerEngine.Install(opts, (pct, msg) =>
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _progress.Value = pct;
                            _pctLabel.Text = pct + "%";
                            _statusLabel.Text = msg;
                            _logBox.AppendText("[" + pct + "%] " + msg + "\r\n");
                        }));
                    });
                });

                _statusLabel.ForeColor = Color.FromArgb(46, 230, 166);
                _statusLabel.Text = "Installation completed successfully.";
                await Task.Delay(700);
                Close();
            }
            catch (Exception ex)
            {
                _installing = false;
                _statusLabel.ForeColor = Color.FromArgb(255, 92, 108);
                _statusLabel.Text = "Installation failed: " + ex.Message;
                _logBox.AppendText("ERROR: " + ex.Message + "\r\n");
                if (!_detailsExpanded) ToggleDetails();
                MessageBox.Show(this, "Installation failed:\n" + ex.Message, "Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _installBtn.Enabled = true;
                _cancelBtn.Enabled = true;
                _closeBtn.Enabled = true;
            }
        }
    }
}
