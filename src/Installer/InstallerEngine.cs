using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Threading;
using LhmDashboard.Common;
using Microsoft.Win32;

namespace LhmDashboard.Setup
{
    public sealed class InstallOptions
    {
        public string InstallDir { get; set; }
        public string ListenerIp { get; set; }
        public int ListenerPort { get; set; }
        public bool ConfigureAndStartWebServer { get; set; }
        public bool AddFirewallRule { get; set; }
        public bool CreateShortcuts { get; set; }
        public bool RegisterAutoStart { get; set; }
        public bool LaunchAfterInstall { get; set; }
    }

    public static class InstallerEngine
    {
        private const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RigPulse";

        public static void Install(InstallOptions opts, Action<int, string> progress)
        {
            Action<int, string> report = (pct, msg) =>
            {
                if (progress != null) progress(pct, msg);
            };

            report(5, "Stopping existing RigPulse or LibreHardwareMonitor processes...");
            StopProcess("RigPulse");
            StopProcess("LhmDashboard");
            StopProcess("LibreHardwareMonitor");
            Thread.Sleep(500);

            report(15, "Creating installation directory: " + opts.InstallDir);
            Directory.CreateDirectory(opts.InstallDir);

            report(25, "Extracting LibreHardwareMonitor and RigPulse files...");
            ExtractEmbeddedPayload(opts.InstallDir);

            string lhmDir = Path.Combine(opts.InstallDir, "LibreHardwareMonitor");
            string lhmExe = Path.Combine(lhmDir, "LibreHardwareMonitor.exe");
            string lhmConfig = Path.Combine(lhmDir, "LibreHardwareMonitor.config");
            string dashboardExe = Path.Combine(opts.InstallDir, "RigPulse.exe");
            string uninstallExe = Path.Combine(opts.InstallDir, "Uninstall.exe");

            if (opts.ConfigureAndStartWebServer)
            {
                report(50, string.Format("Configuring LibreHardwareMonitor Remote Web Server on {0}:{1}...", opts.ListenerIp, opts.ListenerPort));
                LhmConfigHelper.WriteLhmConfig(lhmConfig, opts.ListenerIp, opts.ListenerPort, enableWebServer: true, startMinimized: true);
                LhmConfigHelper.WriteDashboardConfigFiles(opts.InstallDir, opts.ListenerIp, opts.ListenerPort);

                string urlAclHost = (opts.ListenerIp == "*" || opts.ListenerIp == "0.0.0.0" || opts.ListenerIp == "?") ? "+" : opts.ListenerIp;
                RunHidden("netsh.exe", string.Format("http add urlacl url=http://{0}:{1}/ user=Everyone", urlAclHost, opts.ListenerPort));
            }
            else
            {
                LhmConfigHelper.WriteDashboardConfigFiles(opts.InstallDir, opts.ListenerIp, opts.ListenerPort);
            }

            if (opts.AddFirewallRule)
            {
                report(62, "Adding Windows Firewall inbound rule for TCP port " + opts.ListenerPort + "...");
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"LibreHardwareMonitor Web Server\"");
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"RigPulse Web Server\"");
                RunHidden("netsh.exe", "advfirewall firewall add rule name=\"RigPulse Web Server\" dir=in action=allow protocol=TCP localport=" + opts.ListenerPort);
            }

            if (opts.CreateShortcuts)
            {
                report(72, "Creating Start Menu and Desktop shortcuts...");
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                    "RigPulse");
                Directory.CreateDirectory(startMenuDir);

                CreateShortcut(
                    Path.Combine(startMenuDir, "RigPulse.lnk"),
                    dashboardExe,
                    opts.InstallDir,
                    "Open RigPulse Hardware Dashboard",
                    dashboardExe);
                CreateShortcut(
                    Path.Combine(startMenuDir, "LibreHardwareMonitor.lnk"),
                    lhmExe,
                    lhmDir,
                    "Open LibreHardwareMonitor",
                    lhmExe);
                CreateShortcut(
                    Path.Combine(startMenuDir, "Uninstall RigPulse.lnk"),
                    uninstallExe,
                    opts.InstallDir,
                    "Uninstall RigPulse",
                    uninstallExe);

