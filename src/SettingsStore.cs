using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace HuoyingJishiqi {
    internal sealed class UserSettings {
        public int PresetId = 1;
        public float ScaleFactor = 1.0f;
        public float GlassOpacity = 0.85f;
        public bool ClickThrough = false;
        public int DockOffsetX = 0;
        public int DockOffsetY = 8;
        public bool FreePosition = false;
        public int FreeX = 800;
        public int FreeY = 60;
        public bool UseCustomRegion = false;
        public int CustomX, CustomY, CustomW, CustomH;
        public byte[] NickPatch;
    }

    internal static class SettingsStore {
        public static string GetPath() {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "huoyingjishiqi");
            return Path.Combine(dir, "settings.ini");
        }

        private static string GetLegacyPath() {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HuoyingLiquidTimer");
            return Path.Combine(dir, "settings.ini");
        }

        public static UserSettings Load() {
            UserSettings s = new UserSettings();
            try {
                string path = GetPath();
                if (!File.Exists(path)) {
                    string legacy = GetLegacyPath();
                    if (!File.Exists(legacy)) return s;
                    path = legacy;
                }
                int fileVersion = 1;
                foreach (string raw in File.ReadAllLines(path)) {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    int iv;
                    float fv;
                    if (k == "version" && int.TryParse(v, out iv)) fileVersion = iv;
                    else if (k == "preset" && int.TryParse(v, out iv)) s.PresetId = Math.Max(1, Math.Min(3, iv));
                    else if (k == "scale" && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) s.ScaleFactor = Math.Max(0.70f, Math.Min(1.60f, fv));
                    else if (k == "glassOpacity" && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) s.GlassOpacity = Math.Max(0.25f, Math.Min(1.00f, fv));
                    else if (k == "clickThrough") s.ClickThrough = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "dockOffsetX" && int.TryParse(v, out iv)) s.DockOffsetX = iv;
                    else if (k == "dockOffsetY" && int.TryParse(v, out iv)) s.DockOffsetY = iv;
                    else if (k == "freePosition") s.FreePosition = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "freeX" && int.TryParse(v, out iv)) s.FreeX = iv;
                    else if (k == "freeY" && int.TryParse(v, out iv)) s.FreeY = iv;
                    else if (k == "useCustomRegion") s.UseCustomRegion = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "customX" && int.TryParse(v, out iv)) s.CustomX = iv;
                    else if (k == "customY" && int.TryParse(v, out iv)) s.CustomY = iv;
                    else if (k == "customW" && int.TryParse(v, out iv)) s.CustomW = iv;
                    else if (k == "customH" && int.TryParse(v, out iv)) s.CustomH = iv;
                    else if (k == "nickPatch" && v.Length > 16) {
                        try { s.NickPatch = Convert.FromBase64String(v); } catch { }
                    }
                }
                if (fileVersion < 3 && s.DockOffsetY <= -30) {
                    s.DockOffsetY = 8; // Migrate old top-edge negative Y to clearly visible inside-top dock!
                }
            } catch { }
            return s;
        }

        public static void Save(UserSettings s) {
            try {
                string path = GetPath();
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                List<string> lines = new List<string>();
                lines.Add("version=3");
                lines.Add("preset=" + s.PresetId.ToString(CultureInfo.InvariantCulture));
                lines.Add("scale=" + s.ScaleFactor.ToString("0.00", CultureInfo.InvariantCulture));
                lines.Add("glassOpacity=" + s.GlassOpacity.ToString("0.00", CultureInfo.InvariantCulture));
                lines.Add("clickThrough=" + (s.ClickThrough ? "1" : "0"));
                lines.Add("dockOffsetX=" + s.DockOffsetX.ToString(CultureInfo.InvariantCulture));
                lines.Add("dockOffsetY=" + s.DockOffsetY.ToString(CultureInfo.InvariantCulture));
                lines.Add("freePosition=" + (s.FreePosition ? "1" : "0"));
                lines.Add("freeX=" + s.FreeX.ToString(CultureInfo.InvariantCulture));
                lines.Add("freeY=" + s.FreeY.ToString(CultureInfo.InvariantCulture));
                lines.Add("useCustomRegion=" + (s.UseCustomRegion ? "1" : "0"));
                lines.Add("customX=" + s.CustomX.ToString(CultureInfo.InvariantCulture));
                lines.Add("customY=" + s.CustomY.ToString(CultureInfo.InvariantCulture));
                lines.Add("customW=" + s.CustomW.ToString(CultureInfo.InvariantCulture));
                lines.Add("customH=" + s.CustomH.ToString(CultureInfo.InvariantCulture));
                if (s.NickPatch != null && s.NickPatch.Length > 0)
                    lines.Add("nickPatch=" + Convert.ToBase64String(s.NickPatch));
                File.WriteAllLines(path, lines.ToArray());
            } catch { }
        }
    }
}
