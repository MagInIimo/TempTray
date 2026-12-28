using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace TempTray
{
    public enum WidgetLayoutMode
    {
        Stacked = 0,
        Horizontal = 1,
        Compact = 2
    }

    public sealed class AppConfig
    {
        public string Layout { get; set; }
        public int IntervalMs { get; set; }
        public int GapPx { get; set; }
        public bool HideInFullscreen { get; set; }
        public bool ShowLabels { get; set; }
        public bool ShowDegreeSymbol { get; set; }
        public int WarmTemp { get; set; }
        public int HotTemp { get; set; }
        public int CriticalTemp { get; set; }
        public bool UseSubtleBackground { get; set; }
        public string PillStyle { get; set; }
        public string PillCustomColor { get; set; }
        public int PillCustomOpacity { get; set; }
        public bool PillShowBorder { get; set; }
        public int HistorySize { get; set; }
        public string Language { get; set; }

        public AppConfig()
        {
            Layout = "stacked";
            IntervalMs = 2000;
            GapPx = 4;
            HideInFullscreen = true;
            ShowLabels = true;
            ShowDegreeSymbol = true;
            WarmTemp = 70;
            HotTemp = 82;
            CriticalTemp = 90;
            UseSubtleBackground = true;
            PillStyle = "subtle";
            PillCustomColor = "#181A20";
            PillCustomOpacity = 70;
            PillShowBorder = true;
            HistorySize = 60;
            Language = "auto";
        }

        public string GetEffectivePillStyle()
        {
            string s = (PillStyle ?? "").ToLowerInvariant();
            if (s == "transparent" || s == "subtle" || s == "dark" || s == "light" || s == "custom")
                return s;
            return UseSubtleBackground ? "subtle" : "transparent";
        }

        public static bool TryParseHexRgb(string hex, out System.Windows.Media.Color color)
        {
            color = System.Windows.Media.Color.FromRgb(0x18, 0x1A, 0x20);
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            byte r, g, b;
            if (!byte.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out r)) return false;
            if (!byte.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out g)) return false;
            if (!byte.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b)) return false;
            color = System.Windows.Media.Color.FromRgb(r, g, b);
            return true;
        }

        public WidgetLayoutMode GetLayoutMode()
        {
            string l = (Layout ?? "stacked").ToLowerInvariant();
            if (l == "horizontal") return WidgetLayoutMode.Horizontal;
            if (l == "compact") return WidgetLayoutMode.Compact;
            return WidgetLayoutMode.Stacked;
        }

        public void SetLayoutMode(WidgetLayoutMode mode)
        {
            if (mode == WidgetLayoutMode.Horizontal) Layout = "horizontal";
            else if (mode == WidgetLayoutMode.Compact) Layout = "compact";
            else Layout = "stacked";
        }

        public static string GetConfigPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TempTray");
            return Path.Combine(dir, "config.json");
        }

        public static AppConfig Load()
        {
            AppConfig cfg = new AppConfig();
            try
            {
                string path = GetConfigPath();
                if (!File.Exists(path)) return cfg;
                string json = File.ReadAllText(path);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return cfg;

                if (dict.ContainsKey("Layout") && dict["Layout"] != null)
                    cfg.Layout = Convert.ToString(dict["Layout"]);
                if (dict.ContainsKey("IntervalMs") && dict["IntervalMs"] != null)
                {
                    int iv = Convert.ToInt32(dict["IntervalMs"]);
                    if (iv < 500) iv = 500;
                    if (iv > 10000) iv = 10000;
                    cfg.IntervalMs = iv;
                }
                if (dict.ContainsKey("GapPx") && dict["GapPx"] != null)
                {
                    int gap = Convert.ToInt32(dict["GapPx"]);
                    if (gap < -40) gap = -40;
                    if (gap > 400) gap = 400;
                    cfg.GapPx = gap;
                }
                if (dict.ContainsKey("HideInFullscreen") && dict["HideInFullscreen"] != null)
                    cfg.HideInFullscreen = Convert.ToBoolean(dict["HideInFullscreen"]);
                if (dict.ContainsKey("ShowLabels") && dict["ShowLabels"] != null)
                    cfg.ShowLabels = Convert.ToBoolean(dict["ShowLabels"]);
                if (dict.ContainsKey("ShowDegreeSymbol") && dict["ShowDegreeSymbol"] != null)
                    cfg.ShowDegreeSymbol = Convert.ToBoolean(dict["ShowDegreeSymbol"]);
                if (dict.ContainsKey("WarmTemp") && dict["WarmTemp"] != null)
                    cfg.WarmTemp = Convert.ToInt32(dict["WarmTemp"]);
                if (dict.ContainsKey("HotTemp") && dict["HotTemp"] != null)
                    cfg.HotTemp = Convert.ToInt32(dict["HotTemp"]);
                if (dict.ContainsKey("CriticalTemp") && dict["CriticalTemp"] != null)
                    cfg.CriticalTemp = Convert.ToInt32(dict["CriticalTemp"]);
                if (dict.ContainsKey("UseSubtleBackground") && dict["UseSubtleBackground"] != null)
                    cfg.UseSubtleBackground = Convert.ToBoolean(dict["UseSubtleBackground"]);
                if (dict.ContainsKey("PillStyle") && dict["PillStyle"] != null)
                    cfg.PillStyle = Convert.ToString(dict["PillStyle"]);
                else
                    cfg.PillStyle = cfg.UseSubtleBackground ? "subtle" : "transparent";
                if (dict.ContainsKey("PillCustomColor") && dict["PillCustomColor"] != null)
                    cfg.PillCustomColor = Convert.ToString(dict["PillCustomColor"]);
                if (dict.ContainsKey("PillCustomOpacity") && dict["PillCustomOpacity"] != null)
                {
                    int op = Convert.ToInt32(dict["PillCustomOpacity"]);
                    if (op < 0) op = 0;
                    if (op > 100) op = 100;
                    cfg.PillCustomOpacity = op;
                }
                if (dict.ContainsKey("PillShowBorder") && dict["PillShowBorder"] != null)
                    cfg.PillShowBorder = Convert.ToBoolean(dict["PillShowBorder"]);
                if (dict.ContainsKey("HistorySize") && dict["HistorySize"] != null)
                {
                    int hs = Convert.ToInt32(dict["HistorySize"]);
                    if (hs < 20) hs = 20;
                    if (hs > 180) hs = 180;
                    cfg.HistorySize = hs;
                }
                if (dict.ContainsKey("Language") && dict["Language"] != null)
                    cfg.Language = Loc.NormalizeMode(Convert.ToString(dict["Language"]));
            }
            catch
            {
            }
            return cfg;
        }

        public void Save()
        {
            try
            {
                string path = GetConfigPath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = new Dictionary<string, object>();
                dict["Layout"] = Layout;
                dict["IntervalMs"] = IntervalMs;
                dict["GapPx"] = GapPx;
                dict["HideInFullscreen"] = HideInFullscreen;
                dict["ShowLabels"] = ShowLabels;
                dict["ShowDegreeSymbol"] = ShowDegreeSymbol;
                dict["WarmTemp"] = WarmTemp;
                dict["HotTemp"] = HotTemp;
                dict["CriticalTemp"] = CriticalTemp;
                dict["UseSubtleBackground"] = UseSubtleBackground;
                dict["PillStyle"] = GetEffectivePillStyle();
                dict["PillCustomColor"] = PillCustomColor ?? "#181A20";
                dict["PillCustomOpacity"] = PillCustomOpacity;
                dict["PillShowBorder"] = PillShowBorder;
                dict["HistorySize"] = HistorySize;
                dict["Language"] = Language;

                string raw = ser.Serialize(dict);
                File.WriteAllText(path, PrettyPrintJson(raw));
            }
            catch
            {
            }
        }

        private static string PrettyPrintJson(string json)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool inQuotes = false;
            bool escaped = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && inQuotes)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }
                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }
                if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    indent++;
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == '}' || ch == ']')
                {
                    sb.AppendLine();
                    indent = Math.Max(0, indent - 1);
                    sb.Append(new string(' ', indent * 2));
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }
}