                string desktopLink = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    "RigPulse.lnk");
                CreateShortcut(
                    desktopLink,
                    dashboardExe,
                    opts.InstallDir,
                    "RigPulse Hardware Dashboard",
                    dashboardExe);
            }

            if (opts.RegisterAutoStart)
            {
                report(80, "Registering sign-in auto-start scheduled tasks...");
                RunHidden("schtasks.exe", string.Format(
                    "/Create /F /TN \"RigPulse LHM\" /TR \"\\\"{0}\\\"\" /SC ONLOGON /RL HIGHEST",
                    lhmExe));
                RunHidden("schtasks.exe", string.Format(
                    "/Create /F /TN \"RigPulse UI\" /TR \"\\\"{0}\\\"\" /SC ONLOGON /RL HIGHEST",
                    dashboardExe));
            }

            report(85, "Registering application in Windows Installed Apps...");
            RegisterUninstallEntry(opts.InstallDir, uninstallExe, dashboardExe);

            if (opts.ConfigureAndStartWebServer && opts.LaunchAfterInstall)
            {
                report(90, "Starting LibreHardwareMonitor Remote Web Server...");
                if (File.Exists(lhmExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = lhmExe,
                        WorkingDirectory = lhmDir,
                        UseShellExecute = true
                    });
                }

                var endpointCfg = new LhmEndpointConfig
                {
                    ListenerIp = opts.ListenerIp,
                    ListenerPort = opts.ListenerPort,
                    RunWebServer = true
                };
                string probeUrl = endpointCfg.ClientBaseUrl + "/data.json";
                report(94, "Waiting for web server at " + probeUrl + "...");
                bool ready = WaitForEndpoint(probeUrl, 12000);
                report(97, ready
                    ? "Remote web server is live at " + endpointCfg.ClientBaseUrl
                    : "Starting Hardware Dashboard (LHM web server is still initializing)...");

                if (File.Exists(dashboardExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = dashboardExe,
                        WorkingDirectory = opts.InstallDir,
                        UseShellExecute = true
                    });
                }
            }
            else if (opts.LaunchAfterInstall && File.Exists(dashboardExe))
            {
                report(96, "Launching Hardware Dashboard...");
                Process.Start(new ProcessStartInfo
                {
                    FileName = dashboardExe,
                    WorkingDirectory = opts.InstallDir,
                    UseShellExecute = true
                });
            }

            report(100, "Installation completed successfully.");
        }

        private static void ExtractEmbeddedPayload(string destDir)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream("payload.zip"))
            {
                if (resStream == null)
                    throw new InvalidOperationException("Embedded payload.zip resource was not found.");

                using (var archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    string fullDestRoot = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        if (string.IsNullOrEmpty(rel)) continue;

                        string outPath = Path.GetFullPath(Path.Combine(destDir, rel));
                        if (!outPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Unsafe zip entry path: " + entry.FullName);

                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                            entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                        {
                            Directory.CreateDirectory(outPath);
                            continue;
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                        entry.ExtractToFile(outPath, overwrite: true);
                    }
                }
            }
        }

        private static bool WaitForEndpoint(string url, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "GET";
                    req.Timeout = 800;
                    req.ReadWriteTimeout = 800;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        if ((int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300)
                            return true;
                    }
                }
                catch { }
                Thread.Sleep(400);
            }
            return false;
        }

        private static void StopProcess(string processName)
        {
            foreach (Process p in Process.GetProcessesByName(processName))
            {
                try
                {
                    if (!p.CloseMainWindow())
                        p.Kill();
                    p.WaitForExit(3000);
                    if (!p.HasExited)
                        p.Kill();
                }
                catch { }
            }
        }

        private static void RunHidden(string exe, string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    CreateNoWindow = true,
                    UseShellExecute = false
                }))
                {
                    if (p != null) p.WaitForExit(8000);
                }
            }
            catch { }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description, string iconPath)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                if (!string.IsNullOrEmpty(iconPath))
                    scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { }
        }

        private static void RegisterUninstallEntry(string installDir, string uninstallExe, string iconExe)
        {
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegPath))
            {
                if (key == null) return;
                key.SetValue("DisplayName", "RigPulse (with LibreHardwareMonitor)");
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("Publisher", "RigPulse Contributors");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", iconExe + ",0");
                key.SetValue("UninstallString", "\"" + uninstallExe + "\"");
                key.SetValue("QuietUninstallString", "\"" + uninstallExe + "\" /S");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }
    }
}
