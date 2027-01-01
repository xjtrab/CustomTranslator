using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CustomTranslator.Win
{
    public class UpdateManifest
    {
        public string version { get; set; } = string.Empty;
        public string publishedAt { get; set; } = string.Empty;
        public string liteUrl { get; set; } = string.Empty;
        public string liteSha256 { get; set; } = string.Empty;
        public string standaloneUrl { get; set; } = string.Empty;
        public string standaloneSha256 { get; set; } = string.Empty;
        public string releaseNotes { get; set; } = string.Empty;
    }

    public class UpdateCheckResult
    {
        public bool HasUpdate { get; init; }
        public Version CurrentVersion { get; init; } = new Version(1, 0, 0);
        public Version? RemoteVersion { get; init; }
        public UpdateManifest? Manifest { get; init; }
        public string? ErrorMessage { get; init; }
    }

    public static class UpdateService
    {
        public const string DefaultPrimaryManifestUrl = "https://moyouok.com/customtranslator-updates/version.json";
        public const string FallbackGithubManifestUrl = "https://raw.githubusercontent.com/xjtrab/CustomTranslator/release-binaries/version.json";

        private static readonly HttpClient updateHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5)
        };

        public static Version GetCurrentVersion()
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            if (ver == null)
            {
                return new Version(1, 0, 0);
            }
            return new Version(ver.Major, ver.Minor, Math.Max(0, ver.Build));
        }

        public static string GetCurrentVersionString()
        {
            var v = GetCurrentVersion();
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }

        public static bool IsStandaloneEdition()
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    return new FileInfo(exePath).Length > 25L * 1024 * 1024;
                }
            }
            catch
            {
                // Fallback to lite if unable to inspect file length
            }
            return false;
        }

        public static async Task<UpdateCheckResult> CheckForUpdateAsync(string? configuredManifestUrl = null, CancellationToken cancellationToken = default)
        {
            var currentVer = GetCurrentVersion();
            var candidateUrls = new List<string>();

            if (!string.IsNullOrWhiteSpace(configuredManifestUrl))
            {
                candidateUrls.Add(configuredManifestUrl.Trim());
            }
            if (!candidateUrls.Contains(DefaultPrimaryManifestUrl, StringComparer.OrdinalIgnoreCase))
            {
                candidateUrls.Add(DefaultPrimaryManifestUrl);
            }
            if (!candidateUrls.Contains(FallbackGithubManifestUrl, StringComparer.OrdinalIgnoreCase))
            {
                candidateUrls.Add(FallbackGithubManifestUrl);
            }

            string? lastError = null;
            foreach (var baseUrl in candidateUrls)
            {
                try
                {
                    string sep = baseUrl.Contains('?') ? "&" : "?";
                    string bustUrl = $"{baseUrl}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";

                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(TimeSpan.FromSeconds(10));

                    using var response = await updateHttpClient.GetAsync(bustUrl, cts.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        lastError = $"HTTP {(int)response.StatusCode}";
                        continue;
                    }

                    string json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    var manifest = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    if (manifest == null || string.IsNullOrWhiteSpace(manifest.version))
                    {
                        lastError = "版本清单格式无效";
                        continue;
                    }

                    string normalizedVer = manifest.version.Trim().TrimStart('v', 'V');
                    if (!Version.TryParse(normalizedVer, out var remoteVer))
                    {
                        lastError = $"无法解析版本号: {manifest.version}";
                        continue;
                    }

                    var normalizedRemote = new Version(
                        remoteVer.Major,
                        remoteVer.Minor,
                        Math.Max(0, remoteVer.Build));

                    return new UpdateCheckResult
                    {
                        HasUpdate = normalizedRemote > currentVer,
                        CurrentVersion = currentVer,
                        RemoteVersion = normalizedRemote,
                        Manifest = manifest
                    };
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
            }

            return new UpdateCheckResult
            {
                HasUpdate = false,
                CurrentVersion = currentVer,
                ErrorMessage = lastError ?? "无法连接更新服务器"
            };
        }

        public static async Task DownloadAndApplyUpdateAsync(
            UpdateManifest manifest,
            IProgress<string>? progress = null,
            CancellationToken cancellationToken = default)
        {
            string? currentExePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(currentExePath))
            {
                throw new InvalidOperationException("无法定位当前程序可执行文件路径。");
            }

            bool useStandalone = IsStandaloneEdition();
            string downloadUrl = useStandalone && !string.IsNullOrWhiteSpace(manifest.standaloneUrl)
                ? manifest.standaloneUrl
                : (!string.IsNullOrWhiteSpace(manifest.liteUrl) ? manifest.liteUrl : manifest.standaloneUrl);

            string expectedSha256 = useStandalone && !string.IsNullOrWhiteSpace(manifest.standaloneUrl)
                ? manifest.standaloneSha256
                : (!string.IsNullOrWhiteSpace(manifest.liteUrl) ? manifest.liteSha256 : manifest.standaloneSha256);

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                throw new InvalidOperationException("更新清单中未包含有效的安装包下载地址。");
            }

            string tempRoot = Path.Combine(Path.GetTempPath(), $"CustomTranslator_Update_{Guid.NewGuid():N}");
            string zipPath = Path.Combine(tempRoot, "update.zip");
            string extractDir = Path.Combine(tempRoot, "extracted");
            Directory.CreateDirectory(extractDir);

            progress?.Report($"正在连接更新服务器...");

            using (var response = await updateHttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                long? totalBytes = response.Content.Headers.ContentLength;

                await using var netStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var fileStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                byte[] buffer = new byte[81920];
                long downloaded = 0;
                int lastReportedPct = -1;
                int read;

                while ((read = await netStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    downloaded += read;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int pct = (int)(downloaded * 100L / totalBytes.Value);
                        if (pct != lastReportedPct)
                        {
                            lastReportedPct = pct;
                            progress?.Report($"正在下载 v{manifest.version} ({pct}%)...");
                        }
                    }
                    else
                    {
                        progress?.Report($"正在下载 v{manifest.version} ({downloaded / 1024 / 1024.0:F1} MB)...");
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(expectedSha256))
            {
                progress?.Report("正在校验安装包完整性...");
                await using var verifyStream = File.OpenRead(zipPath);
                using var sha256 = SHA256.Create();
                byte[] hashBytes = await sha256.ComputeHashAsync(verifyStream, cancellationToken).ConfigureAwait(false);
                string actualSha256 = Convert.ToHexString(hashBytes);
                if (!string.Equals(actualSha256, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"安装包 SHA-256 校验未通过（期望 {expectedSha256[..8]}...，实际 {actualSha256[..8]}...）。");
                }
            }

            progress?.Report("正在解压新版本...");
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            string? newExePath = Directory
                .GetFiles(extractDir, "CustomTranslator.Win.exe", SearchOption.AllDirectories)
                .FirstOrDefault();

            if (string.IsNullOrWhiteSpace(newExePath) || !File.Exists(newExePath))
            {
                throw new FileNotFoundException("更新包中未找到 CustomTranslator.Win.exe。");
            }

            // 仅当本地不存在 appsettings.json 时才写入默认配置，保护用户已有配置不被覆盖
            string appDir = Path.GetDirectoryName(currentExePath)!;
            string localConfigPath = Path.Combine(appDir, "appsettings.json");
            string? extractedConfigPath = Directory
                .GetFiles(extractDir, "appsettings.json", SearchOption.AllDirectories)
                .FirstOrDefault();
            if (!File.Exists(localConfigPath) && !string.IsNullOrWhiteSpace(extractedConfigPath))
            {
                File.Copy(extractedConfigPath, localConfigPath, overwrite: false);
            }

            // 生成带 UTF-8 BOM 的 PowerShell 热替换脚本（完美兼容中文目录与空格路径）
            string psScriptPath = Path.Combine(tempRoot, "apply_update.ps1");
            string psScript = @"param(
    [int]$TargetPid,
    [string]$SourceExe,
    [string]$DestExe,
    [string]$TempDir
)
$ErrorActionPreference = 'SilentlyContinue'
for ($i = 0; $i -lt 60; $i++) {
    $p = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
    if (-not $p) { break }
    Start-Sleep -Milliseconds 200
}
for ($retry = 0; $retry -lt 25; $retry++) {
    Copy-Item -LiteralPath $SourceExe -Destination $DestExe -Force -ErrorAction SilentlyContinue
    if ($?) { break }
    Start-Sleep -Milliseconds 300
}
$workDir = Split-Path -Parent $DestExe
Start-Process -FilePath $DestExe -WorkingDirectory $workDir
Start-Sleep -Seconds 2
Remove-Item -LiteralPath $TempDir -Recurse -Force -ErrorAction SilentlyContinue
";
            await File.WriteAllTextAsync(psScriptPath, psScript, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken).ConfigureAwait(false);

            progress?.Report("正在重启完成升级...");
            int currentPid = Environment.ProcessId;

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-WindowStyle");
            psi.ArgumentList.Add("Hidden");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(psScriptPath);
            psi.ArgumentList.Add("-TargetPid");
            psi.ArgumentList.Add(currentPid.ToString());
            psi.ArgumentList.Add("-SourceExe");
            psi.ArgumentList.Add(newExePath);
            psi.ArgumentList.Add("-DestExe");
            psi.ArgumentList.Add(currentExePath);
            psi.ArgumentList.Add("-TempDir");
            psi.ArgumentList.Add(tempRoot);

            Process.Start(psi);
        }
    }
}
