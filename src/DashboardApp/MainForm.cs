using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LhmDashboard.Common;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LhmDashboard.App
{
    public sealed class MainForm : Form
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MINIMIZE = 0xF020;
        private const uint WM_CLOSE = 0x0010;

        private delegate bool EnumThreadWndProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(int dwThreadId, EnumThreadWndProc lpfn, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private readonly string _installDir;
        private readonly string _lhmExePath;
        private readonly string _lhmConfigPath;
        private readonly string _dashboardDir;
        private readonly AppSettings _settings;

        private LhmEndpointConfig _endpoint;
        private LocalStaticServer _server;
        private WebView2 _webView;
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _endpointMenuItem;
        private ToolStripMenuItem _trayOnCloseItem;
        private ToolStripMenuItem _fullscreenMenuItem;
        private ToolStripMenuItem _autoStartMenuItem;

        private bool _forceExit;
        private bool _isFullscreen;
        private FormBorderStyle _prevBorder;
        private FormWindowState _prevState;
        private EventWaitHandle _restoreEvent;
        private CancellationTokenSource _restoreCts;

        private readonly bool _selfTest;

        public MainForm(string installDir, string cliSrcOverride, bool startMinimized, bool selfTest = false)
        {
            _selfTest = selfTest;
            _installDir = installDir;
            _lhmExePath = Path.Combine(_installDir, "LibreHardwareMonitor", "LibreHardwareMonitor.exe");
            _lhmConfigPath = Path.Combine(_installDir, "LibreHardwareMonitor", "LibreHardwareMonitor.config");
            _dashboardDir = Path.Combine(_installDir, "Dashboard");
            _settings = AppSettings.Load();
            _endpoint = ResolveEndpoint(cliSrcOverride);

            Text = "RigPulse — " + _endpoint.ClientBaseUrl;
            BackColor = Color.FromArgb(10, 13, 20);
            ForeColor = Color.FromArgb(232, 236, 244);
            MinimumSize = new Size(760, 520);
            Size = new Size(_settings.WindowWidth, _settings.WindowHeight);
            StartPosition = FormStartPosition.CenterScreen;
            if (_settings.Maximized)
                WindowState = FormWindowState.Maximized;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            InitWebViewHost();

            if (startMinimized)
                WindowState = FormWindowState.Minimized;

            Load += async (s, e) =>
            {
                InitTrayIcon();
                StartRestoreListener();
                if (startMinimized)
                    HideToTray();
                else if (_settings.Fullscreen && !_selfTest)
                    SetFullscreen(true, saveSetting: false);
                await InitializeAsync();
            };
            FormClosing += OnFormClosing;
            Resize += OnFormResize;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_SYSCOMMAND && (m.WParam.ToInt64() & 0xFFF0L) == SC_MINIMIZE)
            {
                HideToTray();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnableDarkTitleBar();
        }

        private void EnableDarkTitleBar()
        {
            try
            {
                int val = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref val, sizeof(int));
            }
            catch { }
        }

        private LhmEndpointConfig ResolveEndpoint(string cliSrcOverride)
        {
            if (!string.IsNullOrWhiteSpace(cliSrcOverride))
            {
                Uri u;
                if (Uri.TryCreate(cliSrcOverride.Trim(), UriKind.Absolute, out u))
                {
                    return new LhmEndpointConfig
                    {
                        ListenerIp = u.Host,
                        ListenerPort = u.Port > 0 ? u.Port : 8085,
                        RunWebServer = true
                    };
                }
            }

            if (File.Exists(_lhmConfigPath))
                return LhmConfigHelper.ReadLhmConfig(_lhmConfigPath);

            string jsonCfg = Path.Combine(_installDir, "dashboard-config.json");
            if (File.Exists(jsonCfg))
            {
                try
                {
                    string txt = File.ReadAllText(jsonCfg);
                    Match ipM = Regex.Match(txt, "\"listenerIp\"\\s*:\\s*\"([^\"]+)\"");
                    Match portM = Regex.Match(txt, "\"listenerPort\"\\s*:\\s*(\\d+)");
                    if (ipM.Success && portM.Success)
                    {
                        return new LhmEndpointConfig
                        {
                            ListenerIp = ipM.Groups[1].Value,
                            ListenerPort = int.Parse(portM.Groups[1].Value),
                            RunWebServer = true
                        };
                    }
                }
                catch { }
            }

            return new LhmEndpointConfig
            {
                ListenerIp = LhmConfigHelper.GetPreferredLocalIpv4(),
                ListenerPort = 8085,
                RunWebServer = true
            };
        }

        private void InitTrayIcon()
        {
            var menu = new ContextMenuStrip();
            var toggleItem = new ToolStripMenuItem("Hide Dashboard");
            toggleItem.Font = new Font(toggleItem.Font, FontStyle.Bold);
            toggleItem.Click += (s, e) => ToggleVisibilityFromTray();
            menu.Opening += (s, e) =>
            {
                bool isShown = Visible && WindowState != FormWindowState.Minimized;
                toggleItem.Text = isShown ? "Hide Dashboard" : "Show Dashboard";
                if (_autoStartMenuItem != null)
                    _autoStartMenuItem.Checked = LhmConfigHelper.IsAutoStartEnabled();
            };

            _endpointMenuItem = new ToolStripMenuItem("Endpoint: " + _endpoint.ClientBaseUrl);
            _endpointMenuItem.Click += (s, e) =>
            {
                try { Clipboard.SetText(_endpoint.ClientBaseUrl + "/data.json"); } catch { }
            };

            var configItem = new ToolStripMenuItem("Configure Server IP && Port...");
            configItem.Click += (s, e) => OpenServerConfigDialog();

            var browserItem = new ToolStripMenuItem("Open in Default Browser");
            browserItem.Click += (s, e) => OpenInBrowser();

            var launchLhmItem = new ToolStripMenuItem("Launch LibreHardwareMonitor");
            launchLhmItem.Click += (s, e) => EnsureLhmProcessRunning(forceShow: true);

            _trayOnCloseItem = new ToolStripMenuItem("Minimize to Tray on Close")
            {
                CheckOnClick = true,
                Checked = _settings.MinimizeToTrayOnClose
            };
            _trayOnCloseItem.CheckedChanged += (s, e) =>
            {
                _settings.MinimizeToTrayOnClose = _trayOnCloseItem.Checked;
                _settings.Save();
            };

            _fullscreenMenuItem = new ToolStripMenuItem("Fullscreen (F11)")
            {
                Checked = _isFullscreen
            };
            _fullscreenMenuItem.Click += (s, e) =>
            {
                if (!Visible) RestoreFromTray();
                ToggleFullscreen();
            };

            _autoStartMenuItem = new ToolStripMenuItem("Start on Windows Sign-in")
            {
                Checked = LhmConfigHelper.IsAutoStartEnabled()
            };
            _autoStartMenuItem.Click += (s, e) => ToggleAutoStart();

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) =>
            {
                _forceExit = true;
                Close();
            };

            menu.Items.Add(toggleItem);
            menu.Items.Add(_endpointMenuItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_fullscreenMenuItem);
            menu.Items.Add(configItem);
            menu.Items.Add(browserItem);
            menu.Items.Add(launchLhmItem);
            menu.Items.Add(_trayOnCloseItem);
            menu.Items.Add(_autoStartMenuItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = Icon ?? SystemIcons.Application,
                Text = "RigPulse (click to show/hide)",
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    ToggleVisibilityFromTray();
            };
        }

        private void ToggleAutoStart()
        {
            bool enable = !LhmConfigHelper.IsAutoStartEnabled();
            bool ok = LhmConfigHelper.SetAutoStartEnabled(enable, _lhmExePath, Application.ExecutablePath);
            if (_autoStartMenuItem != null)
                _autoStartMenuItem.Checked = LhmConfigHelper.IsAutoStartEnabled();

            if (!ok)
            {
                MessageBox.Show(
                    "Could not update Windows sign-in auto-start scheduled task. Make sure RigPulse is running as Administrator.",
                    "RigPulse",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void ToggleVisibilityFromTray()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
                HideToTray();
            else
                RestoreFromTray();
        }

        private void InitWebViewHost()
        {
            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(10, 13, 20)
            };
            Controls.Add(_webView);
        }

        private static void LogDiag(string msg, bool reset = false)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigPulse");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "startup.log");
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine;
                if (reset) File.WriteAllText(path, line);
                else File.AppendAllText(path, line);
            }
            catch { }
        }

        private async Task InitializeAsync()
        {
            LogDiag("InitializeAsync start", reset: true);
            try
            {
                _server = new LocalStaticServer(_dashboardDir, () => _endpoint.ClientBaseUrl);
                _server.Start();
                LogDiag("LocalStaticServer started at " + _server.BaseUrl);
            }
            catch (Exception ex)
            {
                LogDiag("LocalStaticServer error: " + ex);
                MessageBox.Show(
                    "Failed to start local dashboard UI server:\n" + ex.Message,
                    "RigPulse",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            // Ensure LibreHardwareMonitor is running in background before/during page load
            Task ignored = Task.Run(() => EnsureLhmEndpointReadyAsync());

            try
            {
                string userDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RigPulse",
                    "WebView2");
                Directory.CreateDirectory(userDataDir);

                var options = new CoreWebView2EnvironmentOptions(
                    "--disable-features=PrivateNetworkAccessRespectPreflightResults,BlockInsecurePrivateNetworkRequests");
                LogDiag("Creating CoreWebView2Environment");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir, options);
                LogDiag("Calling EnsureCoreWebView2Async");
                await _webView.EnsureCoreWebView2Async(env);
                LogDiag("EnsureCoreWebView2Async done");

                _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
                _webView.CoreWebView2.Settings.IsZoomControlEnabled = true;
                _webView.CoreWebView2.Settings.IsWebMessageEnabled = true;
                _webView.CoreWebView2.WebMessageReceived += (s, args) =>
                {
                    try
                    {
                        string msg = args.TryGetWebMessageAsString();
                        if (msg == "toggleFullscreen")
                            BeginInvoke((Action)ToggleFullscreen);
                        else if (msg == "exitFullscreen")
                            BeginInvoke((Action)(() => SetFullscreen(false)));
                        else if (msg == "getFullscreen")
                            BeginInvoke((Action)NotifyWebFullscreenState);
                    }
                    catch { }
                };
                _webView.CoreWebView2.NavigationCompleted += async (s, args) =>
                {
                    LogDiag("NavigationCompleted IsSuccess=" + args.IsSuccess + " Status=" + args.WebErrorStatus);
                    if (args.IsSuccess)
                        NotifyWebFullscreenState();
                    if (_selfTest && args.IsSuccess)
                    {
                        await Task.Delay(2500);
                        try
                        {
                            string srcText = await _webView.CoreWebView2.ExecuteScriptAsync("document.getElementById('src').textContent");
                            string stxt = await _webView.CoreWebView2.ExecuteScriptAsync("document.getElementById('stxt').textContent");
                            string host = await _webView.CoreWebView2.ExecuteScriptAsync("document.getElementById('host').textContent");
                            LogDiag("SelfTest src=" + srcText + " stxt=" + stxt + " host=" + host);
                        }
                        catch (Exception ex)
                        {
                            LogDiag("SelfTest script error: " + ex.Message);
                        }
                        _forceExit = true;
                        Close();
                    }
                };
                _webView.CoreWebView2.NewWindowRequested += (s, args) =>
                {
                    args.Handled = true;
                    try { Process.Start(new ProcessStartInfo(args.Uri) { UseShellExecute = true }); } catch { }
                };

                NavigateToDashboard();
            }
            catch (Exception ex)
            {
                LogDiag("WebView2 error: " + ex);
                DialogResult res = MessageBox.Show(
                    "Microsoft Edge WebView2 failed to initialize:\n" + ex.Message +
                    "\n\nOpen RigPulse in your default browser instead?",
                    "RigPulse",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (res == DialogResult.Yes)
                    OpenInBrowser();
            }
        }

        private void NavigateToDashboard()
        {
            if (_server == null || _webView == null || _webView.CoreWebView2 == null)
                return;

            string target = _server.BaseUrl + "/dashboard.html?src=" + Uri.EscapeDataString(_endpoint.ClientBaseUrl);
            LogDiag("Navigating to " + target);
            _webView.CoreWebView2.Navigate(target);
            Text = "RigPulse — " + _endpoint.ClientBaseUrl;
            if (_endpointMenuItem != null)
                _endpointMenuItem.Text = "Endpoint: " + _endpoint.ClientBaseUrl;
        }

        private async Task EnsureLhmEndpointReadyAsync()
        {
            if (IsLhmEndpointResponding(_endpoint.ClientBaseUrl))
                return;

            EnsureLhmProcessRunning(forceShow: false);

            for (int i = 0; i < 12; i++)
            {
                await Task.Delay(500).ConfigureAwait(false);
                if (IsLhmEndpointResponding(_endpoint.ClientBaseUrl))
                    break;
            }
        }

        private static bool IsLhmEndpointResponding(string baseUrl)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(baseUrl.TrimEnd('/') + "/data.json");
                req.Method = "GET";
                req.Timeout = 700;
                req.ReadWriteTimeout = 700;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return (int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300;
                }
            }
            catch
            {
                return false;
            }
        }

        private void EnsureLhmProcessRunning(bool forceShow)
        {
            try
            {
                Process[] existing = Process.GetProcessesByName("LibreHardwareMonitor");
                if (existing.Length > 0 && !forceShow)
                    return;

                if (File.Exists(_lhmExePath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = _lhmExePath,
                        WorkingDirectory = Path.GetDirectoryName(_lhmExePath),
                        UseShellExecute = true
                    });
                }
            }
            catch { }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5 || keyData == (Keys.Control | Keys.R))
            {
                if (_webView != null && _webView.CoreWebView2 != null)
                    _webView.Reload();
                return true;
            }
            if (keyData == Keys.F11)
            {
                ToggleFullscreen();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Oemcomma))
            {
                OpenServerConfigDialog();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ToggleFullscreen()
        {
            SetFullscreen(!_isFullscreen);
        }

        private void SetFullscreen(bool enable, bool saveSetting = true)
        {
            if (enable == _isFullscreen)
            {
                NotifyWebFullscreenState();
                return;
            }

            if (enable)
            {
                _prevBorder = FormBorderStyle;
                _prevState = WindowState;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                WindowState = FormWindowState.Maximized;
                _isFullscreen = true;
            }
            else
            {
                FormBorderStyle = _prevBorder == FormBorderStyle.None ? FormBorderStyle.Sizable : _prevBorder;
                WindowState = _prevState == FormWindowState.Minimized ? FormWindowState.Normal : _prevState;
                _isFullscreen = false;
            }

            if (_fullscreenMenuItem != null)
                _fullscreenMenuItem.Checked = _isFullscreen;

            if (saveSetting)
            {
                _settings.Fullscreen = _isFullscreen;
                _settings.Save();
            }

            NotifyWebFullscreenState();
        }

        private void NotifyWebFullscreenState()
        {
            try
            {
                if (_webView != null && _webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.PostWebMessageAsJson(
                        "{\"type\":\"fullscreen\",\"active\":" + (_isFullscreen ? "true" : "false") + "}");
                }
            }
            catch { }
        }

        private void OpenServerConfigDialog()
        {
            using (var dlg = new ServerConfigForm(_endpoint.ListenerIp, _endpoint.ListenerPort))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                string newIp = string.IsNullOrWhiteSpace(dlg.SelectedIp) ? LhmConfigHelper.GetPreferredLocalIpv4() : dlg.SelectedIp;
                int newPort = dlg.SelectedPort;

                if (dlg.RestartLhm)
                {
                    try
                    {
                        if (Program.IsCurrentProcessElevated())
                        {
                            Program.ApplyServerConfigElevated(_installDir, newIp, newPort);
                        }
                        else
                        {
                            var psi = new ProcessStartInfo
                            {
                                FileName = Application.ExecutablePath,
                                Arguments = string.Format("--apply-config \"{0}\" {1} \"{2}\"", newIp, newPort, _installDir),
                                UseShellExecute = true,
                                Verb = "runas"
                            };
                            using (Process p = Process.Start(psi))
                            {
                                if (p != null) p.WaitForExit();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            "Could not apply LibreHardwareMonitor configuration:\n" + ex.Message,
                            "RigPulse",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                }

                _endpoint = new LhmEndpointConfig
                {
                    ListenerIp = newIp,
                    ListenerPort = newPort,
                    RunWebServer = true
                };
                NavigateToDashboard();
            }
        }

        private void OpenInBrowser()
        {
            if (_server == null) return;
            string url = _server.BaseUrl + "/dashboard.html?src=" + Uri.EscapeDataString(_endpoint.ClientBaseUrl);
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void StartRestoreListener()
        {
            if (_selfTest) return;
            try
            {
                _restoreEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\RigPulseShowEvent");
                _restoreCts = new CancellationTokenSource();
                CancellationToken ct = _restoreCts.Token;
                Task ignored = Task.Run(() =>
                {
                    while (!ct.IsCancellationRequested)
                    {
                        if (_restoreEvent.WaitOne(500))
                        {
                            try
                            {
                                BeginInvoke((Action)RestoreFromTray);
                            }
                            catch { }
                        }
                    }
                }, ct);
            }
            catch { }
        }

        public void HideToTray()
        {
            if (_trayIcon != null)
                _trayIcon.Visible = true;
            Hide();
        }

        public void RestoreFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OnFormResize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized && !_selfTest)
            {
                HideToTray();
                return;
            }

            if (WindowState == FormWindowState.Normal && !_isFullscreen)
            {
                _settings.WindowWidth = Width;
                _settings.WindowHeight = Height;
                _settings.Maximized = false;
            }
            else if (WindowState == FormWindowState.Maximized && !_isFullscreen)
            {
                _settings.Maximized = true;
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_forceExit && _settings.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            _settings.Save();
            try
            {
                if (_restoreCts != null) _restoreCts.Cancel();
                if (_restoreEvent != null) _restoreEvent.Dispose();
            }
            catch { }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_server != null)
                _server.Dispose();

            if (!_selfTest)
                StopBundledLhm();
        }

        public static void StopLhmProcesses(string expectedLhmExePath)
        {
            var targets = new List<Process>();
            foreach (Process p in Process.GetProcessesByName("LibreHardwareMonitor"))
            {
                try
                {
                    if (!string.IsNullOrEmpty(expectedLhmExePath))
                    {
                        string procPath = null;
                        try { procPath = p.MainModule != null ? p.MainModule.FileName : null; } catch { }
                        if (!string.IsNullOrEmpty(procPath) &&
                            !string.Equals(Path.GetFullPath(procPath), Path.GetFullPath(expectedLhmExePath), StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }
                    targets.Add(p);
                }
                catch { }
            }

            foreach (Process p in targets)
            {
                try
                {
                    if (p.HasExited) continue;

                    // Send WM_CLOSE to all thread windows so LHM runs CloseApplication() and cleans up its tray icon
                    foreach (ProcessThread thread in p.Threads)
                    {
                        EnumThreadWindows(thread.Id, (hWnd, lParam) =>
                        {
                            PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                            return true;
                        }, IntPtr.Zero);
                    }

                    if (!p.WaitForExit(2500))
                    {
                        p.Kill();
                        p.WaitForExit(2000);
                    }
                }
                catch
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                }
            }
        }

        private void StopBundledLhm()
        {
            try
            {
                StopLhmProcesses(_lhmExePath);
            }
            catch { }
        }
    }
}
