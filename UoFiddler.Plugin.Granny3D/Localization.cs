using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace UoFiddler.Plugin.Granny3D
{
    public static class Localization
    {
        private static readonly Dictionary<string, string> Strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<(WeakReference<Control> Ctrl, string Key, string DefaultText)> BoundControls = new();
        public static string CurrentLanguage { get; private set; } = "fr";

        public static event Action? LanguageChanged;

        public static void Initialize(string? initialLang = null)
        {
            string lang = !string.IsNullOrEmpty(initialLang) ? initialLang : "fr";
            SetLanguage(lang);
        }

        public static void SetLanguage(string lang)
        {
            if (string.IsNullOrWhiteSpace(lang)) lang = "fr";
            lang = lang.Trim().ToLowerInvariant();
            string jsonPath = FindLanguageFile(lang);
            if (!File.Exists(jsonPath) && lang != "en" && lang != "fr")
            {
                lang = "fr";
                jsonPath = FindLanguageFile(lang);
            }

            CurrentLanguage = lang;
            Strings.Clear();

            if (File.Exists(jsonPath))
            {
                try
                {
                    string json = File.ReadAllText(jsonPath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (dict != null)
                    {
                        foreach (var kvp in dict)
                        {
                            Strings[kvp.Key] = kvp.Value;
                        }
                    }
                }
                catch { }
            }

            RefreshBoundControls();
            LanguageChanged?.Invoke();
        }

        /// <summary>
        /// Lie un contrôle WinForms à une clé de traduction pour qu'il soit traduit immédiatement
        /// ET mis à jour automatiquement lors d'un changement de langue (sans fuite mémoire grâce à WeakReference).
        /// </summary>
        public static T Bind<T>(T control, string key, string defaultText) where T : Control
        {
            if (control == null) return control!;
            control.Text = Tr(key, defaultText);
            BoundControls.Add((new WeakReference<Control>(control), key, defaultText));
            return control;
        }

        private static void RefreshBoundControls()
        {
            for (int i = BoundControls.Count - 1; i >= 0; i--)
            {
                var (wr, key, defText) = BoundControls[i];
                if (!wr.TryGetTarget(out var ctrl) || ctrl.IsDisposed)
                {
                    BoundControls.RemoveAt(i);
                    continue;
                }
                try
                {
                    ctrl.Text = Tr(key, defText);
                }
                catch { }
            }
        }

        public static string Tr(string key, string? defaultText = null)
        {
            if (string.IsNullOrEmpty(key)) return defaultText ?? string.Empty;
            if (Strings.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val))
                return val;
            return defaultText ?? key;
        }

        public static string TrFmt(string key, string defaultFormat, params object[] args)
        {
            string fmt = Tr(key, defaultFormat);
            try
            {
                return string.Format(fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        private static string FindLanguageFile(string lang)
        {
            string fileName = $"{lang}.json";

            // 1. Languages folder alongside this assembly
            string? asmDir = Path.GetDirectoryName(typeof(Localization).Assembly.Location);
            if (!string.IsNullOrEmpty(asmDir))
            {
                string p = Path.Combine(asmDir, "Languages", fileName);
                if (File.Exists(p)) return p;
            }

            // 2. Base directory + plugins/Languages
            string p2 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", "Languages", fileName);
            if (File.Exists(p2)) return p2;

            // 3. Base directory + Languages
            string p3 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Languages", fileName);
            if (File.Exists(p3)) return p3;

            // 4. Fallback path to write to if not found
            if (!string.IsNullOrEmpty(asmDir))
                return Path.Combine(asmDir, "Languages", fileName);

            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Languages", fileName);
        }
    }
}
