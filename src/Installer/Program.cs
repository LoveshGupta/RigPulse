using System;
using System.IO;
using System.Windows.Forms;
using LhmDashboard.Common;

namespace LhmDashboard.Setup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false;
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "RigPulse");
            string ip = null;
            int port = 0;
            bool autoStart = false;
            bool noLaunch = false;
            bool noFirewall = false;

            foreach (string arg in args)
            {
                if (string.Equals(arg, "/S", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
                    silent = true;
                else if (arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                    dir = arg.Substring(6).Trim('"');
                else if (arg.StartsWith("--ip=", StringComparison.OrdinalIgnoreCase))
                    ip = arg.Substring(5).Trim();
                else if (arg.StartsWith("--port=", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(arg.Substring(7).Trim(), out port);
                else if (string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase))
                    autoStart = true;
                else if (string.Equals(arg, "--no-launch", StringComparison.OrdinalIgnoreCase))
                    noLaunch = true;
                else if (string.Equals(arg, "--no-firewall", StringComparison.OrdinalIgnoreCase))
                    noFirewall = true;
            }

            if (silent)
            {
                string chosenIp = string.IsNullOrWhiteSpace(ip) ? LhmConfigHelper.GetPreferredLocalIpv4() : ip;
                int chosenPort = port >= 1024 && port <= 65535 ? port : LhmConfigHelper.FindFreePort(chosenIp, 8085);

                var opts = new InstallOptions
                {
                    InstallDir = dir,
                    ListenerIp = chosenIp,
                    ListenerPort = chosenPort,
                    ConfigureAndStartWebServer = true,
                    AddFirewallRule = !noFirewall,
                    CreateShortcuts = true,
                    RegisterAutoStart = autoStart,
                    LaunchAfterInstall = !noLaunch
                };
                InstallerEngine.Install(opts, (pct, msg) => Console.WriteLine("[{0}%] {1}", pct, msg));
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
            return 0;
        }
    }
}
