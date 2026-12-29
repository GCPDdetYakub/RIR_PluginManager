using System;

// Замены того, что в тестах недоступно (окно, App) или опасно (настоящий %APPDATA%).
namespace RIR_PluginManager
{
    /// Файлы надстройки лежат в этом же пространстве имён, поэтому вместо System.Environment они берут этот класс.
    /// %APPDATA% всегда ведёт в папку теста, до настоящей папки код надстройки добраться не может.
    /// Если надстройке понадобится другой член Environment, тесты не соберутся — его нужно добавить сюда осознанно.
    internal static class Environment
    {
        /// Поддельный %APPDATA%; задаётся в Sandbox.Enter до первого обращения к логике.
        public static string AppData;

        public enum SpecialFolder { ApplicationData }

        public static string GetFolderPath(SpecialFolder folder) =>
            AppData ?? throw new InvalidOperationException("Test sandbox is not set");

        public static string ExpandEnvironmentVariables(string s) => System.Environment.ExpandEnvironmentVariables(s);
        public static string GetEnvironmentVariable(string name) => System.Environment.GetEnvironmentVariable(name);
        public static string NewLine => System.Environment.NewLine;
        public static string StackTrace => System.Environment.StackTrace;
        public static string MachineName => System.Environment.MachineName;
        public static Version Version => System.Environment.Version;
    }

    // Как в Ui.cs
    internal enum CheckState { Off, On, Partial }

    internal static class Theme
    {
        public static string Glyph(IssueLevel? level) => level?.ToString() ?? "OK";
    }

    internal static class App
    {
        public static bool IconFixAtStart => true;
    }
}
