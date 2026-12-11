using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LhmDashboard.Uninstall
{
    internal static class Program
    {
        private const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RigPulse";
        private const string LegacyUninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LibreHardwareMonitorDashboard";

        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false;
            foreach (string a in args)
            {
                if (string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase))
                    silent = true;
            }

            if (!silent)
            {
                DialogResult res = MessageBox.Show(
                    "Uninstall RigPulse and bundled LibreHardwareMonitor?",
                    "Uninstall RigPulse",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                    return 0;
            }

            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

            KillProcesses("RigPulse");
            KillProcesses("LhmDashboard");
            KillProcesses("LibreHardwareMonitor");
            Thread.Sleep(500);

            CleanupUrlAcl(Path.Combine(installDir, "dashboard-config.json"));

            RunHidden("schtasks.exe", "/Delete /TN \"RigPulse LHM\" /F");
            RunHidden("schtasks.exe", "/Delete /TN \"RigPulse UI\" /F");
            RunHidden("schtasks.exe", "/Delete /TN \"LibreHardwareMonitor Dashboard LHM\" /F");
            RunHidden("schtasks.exe", "/Delete /TN \"LibreHardwareMonitor Dashboard UI\" /F");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"RigPulse Web Server\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"LibreHardwareMonitor Web Server\"");

            DeleteFileSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "RigPulse.lnk"));
            DeleteFileSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Hardware Dashboard.lnk"));
            DeleteDirSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "RigPulse"));
            DeleteDirSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "LibreHardwareMonitor Dashboard"));

            try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree(LegacyUninstallRegPath, false); } catch { }

            try
            {
                foreach (string sub in Directory.GetDirectories(installDir))
                    DeleteDirSafe(sub);
                foreach (string file in Directory.GetFiles(installDir))
                {
                    if (!string.Equals(Path.GetFileName(file), "Uninstall.exe", StringComparison.OrdinalIgnoreCase))
                        DeleteFileSafe(file);
                }
            }
            catch { }

            try
            {
                string cmdArgs = "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + installDir + "\"";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmdArgs,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }

            if (!silent)
            {
                MessageBox.Show(
                    "RigPulse has been uninstalled.",
                    "Uninstall Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            return 0;
        }

        private static void CleanupUrlAcl(string configJsonPath)
        {
            try
            {
                if (!File.Exists(configJsonPath)) return;
                string txt = File.ReadAllText(configJsonPath);
                Match ipM = Regex.Match(txt, "\"listenerIp\"\\s*:\\s*\"([^\"]+)\"");
                Match portM = Regex.Match(txt, "\"listenerPort\"\\s*:\\s*(\\d+)");
                if (ipM.Success && portM.Success)
                {
                    string ip = ipM.Groups[1].Value;
                    string host = (ip == "*" || ip == "0.0.0.0" || ip == "?") ? "+" : ip;
                    RunHidden("netsh.exe", string.Format("http delete urlacl url=http://{0}:{1}/", host, portM.Groups[1].Value));
                }
            }
            catch { }
        }

        private static void DeleteFileSafe(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void DeleteDirSafe(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        private static void KillProcesses(string name)
        {
            foreach (Process p in Process.GetProcessesByName(name))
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
                    if (p != null) p.WaitForExit(5000);
                }
            }
            catch { }
        }
    }
}
