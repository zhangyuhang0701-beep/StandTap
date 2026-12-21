using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace TapChain.App
{
    internal sealed class AppSettings
    {
        public bool InstructionsVisible = true;
        public LangMode Language = LangMode.System;

        public static string SettingsDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TapChain"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                foreach (string raw in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "instructions")
                    {
                        bool b;
                        if (bool.TryParse(val, out b)) s.InstructionsVisible = b;
                    }
                    else if (key == "language")
                    {
                        LangMode m;
                        if (Enum.TryParse<LangMode>(val, true, out m)) s.Language = m;
                    }
                }
            }
            catch
            {
                // Preferences are optional; use defaults if unreadable.
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("instructions=" + (InstructionsVisible ? "true" : "false"));
                sb.AppendLine("language=" + Language.ToString());
                File.WriteAllText(SettingsPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
                // Read-only or locked profile: the UI state still works for this run.
            }
        }

        public static string SafeString(string s)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}", s ?? string.Empty);
        }
    }
}
