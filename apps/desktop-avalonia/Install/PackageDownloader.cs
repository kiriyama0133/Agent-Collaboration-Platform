using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Host;
using Microsoft.Extensions.Logging;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// OTA 包下载。
///
/// 只做三件事：限协议、限体积、校验哈希。三者缺一不可——
/// 少协议限制等于把宿主的磁盘开放给任意 scheme；少体积限制是一个 URL 就能撑爆磁盘；
/// 少哈希校验时，一条被中间人替换过的包会被静默安装成「新版本」。
///
/// 校验和由调用方传入（来自注册表条目）。没有校验和就不装：
/// 「下载并执行未知内容」不是桌面宿主该替用户做的决定。
/// </summary>
public sealed class PackageDownloader
{
    /// <summary>单包上限。微应用是前端产物，几十 MB 已经非常宽裕。</summary>
    private const long MaxPackageBytes = 200L * 1024 * 1024;

    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromMinutes(5),
    };

    private readonly AppPaths _paths;
    private readonly ILogger<PackageDownloader> _logger;

    public PackageDownloader(AppPaths paths, ILogger<PackageDownloader> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public async Task<string> DownloadAsync(string url, string? expectedSha256, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InstallException($"不支持的下载地址（只允许 http/https）：{url}");
        }

        if (string.IsNullOrWhiteSpace(expectedSha256))
        {
            throw new InstallException("缺少 SHA-256 校验值，已取消安装。请从可信来源获取带校验和的下载地址。");
        }

        Directory.CreateDirectory(_paths.StagingRoot);
        var target = Path.Combine(_paths.StagingRoot, $"download-{Guid.NewGuid():N}.zip");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/zip"));

        using var response = await Client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new InstallException($"下载失败（HTTP {(int)response.StatusCode}）");
        }

        if (response.Content.Headers.ContentLength is > MaxPackageBytes)
        {
            throw new InstallException($"安装包过大（超过 {MaxPackageBytes / 1024 / 1024} MB）");
        }

        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var file = File.Create(target);

        // 边写边算哈希：不必为了校验把整包再读一遍
        using var sha = SHA256.Create();
        var buffer = new byte[81920];
        long total = 0;

        while (true)
        {
            var read = await source.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read <= 0) break;

            total += read;
            if (total > MaxPackageBytes)
            {
                throw new InstallException($"安装包过大（超过 {MaxPackageBytes / 1024 / 1024} MB）");
            }

            sha.TransformBlock(buffer, 0, read, null, 0);
            await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        sha.TransformFinalBlock(buffer, 0, 0);
        var actual = Convert.ToHexString(sha.Hash!).ToLowerInvariant();

        if (!string.Equals(actual, expectedSha256.Trim().ToLowerInvariant(), StringComparison.Ordinal))
        {
            TryDelete(target);
            throw new InstallException($"SHA-256 校验失败（期望 {expectedSha256}，实际 {actual}）");
        }

        _logger.LogInformation("已下载安装包 {Bytes} 字节 → {Path}", total, target);
        return target;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // 暂存区残留由下次安装覆盖
        }
    }
}
