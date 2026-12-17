using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace DenonBTWinVol
{
    public class UpdateInfo
    {
        public Version LatestVersion { get; set; }
        public string TagName { get; set; } = "";
        public string ReleaseUrl { get; set; } = "";
        public string SetupDownloadUrl { get; set; } = "";
        public string SumsDownloadUrl { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
    }

    /// <summary>
    /// Native GitHub Releases auto-updater with SHA-256 checksum verification
    /// and silent Inno Setup in-place upgrade support for Program Files installs.
    /// </summary>
    public static class AutoUpdater
    {
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/deansouth8/denon-bt-winvol/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/deansouth8/denon-bt-winvol/releases/latest";

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DenonBTWinVol-Updater/1.2");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        public static Version GetCurrentVersion()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);
        }

        public static async Task<UpdateInfo> CheckForUpdateAsync()
        {
            try
            {
                string json = await Http.GetStringAsync(LatestReleaseApiUrl).ConfigureAwait(false);
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    JsonElement root = doc.RootElement;
                    string tag = root.TryGetProperty("tag_name", out JsonElement tEl) ? (tEl.GetString() ?? "") : "";
                    string cleanVer = tag.Trim().TrimStart('v', 'V');
                    if (!Version.TryParse(cleanVer, out Version latest)) return null;

                    Version normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
                    Version current = GetCurrentVersion();
                    if (normalizedLatest <= current) return null;

                    var info = new UpdateInfo
                    {
                        LatestVersion = normalizedLatest,
                        TagName = tag,
                        ReleaseUrl = root.TryGetProperty("html_url", out JsonElement hEl) ? (hEl.GetString() ?? ReleasesPageUrl) : ReleasesPageUrl,
                        ReleaseNotes = root.TryGetProperty("body", out JsonElement bEl) ? (bEl.GetString() ?? "") : ""
                    };

                    if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement asset in assetsEl.EnumerateArray())
                        {
                            string name = asset.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "") : "";
                            string dl = asset.TryGetProperty("browser_download_url", out JsonElement uEl) ? (uEl.GetString() ?? "") : "";
                            if (name.EndsWith("Setup.exe", StringComparison.OrdinalIgnoreCase)) info.SetupDownloadUrl = dl;
                            else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) info.SumsDownloadUrl = dl;
                        }
                    }

                    return info;
                }
            }
            catch
            {
                return null;
            }
        }

        public static async Task<(bool ok, string message)> DownloadAndLaunchInstallerAsync(UpdateInfo info)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.SetupDownloadUrl))
            {
                try { Process.Start(new ProcessStartInfo(info?.ReleaseUrl ?? ReleasesPageUrl) { UseShellExecute = true }); } catch { }
                return (false, "Opened GitHub Releases page.");
            }

            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "DenonBTWinVol-Update");
                Directory.CreateDirectory(tempDir);
                string setupPath = Path.Combine(tempDir, "DenonBTWinVol-" + info.TagName + "-Setup.exe");

                using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                {
                    dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("DenonBTWinVol-Updater/1.2");

                    using (var resp = await dlClient.GetAsync(info.SetupDownloadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                    {
                        resp.EnsureSuccessStatusCode();
                        using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var dst = File.Create(setupPath))
                        {
                            await src.CopyToAsync(dst).ConfigureAwait(false);
                        }
                    }

                    // Verify SHA-256 against SHA256SUMS.txt when available
                    if (!string.IsNullOrWhiteSpace(info.SumsDownloadUrl))
                    {
                        string sumsText = await dlClient.GetStringAsync(info.SumsDownloadUrl).ConfigureAwait(false);
                        string expectedHash = ExtractExpectedHash(sumsText, "DenonBTWinVol-win-Setup.exe");
                        if (!string.IsNullOrWhiteSpace(expectedHash))
                        {
                            string actualHash = ComputeSha256(setupPath);
                            if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                            {
                                try { File.Delete(setupPath); } catch { }
                                return (false, "Update download failed SHA-256 checksum verification.");
                            }
                        }
                    }
                }

                // Launch Inno Setup cleanly in quiet upgrade mode (keeps Program Files path & shared config, auto-relaunches)
                var psi = new ProcessStartInfo(setupPath, "/SILENT /CLOSEAPPLICATIONS /NORESTART")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                return (true, "Installer launched for " + info.TagName);
            }
            catch (Exception ex)
            {
                return (false, "Update failed: " + ex.Message);
            }
        }

        private static string ExtractExpectedHash(string sumsContent, string fileName)
        {
            if (string.IsNullOrWhiteSpace(sumsContent)) return null;
            foreach (string rawLine in sumsContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.IndexOf(fileName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && parts[0].Length == 64) return parts[0];
                }
            }
            return null;
        }

        private static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
