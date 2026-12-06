using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Snaptap
{
    internal sealed class Config
    {
        public bool Enabled = true;
        public SocdMode Mode = SocdMode.LastInput;
        public List<KeyValuePair<int, int>> Pairs = DefaultPairs();
        public string Hotkey = "Ctrl+Alt+S";
        public bool StartMinimized = false;
        public bool MinimizeToTray = true;
        public bool Beep = true;

        public static List<KeyValuePair<int, int>> DefaultPairs()
        {
            return new List<KeyValuePair<int, int>>
            {
                new KeyValuePair<int, int>((int)Keys.A, (int)Keys.D),
                new KeyValuePair<int, int>((int)Keys.W, (int)Keys.S)
            };
        }

        public static string FilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Snaptap.ini"); }
        }

        public static Config Load()
        {
            var c = new Config();
            if (!File.Exists(FilePath)) return c;
            try
            {
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "enabled": c.Enabled = ParseBool(val, c.Enabled); break;
                        case "startminimized": c.StartMinimized = ParseBool(val, c.StartMinimized); break;
                        case "minimizetotray": c.MinimizeToTray = ParseBool(val, c.MinimizeToTray); break;
                        case "beep": c.Beep = ParseBool(val, c.Beep); break;
                        case "hotkey": c.Hotkey = val; break;
                        case "mode":
                            SocdMode m;
                            if (Enum.TryParse(val, true, out m)) c.Mode = m;
                            break;
                        case "pairs":
                            var pairs = ParsePairs(val);
                            if (pairs != null) c.Pairs = pairs;
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // Corrupt file: fall back to defaults for whatever didn't parse.
            }
            return c;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; Snaptap settings. Pairs use key names, e.g. A:D, W:S, Left:Right");
            sb.AppendLine("; Mode = LastInput | Neutral | FirstInput");
            sb.AppendLine("Enabled=" + (Enabled ? "1" : "0"));
            sb.AppendLine("Mode=" + Mode);
            var parts = new List<string>();
            foreach (var p in Pairs) parts.Add(((Keys)p.Key) + ":" + ((Keys)p.Value));
            sb.AppendLine("Pairs=" + string.Join(", ", parts.ToArray()));
            sb.AppendLine("Hotkey=" + Hotkey);
            sb.AppendLine("StartMinimized=" + (StartMinimized ? "1" : "0"));
            sb.AppendLine("MinimizeToTray=" + (MinimizeToTray ? "1" : "0"));
            sb.AppendLine("Beep=" + (Beep ? "1" : "0"));
            try { File.WriteAllText(FilePath, sb.ToString()); }
            catch (Exception) { /* read-only folder: settings just won't persist */ }
        }

        private static bool ParseBool(string v, bool fallback)
        {
            v = v.ToLowerInvariant();
            if (v == "1" || v == "true" || v == "yes" || v == "on") return true;
            if (v == "0" || v == "false" || v == "no" || v == "off") return false;
            return fallback;
        }

        private static List<KeyValuePair<int, int>> ParsePairs(string val)
        {
            var list = new List<KeyValuePair<int, int>>();
            foreach (string chunk in val.Split(','))
            {
                string[] kv = chunk.Split(':');
                if (kv.Length != 2) continue;
                int a, b;
                if (TryParseKey(kv[0], out a) && TryParseKey(kv[1], out b) && a != b)
                    list.Add(new KeyValuePair<int, int>(a, b));
            }
            return list;
        }

        public static bool TryParseKey(string s, out int vk)
        {
            s = s.Trim();
            vk = 0;
            if (s.Length == 0) return false;
            if (s.Length == 1 && char.IsDigit(s[0])) s = "D" + s;
            int n;
            if (int.TryParse(s, out n) && n > 0 && n < 256) { vk = n; return true; }
            Keys k;
            if (Enum.TryParse(s, true, out k))
            {
                int code = (int)(k & Keys.KeyCode);
                if (code > 0 && code < 256) { vk = code; return true; }
            }
            return false;
        }

        /// <summary>Parse "Ctrl+Alt+S" into RegisterHotKey modifiers + vk.</summary>
        public static bool TryParseHotkey(string s, out uint mods, out int vk)
        {
            mods = 0;
            vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (string rawPart in s.Split('+'))
            {
                string part = rawPart.Trim().ToLowerInvariant();
                if (part == "ctrl" || part == "control") mods |= Native.MOD_CONTROL;
                else if (part == "alt") mods |= Native.MOD_ALT;
                else if (part == "shift") mods |= Native.MOD_SHIFT;
                else if (part == "win") mods |= Native.MOD_WIN;
                else if (!TryParseKey(rawPart, out vk)) return false;
            }
            return vk != 0;
        }

        public static string KeyName(int vk)
        {
            var k = (Keys)vk;
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (vk - (int)Keys.D0))).ToString();
            switch (k)
            {
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Space: return "Space";
                case Keys.LShiftKey: return "LShift";
                case Keys.LControlKey: return "LCtrl";
            }
            return k.ToString();
        }
    }
}
