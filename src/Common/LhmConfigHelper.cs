using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Xml;

namespace LhmDashboard.Common
{
    public sealed class LhmEndpointConfig
    {
        public string ListenerIp { get; set; }
        public int ListenerPort { get; set; }
        public bool RunWebServer { get; set; }

        public string ClientBaseUrl
        {
            get
            {
                string ip = string.IsNullOrWhiteSpace(ListenerIp) ? "127.0.0.1" : ListenerIp.Trim();
                if (ip == "*" || ip == "+" || ip == "0.0.0.0" || ip == "?")
                    ip = LhmConfigHelper.GetPreferredLocalIpv4();
                return string.Format("http://{0}:{1}", ip, ListenerPort > 0 ? ListenerPort : 8085);
            }
        }
    }

    public static class LhmConfigHelper
    {
        public static List<string> GetAvailableIpv4Addresses()
        {
            var result = new List<string>();
            var prioritized = new List<Tuple<int, string>>();

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up)
                        continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    bool isVirtual = desc.Contains("virtual") || desc.Contains("vmware") ||
                                     desc.Contains("vbox") || desc.Contains("hyper-v") ||
                                     desc.Contains("vethernet") || desc.Contains("wsl") ||
                                     desc.Contains("bluetooth") || desc.Contains("tailscale") ||
                                     desc.Contains("zerotier") || desc.Contains("wireguard");

                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses.Any(g =>
                        g.Address != null &&
                        g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(g.Address) &&
                        !g.Address.Equals(IPAddress.Any));

                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                            continue;
                        if (IPAddress.IsLoopback(ua.Address))
                            continue;

                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal))
                            continue;

                        int score = 0;
                        if (hasGateway) score += 100;
                        if (!isVirtual) score += 50;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 20;
                        else if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 15;

                        prioritized.Add(Tuple.Create(score, ip));
                    }
                }
            }
            catch
            {
                // Fallback to DNS host lookup below
            }

            foreach (var item in prioritized.OrderByDescending(t => t.Item1))
            {
                if (!result.Contains(item.Item2))
                    result.Add(item.Item2);
            }

            try
            {
                foreach (IPAddress addr in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(addr))
                    {
                        string ip = addr.ToString();
                        if (!ip.StartsWith("169.254.", StringComparison.Ordinal) && !result.Contains(ip))
                            result.Add(ip);
                    }
                }
            }
            catch { }

            if (!result.Contains("127.0.0.1"))
                result.Add("127.0.0.1");

            return result;
        }

        public static string GetPreferredLocalIpv4()
        {
            var list = GetAvailableIpv4Addresses();
            return list.Count > 0 ? list[0] : "127.0.0.1";
        }

        public static bool IsPortFree(string ipString, int port)
        {
            if (port < 1024 || port > 65535)
                return false;

            try
            {
                IPEndPoint[] activeListeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
                foreach (IPEndPoint ep in activeListeners)
                {
                    if (ep.Port == port)
                        return false;
                }
            }
            catch { }

            if (!TryBindPort(IPAddress.Any, port))
                return false;

            IPAddress parsed;
            if (!string.IsNullOrWhiteSpace(ipString) &&
                ipString != "*" && ipString != "+" && ipString != "?" &&
                IPAddress.TryParse(ipString, out parsed) &&
                !parsed.Equals(IPAddress.Any))
            {
                if (!TryBindPort(parsed, port))
                    return false;
            }

            return true;
        }

        private static bool TryBindPort(IPAddress addr, int port)
        {
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(addr, port);
                listener.ExclusiveAddressUse = true;
                listener.Start();
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (listener != null)
                {
                    try { listener.Stop(); } catch { }
                }
            }
        }

        public static int FindFreePort(string ipString, int preferredStartPort = 8085)
        {
            for (int port = preferredStartPort; port <= 65000; port++)
            {
                if (IsPortFree(ipString, port))
                    return port;
            }

            // Ephemeral fallback
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int assigned = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return assigned;
        }

        public static LhmEndpointConfig ReadLhmConfig(string configPath)
        {
            var cfg = new LhmEndpointConfig
            {
                ListenerIp = "127.0.0.1",
                ListenerPort = 8085,
                RunWebServer = false
            };

            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return cfg;

            try
            {
                var doc = new XmlDocument();
                doc.Load(configPath);
                XmlNodeList adds = doc.SelectNodes("/configuration/appSettings/add");
                if (adds != null)
                {
                    foreach (XmlNode node in adds)
                    {
                        if (node.Attributes == null) continue;
                        XmlAttribute kAttr = node.Attributes["key"];
                        XmlAttribute vAttr = node.Attributes["value"];
                        if (kAttr == null || vAttr == null) continue;

                        if (kAttr.Value == "listenerIp")
                            cfg.ListenerIp = vAttr.Value;
                        else if (kAttr.Value == "listenerPort")
                        {
                            int port;
                            if (int.TryParse(vAttr.Value, out port) && port > 0)
                                cfg.ListenerPort = port;
                        }
                        else if (kAttr.Value == "runWebServerMenuItem")
                            cfg.RunWebServer = string.Equals(vAttr.Value, "true", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { }

            return cfg;
        }

        public static void WriteLhmConfig(string configPath, string listenerIp, int listenerPort, bool enableWebServer = true, bool startMinimized = true)
        {
            var settings = new Dictionary<string, string>(StringComparer.Ordinal);

            if (File.Exists(configPath))
            {
                try
                {
                    var existing = new XmlDocument();
                    existing.Load(configPath);
                    XmlNodeList adds = existing.SelectNodes("/configuration/appSettings/add");
                    if (adds != null)
                    {
                        foreach (XmlNode node in adds)
                        {
                            if (node.Attributes == null) continue;
                            XmlAttribute k = node.Attributes["key"];
                            XmlAttribute v = node.Attributes["value"];
                            if (k != null && v != null && !string.IsNullOrEmpty(k.Value))
                                settings[k.Value] = v.Value;
                        }
                    }
                }
                catch { }
            }

            settings["runWebServerMenuItem"] = enableWebServer ? "true" : "false";
            settings["listenerIp"] = listenerIp;
            settings["listenerPort"] = listenerPort.ToString();
            if (startMinimized)
            {
                settings["startMinMenuItem"] = "true";
                settings["minTrayMenuItem"] = "true";
                settings["minCloseMenuItem"] = "true";
            }

            var doc = new XmlDocument();
            doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
            XmlElement root = doc.CreateElement("configuration");
            doc.AppendChild(root);
            XmlElement appSettings = doc.CreateElement("appSettings");
            root.AppendChild(appSettings);

            foreach (var kvp in settings)
            {
                XmlElement add = doc.CreateElement("add");
                add.SetAttribute("key", kvp.Key);
                add.SetAttribute("value", kvp.Value);
                appSettings.AppendChild(add);
            }

            string dir = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmp = configPath + ".tmp";
            using (var writer = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                doc.Save(writer);
            }
            if (File.Exists(configPath))
                File.Delete(configPath);
            File.Move(tmp, configPath);
        }

        public static void WriteDashboardConfigFiles(string installDir, string listenerIp, int listenerPort)
        {
            var tmpCfg = new LhmEndpointConfig
            {
                ListenerIp = listenerIp,
                ListenerPort = listenerPort,
                RunWebServer = true
            };
            string baseUrl = tmpCfg.ClientBaseUrl;

            string dashboardDir = Path.Combine(installDir, "Dashboard");
            Directory.CreateDirectory(dashboardDir);

            string configJsPath = Path.Combine(dashboardDir, "config.js");
            File.WriteAllText(
                configJsPath,
                "window.LHM_DEFAULT_SRC = \"" + EscapeJs(baseUrl) + "\";\r\n",
                new UTF8Encoding(false));

            string jsonPath = Path.Combine(installDir, "dashboard-config.json");
            string json = "{\r\n" +
                "  \"listenerIp\": \"" + EscapeJs(listenerIp) + "\",\r\n" +
                "  \"listenerPort\": " + listenerPort + ",\r\n" +
                "  \"endpointUrl\": \"" + EscapeJs(baseUrl) + "\"\r\n" +
                "}\r\n";
            File.WriteAllText(jsonPath, json, new UTF8Encoding(false));
        }

        public static bool IsAutoStartEnabled()
        {
            return RunSchtasks("/Query /TN \"RigPulse UI\"") == 0;
        }

        public static bool SetAutoStartEnabled(bool enable, string lhmExePath, string rigPulseExePath)
        {
            if (enable)
            {
                if (!string.IsNullOrEmpty(lhmExePath) && File.Exists(lhmExePath))
                {
                    RunSchtasks(string.Format(
                        "/Create /F /TN \"RigPulse LHM\" /TR \"\\\"{0}\\\"\" /SC ONLOGON /RL HIGHEST",
                        lhmExePath));
                }
                int uiRc = RunSchtasks(string.Format(
                    "/Create /F /TN \"RigPulse UI\" /TR \"\\\"{0}\\\"\" /SC ONLOGON /RL HIGHEST",
                    rigPulseExePath));
                return uiRc == 0;
            }

            RunSchtasks("/Delete /TN \"RigPulse LHM\" /F");
            RunSchtasks("/Delete /TN \"RigPulse UI\" /F");
            RunSchtasks("/Delete /TN \"LibreHardwareMonitor Dashboard LHM\" /F");
            RunSchtasks("/Delete /TN \"LibreHardwareMonitor Dashboard UI\" /F");
            return !IsAutoStartEnabled();
        }

        private static int RunSchtasks(string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = args,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = false
                }))
                {
                    if (p == null) return -1;
                    p.WaitForExit(8000);
                    return p.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
        }

        private static string EscapeJs(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
