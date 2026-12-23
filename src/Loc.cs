using System;
using System.Globalization;

namespace TempTray
{
    public static class Loc
    {
        private static string _mode = "auto";
        private static bool _isRu = DetectSystemRussian();

        public static bool IsRu { get { return _isRu; } }
        public static string Mode { get { return _mode; } }

        public static void SetLanguage(string mode)
        {
            string m = (mode ?? "auto").ToLowerInvariant();
            if (m != "ru" && m != "en") m = "auto";
            _mode = m;
            if (m == "ru") _isRu = true;
            else if (m == "en") _isRu = false;
            else _isRu = DetectSystemRussian();
        }

        private static bool DetectSystemRussian()
        {
            try
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return string.Equals(iso, "ru", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static string T(string ru, string en)
        {
            return _isRu ? ru : en;
        }
    }
}
