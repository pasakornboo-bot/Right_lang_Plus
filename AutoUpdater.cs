using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace RightLangPlus
{
    public class UpdateInfo
    {
        public string Version { get; set; }
        public string DownloadUrl { get; set; }
        public string Notes { get; set; }
    }

    public static class AutoUpdater
    {
        public const string CurrentVersion = "1.2.0";

        // Default GitHub Releases API URL (can be overridden by "update_url.txt" next to RightLangPlus.exe)
        public const string DefaultUpdateUrl = "https://api.github.com/repos/pasakornboo-bot/Right_lang_Plus/releases/latest";

        public static string GetConfiguredUrl(string baseDir)
        {
            string cfgPath = Path.Combine(baseDir, "update_url.txt");
            if (File.Exists(cfgPath))
            {
                try
                {
                    foreach (string raw in File.ReadAllLines(cfgPath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length > 0 && !line.StartsWith("#"))
                        {
                            return line;
                        }
                    }
                }
                catch { }
            }
            return DefaultUpdateUrl;
        }

        public static void CheckForUpdatesAsync(string baseDir, bool silent, Action exitAppAction)
        {
            Thread t = new Thread(() =>
            {
                try
                {
                    CheckForUpdatesCore(baseDir, silent, exitAppAction);
                }
                catch (Exception ex)
                {
                    if (!silent)
                    {
                        MessageBox.Show("Unable to check for updates:\n" + ex.Message,
                            "RightLangPlus Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        private static void CheckForUpdatesCore(string baseDir, bool silent, Action exitAppAction)
        {
            string url = GetConfiguredUrl(baseDir);
            if (string.IsNullOrEmpty(url))
            {
                if (!silent)
                {
                    MessageBox.Show(
                        "Update URL is not configured yet.\n\n" +
                        "Put your version.json or GitHub Releases API URL in:\n" +
                        Path.Combine(baseDir, "update_url.txt"),
                        "RightLangPlus Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            // Enable TLS 1.2 for HTTPS on .NET Framework 4.x
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;

            string json;
            using (var wc = new WebClient())
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers.Add("User-Agent", "RightLangPlus/" + CurrentVersion);
                json = wc.DownloadString(url);
            }

            UpdateInfo info = ParseUpdateInfo(json);
            if (info == null || string.IsNullOrEmpty(info.Version) || string.IsNullOrEmpty(info.DownloadUrl))
            {
                if (!silent)
                {
                    MessageBox.Show("Invalid update manifest received from server.",
                        "RightLangPlus Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            if (!IsNewerVersion(info.Version, CurrentVersion))
            {
                if (!silent)
                {
                    MessageBox.Show("You are already using the latest version (v" + CurrentVersion + ").",
                        "RightLangPlus Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            string msg = string.Format(
                "A new version of RightLangPlus is available!\n\nCurrent: v{0}\nLatest: v{1}",
                CurrentVersion, info.Version);
            if (!string.IsNullOrEmpty(info.Notes))
            {
                string notes = info.Notes.Length > 300 ? info.Notes.Substring(0, 300) + "..." : info.Notes;
                msg += "\n\nWhat's new:\n" + notes;
            }
            msg += "\n\nDo you want to download and update now?\n(Your personal dictionaries and habits will be preserved.)";

            DialogResult dr = MessageBox.Show(msg, "RightLangPlus Update",
                MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (dr != DialogResult.Yes) return;

            DownloadAndApplyUpdate(baseDir, info, exitAppAction);
        }

        private static void DownloadAndApplyUpdate(string baseDir, UpdateInfo info, Action exitAppAction)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "RightLangPlus_Update_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempDir);

            bool isZip = info.DownloadUrl.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) >= 0;
            string downloadFile = Path.Combine(tempDir, isZip ? "update.zip" : "RightLangPlus.exe");

            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "RightLangPlus/" + CurrentVersion);
                wc.DownloadFile(info.DownloadUrl, downloadFile);
            }

            int pid = Process.GetCurrentProcess().Id;
            string targetDir = baseDir.TrimEnd('\\');
            string exePath = Application.ExecutablePath;
            string scriptPath = Path.Combine(tempDir, "apply_update.ps1");

            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("try { Wait-Process -Id " + pid + " -Timeout 15 -ErrorAction SilentlyContinue } catch {}");
            sb.AppendLine("Start-Sleep -Milliseconds 600");
            sb.AppendLine("$targetDir = '" + EscapePs(targetDir) + "'");
            sb.AppendLine("$tempDir = '" + EscapePs(tempDir) + "'");
            sb.AppendLine("$downloaded = '" + EscapePs(downloadFile) + "'");
            if (isZip)
            {
                sb.AppendLine("$extractDir = Join-Path $tempDir 'extracted'");
                sb.AppendLine("Expand-Archive -Path $downloaded -DestinationPath $extractDir -Force");
                sb.AppendLine("$newExe = Get-ChildItem -Path $extractDir -Filter 'RightLangPlus.exe' -Recurse | Select-Object -First 1");
                sb.AppendLine("if ($newExe) { Copy-Item -Path $newExe.FullName -Destination (Join-Path $targetDir 'RightLangPlus.exe') -Force }");
                sb.AppendLine("$targetDict = Join-Path $targetDir 'dict'");
                sb.AppendLine("if (!(Test-Path $targetDict)) { New-Item -ItemType Directory -Path $targetDict | Out-Null }");
                sb.AppendLine("foreach ($coreDict in @('eng.txt', 'thai.txt')) {");
                sb.AppendLine("    $f = Get-ChildItem -Path $extractDir -Filter $coreDict -Recurse | Select-Object -First 1");
                sb.AppendLine("    if ($f) { Copy-Item -Path $f.FullName -Destination (Join-Path $targetDict $coreDict) -Force }");
                sb.AppendLine("}");
            }
            else
            {
                sb.AppendLine("Copy-Item -Path $downloaded -Destination (Join-Path $targetDir 'RightLangPlus.exe') -Force");
            }
            sb.AppendLine("Start-Process -FilePath '" + EscapePs(exePath) + "'");
            sb.AppendLine("Start-Sleep -Seconds 2");
            sb.AppendLine("Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue");

            File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(true));

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);

            if (exitAppAction != null)
            {
                exitAppAction();
            }
        }

        private static string EscapePs(string s)
        {
            return s.Replace("'", "''");
        }

        private static UpdateInfo ParseUpdateInfo(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;

            // 1. Custom version.json format: { "version": "1.2.0", "download_url": "...", "notes": "..." }
            string ver = ExtractJsonString(json, "version");
            string dl = ExtractJsonString(json, "download_url");
            string notes = ExtractJsonString(json, "notes");

            // 2. GitHub Releases API format: { "tag_name": "v1.2.0", "body": "...", "assets": [ { "browser_download_url": "..." } ] }
            if (string.IsNullOrEmpty(ver))
            {
                ver = ExtractJsonString(json, "tag_name");
            }
            if (string.IsNullOrEmpty(notes))
            {
                notes = ExtractJsonString(json, "body");
            }
            if (string.IsNullOrEmpty(dl))
            {
                // Prefer .zip asset, fallback to .exe asset
                var matches = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
                foreach (Match m in matches)
                {
                    string candidate = UnescapeJson(m.Groups[1].Value);
                    if (candidate.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        dl = candidate;
                        break;
                    }
                    if (string.IsNullOrEmpty(dl) && candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        dl = candidate;
                    }
                }
            }

            if (!string.IsNullOrEmpty(ver))
            {
                ver = ver.Trim().TrimStart('v', 'V');
            }

            return new UpdateInfo
            {
                Version = ver,
                DownloadUrl = dl,
                Notes = notes
            };
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            return m.Success ? UnescapeJson(m.Groups[1].Value) : null;
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return s.Replace("\\r\\n", "\n")
                    .Replace("\\n", "\n")
                    .Replace("\\r", "")
                    .Replace("\\\"", "\"")
                    .Replace("\\/", "/")
                    .Replace("\\\\", "\\");
        }

        private static bool IsNewerVersion(string remote, string current)
        {
            try
            {
                Version vRemote = new Version(NormalizeVersion(remote));
                Version vCurrent = new Version(NormalizeVersion(current));
                return vRemote > vCurrent;
            }
            catch
            {
                return !string.Equals(remote, current, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string NormalizeVersion(string v)
        {
            string clean = v.Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            string[] parts = clean.Split('.');
            if (parts.Length == 1) return parts[0] + ".0";
            return clean;
        }
    }
}
