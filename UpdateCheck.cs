using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RIR_PluginManager
{
    /// Проверка обновлений только по кнопке: последний выпуск на GitHub. Ничего не скачивает и не устанавливает.
    internal static class UpdateCheck
    {
        public const string RepoUrl = "https://github.com/GCPDdetYakub/RIR_PluginManager";
        const string ApiUrl = "https://api.github.com/repos/GCPDdetYakub/RIR_PluginManager/releases/latest";

        public enum Outcome { Newer, Latest, Failed }

        public sealed class Result
        {
            public Outcome Outcome;
            public string Version;     // "1.22.0"
            public string Url;         // страница выпуска
            public string Error;
        }

        public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version;

        public static string CurrentText
        {
            get
            {
                var v = Current;
                return v == null ? "?" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
        }

        public static Task<Result> CheckAsync() => Task.Run(() =>
        {
            try
            {
#if NETFRAMEWORK
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
#pragma warning disable SYSLIB0014
                var req = (HttpWebRequest)WebRequest.Create(ApiUrl);
#pragma warning restore SYSLIB0014
                req.UserAgent = "RIR_PluginManager/" + CurrentText;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                string json;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream()))
                    json = reader.ReadToEnd();

                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                var url = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+/releases/[^\"]+)\"").Groups[1].Value;
                var m = Regex.Match(tag, @"(\d+)\.(\d+)(?:\.(\d+))?");
                if (!m.Success) return new Result { Outcome = Outcome.Failed, Error = "tag: " + tag };
                var latest = new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
                var cur = Current ?? new Version(0, 0, 0);
                var curShort = new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build));
                var result = new Result
                {
                    Outcome = latest > curShort ? Outcome.Newer : Outcome.Latest,
                    Version = latest.ToString(3),
                    Url = string.IsNullOrEmpty(url) ? RepoUrl + "/releases/latest" : url
                };
                PluginStore.Log(L.T($"Проверка обновлений: последний выпуск {result.Version}, установлена {CurrentText}",
                                    $"Update check: latest release {result.Version}, installed {CurrentText}"));
                return result;
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T("Проверка обновлений не удалась: ", "Update check failed: ") + ex.Message);
                return new Result { Outcome = Outcome.Failed, Error = ex.Message };
            }
        });

        public static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { PluginStore.Log("Open " + url + ": " + ex.Message); }
        }

        public static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { PluginStore.Log("Open folder " + path + ": " + ex.Message); }
        }
    }
}
