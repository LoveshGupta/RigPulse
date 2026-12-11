using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using LhmDashboard.Common;

namespace LhmDashboard.App
{
    internal static class Program
    {
        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }
        [STAThread]
        private static int Main(string[] args)
        {
            // Elevated config update mode used by "Configure Server IP & Port..."
            if (args.Length >= 3 && args[0] == "--apply-config")
            {
                string ip = args[1];
                int port;
                if (!int.TryParse(args[2], out port) || port < 1024 || port > 65535)
                    return 1;
                string installDir = args.Length >= 4 ? args[3] : AppDomain.CurrentDomain.BaseDirectory;
                ApplyServerConfigElevated(installDir, ip, port);
                return 0;
            }

            if (args.Length >= 1 && args[0] == "--stop-lhm")
            {
                string lhmExe = args.Length >= 2 ? args[1] : Path.Combine(ResolveInstallDir(), "LibreHardwareMonitor", "LibreHardwareMonitor.exe");
                MainForm.StopLhmProcesses(lhmExe);
                return 0;
            }

            string cliSrc = null;
            bool startMinimized = false;
            bool selfTest = false;
            foreach (string arg in args)
            {
                if (arg.StartsWith("--src=", StringComparison.OrdinalIgnoreCase))
                    cliSrc = arg.Substring(6);
                else if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    startMinimized = true;
                else if (string.Equals(arg, "--self-test", StringComparison.OrdinalIgnoreCase))
                    selfTest = true;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\RigPulseSingleInstanceMutex", out createdNew))
            {
                if (!createdNew && !selfTest)
                {
                    try
                    {
                        using (var ev = EventWaitHandle.OpenExisting("Local\\RigPulseShowEvent"))
                            ev.Set();
                    }
                    catch { }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string installDir = ResolveInstallDir();
                Application.Run(new MainForm(installDir, cliSrc, startMinimized, selfTest));
            }

            return 0;
        }

        private static string ResolveInstallDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            if (Directory.Exists(Path.Combine(baseDir, "Dashboard")))
                return baseDir;

            // Dev layout fallback
            string parent = Directory.GetParent(baseDir) != null ? Directory.GetParent(baseDir).FullName : baseDir;
            if (Directory.Exists(Path.Combine(parent, "Dashboard")))
                return parent;

            return baseDir;
        }

        public static void ApplyServerConfigElevated(string installDir, string ip, int port)
        {
            string lhmDir = Path.Combine(installDir, "LibreHardwareMonitor");
            string lhmExe = Path.Combine(lhmDir, "LibreHardwareMonitor.exe");
            MainForm.StopLhmProcesses(lhmExe);

            string configPath = Path.Combine(lhmDir, "LibreHardwareMonitor.config");
            LhmConfigHelper.WriteLhmConfig(configPath, ip, port, enableWebServer: true, startMinimized: true);
            LhmConfigHelper.WriteDashboardConfigFiles(installDir, ip, port);

            RunNetsh("http add urlacl url=http://" + (ip == "*" ? "+" : ip) + ":" + port + "/ user=Everyone");
            RunNetsh("advfirewall firewall delete rule name=\"RigPulse Web Server\"");
            RunNetsh("advfirewall firewall add rule name=\"RigPulse Web Server\" dir=in action=allow protocol=TCP localport=" + port);

            if (File.Exists(lhmExe))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = lhmExe,
                    WorkingDirectory = lhmDir,
                    UseShellExecute = true
                });
            }
        }

        private static void RunNetsh(string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = args,
                    CreateNoWindow = true,
                    UseShellExecute = false
                }))
                {
                    if (p != null) p.WaitForExit(5000);
                }
            }
            catch { }
        }
    }
}
