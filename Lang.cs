using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RIR_PluginManager
{
    /// Язык интерфейса и журнала (русский / английский).
    ///
    /// Выбор хранится один раз для всех версий Revit в общем файле настроек
    /// %APPDATA%\Autodesk\Revit\Addins\RIR_PluginManager\settings.txt (строка language=ru|en).
    /// При первом запуске язык берётся по языку Revit (русский Revit → ru, любой другой → en)
    /// и сразу записывается; дальше действует выбор пользователя (переключатель RU | EN в окне).
    /// Значение auto из версии 1.20.0 понимается так же, как отсутствие настройки.
    ///
    /// Тексты записаны в коде парами: L.T("русский", "English"). Файлы ресурсов .NET не используются,
    /// потому что чтение ресурсов перехватывает IconFix.
    public static class L
    {
        public const string Ru = "ru", En = "en";
        const string Key = "language";

        /// Текущий язык: ru или en.
        public static string Setting { get; private set; } = En;

        /// Интерфейс на английском.
        public static bool English => Setting == En;

        /// Язык выбран при этом запуске по языку Revit (настройки ещё не было).
        public static bool FromRevit { get; private set; }

        /// Вызывается при запуске Revit. revitLanguage — значение ControlledApplication.Language ("Russian", "English_USA" …).
        public static void Init(string revitLanguage)
        {
            FromRevit = false;
            var v = Normalize(SharedSettings.Get(Key));
            if (v == null)
            {
                v = (revitLanguage ?? "").IndexOf("Russian", StringComparison.OrdinalIgnoreCase) >= 0 ? Ru : En;
                FromRevit = true;
                Setting = v;
                try { SharedSettings.Set(Key, v); } catch { }
            }
            Setting = v;
        }

        public static string T(string ru, string en) => English ? en : ru;

        /// Сохранить выбор языка (действует сразу; надписи на ленте Revit — после перезапуска).
        public static void Save(string setting)
        {
            var v = Normalize(setting) ?? En;
            SharedSettings.Set(Key, v);
            Setting = v;
        }

        static string Normalize(string value)
        {
            var v = (value ?? "").Trim().ToLowerInvariant();
            return v == Ru || v == En ? v : null;
        }
    }

    /// Общий файл настроек для всех версий Revit: %APPDATA%\Autodesk\Revit\Addins\RIR_PluginManager\settings.txt.
    /// Строки key=value; незнакомые ключи и комментарии при записи сохраняются.
    public static class SharedSettings
    {
        const string FileName = "settings.txt";
        static readonly object _lock = new object();

        public static string FilePath => Path.Combine(DisabledJournal.Dir, FileName);

        static readonly string[] Header =
        {
            "# RIR_PluginManager: settings shared by all Revit versions",
            "# language=ru|en            - interface language (first start: Russian Revit -> ru, any other -> en)",
            "# window=x;y;width;height;max - position and size of the Plugin Manager window",
            "# columns=source;files;marks  - column widths of the plugin list",
            "# sort=result|name            - sort order of the plugin list"
        };

        public static string Get(string key)
        {
            lock (_lock)
            {
                try
                {
                    foreach (var (k, v) in Read())
                        if (k != null && k.Equals(key, StringComparison.OrdinalIgnoreCase)) return v;
                }
                catch { }
                return null;
            }
        }

        public static void Set(string key, string value)
        {
            lock (_lock)
            {
                var lines = new List<(string k, string v)>();
                try { lines = Read(); } catch { }
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].k != null && lines[i].k.Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = (key, value);
                        found = true;
                    }
                }
                if (!found) lines.Add((key, value));

                Directory.CreateDirectory(DisabledJournal.Dir);
                var text = new List<string>(Header);
                text.AddRange(lines.Where(l => l.k != null && l.v != null).Select(l => l.k + "=" + l.v));
                File.WriteAllLines(FilePath, text);
            }
        }

        static List<(string k, string v)> Read()
        {
            var list = new List<(string, string)>();
            if (!File.Exists(FilePath)) return list;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var i = line.IndexOf('=');
                if (i <= 0) continue;
                list.Add((line.Substring(0, i).Trim(), line.Substring(i + 1).Trim()));
            }
            return list;
        }

        /// Числа через «;» в инвариантной культуре.
        public static double[] GetNumbers(string key)
        {
            var v = Get(key);
            if (string.IsNullOrEmpty(v)) return null;
            var parts = v.Split(';');
            var result = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])) return null;
            return result;
        }

        public static void SetNumbers(string key, params double[] values) =>
            Set(key, string.Join(";", values.Select(x => Math.Round(x, 1).ToString(CultureInfo.InvariantCulture))));
    }
}
