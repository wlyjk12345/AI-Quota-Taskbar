using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AIQuotaTaskbar
{
    internal sealed class QuotaWindow
    {
        internal string Name;
        internal double Remaining;
        internal DateTimeOffset? Reset;
    }

    internal sealed class QuotaSnapshot
    {
        internal string Provider;
        internal string Detail;
        internal string Error;
        internal DateTime Updated;
        internal readonly List<QuotaWindow> Windows = new List<QuotaWindow>();

        internal QuotaWindow Headline
        {
            get { return Windows.FirstOrDefault(x => x.Name == "5h") ?? Windows.FirstOrDefault(x => x.Name == "7d") ?? Windows.FirstOrDefault(); }
        }
    }

    internal static class Json
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        internal static object Parse(string value) { return Serializer.DeserializeObject(value); }
        internal static string Encode(object value) { return Serializer.Serialize(value); }
        internal static object Get(object value, params string[] path)
        {
            object current = value;
            foreach (string key in path)
            {
                var dict = current as IDictionary<string, object>;
                if (dict == null || !dict.TryGetValue(key, out current)) return null;
            }
            return current;
        }
        internal static string Str(object value) { return value == null ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }
        internal static double? Number(object value)
        {
            double n;
            return value != null && double.TryParse(Str(value), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) && !double.IsNaN(n) && !double.IsInfinity(n) ? (double?)n : null;
        }
        internal static DateTimeOffset? Time(object value)
        {
            DateTimeOffset time;
            if (value == null) return null;
            if (DateTimeOffset.TryParse(Str(value), out time) && time.Year > 2000) return time;
            double? epoch = Number(value);
            if (epoch.HasValue && epoch.Value > 1000000000)
            {
                try { return DateTimeOffset.FromUnixTimeSeconds((long)epoch.Value); } catch { }
            }
            return null;
        }
        internal static IEnumerable<object> Items(object value) { return value as object[] ?? new object[0]; }
    }

    internal static class ProcessUtil
    {
        internal static string CodexPath()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
            try
            {
                return Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(Directory.GetLastWriteTimeUtc)
                    .Select(folder => Path.Combine(folder, "codex.exe"))
                    .FirstOrDefault(File.Exists);
            }
            catch { return null; }
        }

        internal static string RunAgyUsage(string file)
        {
            var psi = new ProcessStartInfo(file, "usage --json");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.EnvironmentVariables["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
            // The usage command does not need access to the user's project files.
            string workDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AIQuotaTaskbar", "cli-query");
            Directory.CreateDirectory(workDir);
            psi.WorkingDirectory = workDir;
            using (var process = Process.Start(psi))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(60000)) { try { process.Kill(); } catch { } throw new Exception("读取超时"); }
                if (!output.Wait(5000) || !error.Wait(5000)) throw new Exception("读取超时");
                if (process.ExitCode != 0) throw new Exception("命令返回错误 " + process.ExitCode);
                return output.Result;
            }
        }
    }

    internal static class Providers
    {
        internal static QuotaSnapshot Codex()
        {
            var snapshot = new QuotaSnapshot { Provider = "Codex", Updated = DateTime.Now };
            string path = ProcessUtil.CodexPath();
            if (path == null) { snapshot.Error = "找不到 Codex CLI"; return snapshot; }
            try
            {
                var psi = new ProcessStartInfo(path, "app-server --listen stdio://");
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                using (var process = Process.Start(psi))
                {
                    try
                    {
                        process.StandardInput.WriteLine(Json.Encode(new { id = 1, method = "initialize", @params = new { clientInfo = new { name = "ai_quota_taskbar", title = "AI Quota Taskbar", version = "0.1.0" } } }));
                        process.StandardInput.Flush();
                        ReadResponse(process, 1, 7000);
                        process.StandardInput.WriteLine(Json.Encode(new { method = "initialized", @params = new { } }));
                        process.StandardInput.WriteLine(Json.Encode(new { id = 2, method = "account/rateLimits/read", @params = new { excludeResetCreditDetails = true } }));
                        process.StandardInput.Flush();
                        object response = ReadResponse(process, 2, 12000);
                        object rateLimits = Json.Get(response, "result", "rateLimits");
                        if (rateLimits == null) rateLimits = Json.Get(response, "result", "rateLimitsByLimitId", "codex");
                        foreach (string key in new[] { "primary", "secondary" })
                        {
                            object window = Json.Get(rateLimits, key);
                            double? used = Json.Number(Json.Get(window, "usedPercent"));
                            if (!used.HasValue || used.Value < 0 || used.Value > 100) continue;
                            double? minutes = Json.Number(Json.Get(window, "windowDurationMins"));
                            snapshot.Windows.Add(new QuotaWindow { Name = minutes.HasValue && minutes.Value >= 1000 ? "7d" : "5h", Remaining = Math.Max(0, 100 - used.Value), Reset = Json.Time(Json.Get(window, "resetsAt")) });
                        }
                        if (snapshot.Windows.Count == 0) snapshot.Error = "账号未返回额度";
                    }
                    finally { try { process.Kill(); } catch { } }
                }
            }
            catch (Exception ex) { snapshot.Error = "读取失败：" + ex.Message; }
            return snapshot;
        }

        private static object ReadResponse(Process process, int id, int timeoutMs)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                Task<string> read = process.StandardOutput.ReadLineAsync();
                int remaining = Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds);
                if (!read.Wait(remaining)) throw new Exception("Codex 响应超时");
                if (read.Result == null) throw new Exception("Codex 已退出");
                object result;
                try { result = Json.Parse(read.Result); } catch { continue; }
                double? responseId = Json.Number(Json.Get(result, "id"));
                if (responseId.HasValue && responseId.Value == id)
                {
                    object error = Json.Get(result, "error");
                    if (error != null) throw new Exception(Json.Str(Json.Get(error, "message")) ?? "Codex 请求错误");
                    return result;
                }
            }
            throw new Exception("Codex 响应超时");
        }

        internal static QuotaSnapshot Antigravity(string preferredGroup)
        {
            var snapshot = new QuotaSnapshot { Provider = "Antigravity", Updated = DateTime.Now };
            string agy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe");
            if (!File.Exists(agy)) { snapshot.Error = "找不到官方安装位置的 agy CLI"; return snapshot; }
            try
            {
                object root = Json.Parse(ProcessUtil.RunAgyUsage(agy));
                object groups = Json.Get(root, "command", "data", "groups");
                var group = Json.Items(groups).FirstOrDefault(x => (Json.Str(Json.Get(x, "name")) ?? "").IndexOf(preferredGroup, StringComparison.OrdinalIgnoreCase) >= 0);
                if (group == null) group = Json.Items(groups).FirstOrDefault();
                if (group != null)
                {
                    snapshot.Detail = Json.Str(Json.Get(group, "name"));
                    foreach (object bucket in Json.Items(Json.Get(group, "buckets")))
                    {
                        double? fraction = Json.Number(Json.Get(bucket, "remaining_fraction"));
                        if (!fraction.HasValue || fraction.Value < 0 || fraction.Value > 1) continue;
                        string name = Json.Str(Json.Get(bucket, "window")) ?? "";
                        snapshot.Windows.Add(new QuotaWindow { Name = name.IndexOf("week", StringComparison.OrdinalIgnoreCase) >= 0 ? "7d" : "5h", Remaining = fraction.Value * 100, Reset = Json.Time(Json.Get(bucket, "reset_time")) });
                    }
                }
                if (snapshot.Windows.Count == 0) snapshot.Error = "CLI 未返回额度";
            }
            catch (Exception ex) { snapshot.Error = "CLI 读取失败：" + ex.Message; }
            return snapshot;
        }
    }
}
