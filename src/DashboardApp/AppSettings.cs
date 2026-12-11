using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LhmDashboard.App
{
    public sealed class AppSettings
    {
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }
        public bool Maximized { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        public bool Fullscreen { get; set; }

        public AppSettings()
        {
            WindowWidth = 1360;
            WindowHeight = 860;
            Maximized = false;
            MinimizeToTrayOnClose = false;
            Fullscreen = false;
        }

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RigPulse");
                return Path.Combine(dir, "settings.json");
            }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                string txt = File.ReadAllText(SettingsPath, Encoding.UTF8);
                s.WindowWidth = ParseInt(txt, "windowWidth", s.WindowWidth, 640, 8000);
                s.WindowHeight = ParseInt(txt, "windowHeight", s.WindowHeight, 480, 8000);
                s.Maximized = ParseBool(txt, "maximized", s.Maximized);
                s.MinimizeToTrayOnClose = ParseBool(txt, "minimizeToTrayOnClose", s.MinimizeToTrayOnClose);
                s.Fullscreen = ParseBool(txt, "fullscreen", s.Fullscreen);
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                string path = SettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string json = "{\r\n" +
                    "  \"windowWidth\": " + WindowWidth + ",\r\n" +
                    "  \"windowHeight\": " + WindowHeight + ",\r\n" +
                    "  \"maximized\": " + (Maximized ? "true" : "false") + ",\r\n" +
                    "  \"minimizeToTrayOnClose\": " + (MinimizeToTrayOnClose ? "true" : "false") + ",\r\n" +
                    "  \"fullscreen\": " + (Fullscreen ? "true" : "false") + "\r\n" +
                    "}\r\n";
                File.WriteAllText(path, json, new UTF8Encoding(false));
            }
            catch { }
        }

        private static int ParseInt(string json, string key, int fallback, int min, int max)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\\d+)");
            int v;
            if (m.Success && int.TryParse(m.Groups[1].Value, out v) && v >= min && v <= max)
                return v;
            return fallback;
        }

        private static bool ParseBool(string json, string key, bool fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (m.Success)
                return string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
            return fallback;
        }
    }
}
