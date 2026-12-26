using System.Text.Json;
using System.Text.RegularExpressions;

namespace Maf.Design.Infrastructure;

/// <summary>
/// OpenPencil 画布原生磁盘持久化（收口于 Maf.Design 基础设施层，不再耦合平台层或 Electron 主进程）：
/// 将清单与每个画布的 `.fig` 二进制文件原子写入 `&lt;dataDir&gt;/openpencil-canvases/`，完全兼容历史落盘目录。
/// </summary>
public sealed partial class CanvasFileStorage
{
    private const string CanvasesDirName = "openpencil-canvases";
    private const string ManifestFileName = "manifest.json";

    private readonly string _rootDir;
    private readonly string _manifestPath;

    public CanvasFileStorage(string dataDir)
    {
        var baseDir = string.IsNullOrWhiteSpace(dataDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Maf.Design")
            : dataDir;
        _rootDir = Path.Combine(baseDir, CanvasesDirName);
        _manifestPath = Path.Combine(_rootDir, ManifestFileName);
    }

    public async Task<JsonElement?> LoadManifestAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_manifestPath)) return null;
        try
        {
            var raw = await File.ReadAllTextAsync(_manifestPath, cancellationToken);
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("canvases", out var canvases)
                && canvases.ValueKind == JsonValueKind.Array)
            {
                return doc.RootElement.Clone();
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveManifestAsync(JsonElement manifest, CancellationToken cancellationToken = default)
    {
        if (manifest.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("manifest 必须是 JSON 对象", nameof(manifest));
        }

        Directory.CreateDirectory(_rootDir);
        var tempPath = _manifestPath + ".tmp";
        var formatted = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(tempPath, formatted, cancellationToken);
        File.Move(tempPath, _manifestPath, overwrite: true);
    }

    public async Task<string?> ReadFigBase64Async(string canvasId, CancellationToken cancellationToken = default)
    {
        var filePath = GetFigPath(canvasId);
        if (!File.Exists(filePath)) return null;

        var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        return bytes.Length == 0 ? null : Convert.ToBase64String(bytes);
    }

    public async Task WriteFigBase64Async(string canvasId, string base64, CancellationToken cancellationToken = default)
    {
        var bytes = string.IsNullOrEmpty(base64) ? [] : Convert.FromBase64String(base64);
        Directory.CreateDirectory(_rootDir);
        var filePath = GetFigPath(canvasId);
        var tempPath = filePath + ".tmp";
        await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
        File.Move(tempPath, filePath, overwrite: true);
    }

    public Task DeleteFigAsync(string canvasId)
    {
        var filePath = GetFigPath(canvasId);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
        return Task.CompletedTask;
    }

    private string GetFigPath(string canvasId)
    {
        var sanitized = SanitizeCanvasId(canvasId);
        return Path.Combine(_rootDir, $"{sanitized}.fig");
    }

    private static string SanitizeCanvasId(string canvasId)
    {
        if (string.IsNullOrWhiteSpace(canvasId))
        {
            throw new ArgumentException("canvasId 不能为空", nameof(canvasId));
        }

        var cleaned = InvalidIdChars().Replace(canvasId.Trim(), "_");
        if (string.IsNullOrEmpty(cleaned))
        {
            throw new ArgumentException($"无效的 canvasId: {canvasId}", nameof(canvasId));
        }
        return cleaned;
    }

    [GeneratedRegex(@"[^a-zA-Z0-9_-]")]
    private static partial Regex InvalidIdChars();
}
