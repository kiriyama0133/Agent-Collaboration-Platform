using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Bridge;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 本机命令执行。
///
/// 这是 Electron 侧 <c>child_process.spawn</c> 的对应物，行为上有三处刻意的对齐：
/// 1. **不出 shell 语法**：一律 <c>&lt;shell&gt; -c "&lt;command&gt;"</c>，不做字符串拼接；
/// 2. **超时由宿主裁决**，不是前端传多少就用多少——边界必须和渲染进程无关；
/// 3. **输出按行推流**，同时累积到结果里。流只是「看得见进度」，结果才是权威。
/// </summary>
public sealed class ShellHost
{
    private readonly ProjectStore _projects;
    private readonly SettingsStore _settings;
    private readonly WindowBridge _bridge;

    public ShellHost(ProjectStore projects, SettingsStore settings, WindowBridge bridge)
    {
        _projects = projects;
        _settings = settings;
        _bridge = bridge;
    }

    public async Task<BridgeOutcome> HandleAsync(ShellRequestDto request)
    {
        try
        {
            return request.Method switch
            {
                "run" => await RunAsync(request),
                "ssh" => BridgeOutcome.Failure(
                    "ssh_unavailable",
                    "当前宿主未实现 SSH 执行；请在本机终端里直接执行，或等待后续版本。"),
                _ => BridgeOutcome.Failure("invalid_request", $"未知的执行方法：{request.Method}"),
            };
        }
        catch (HostException ex)
        {
            return BridgeOutcome.Failure(ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            return BridgeOutcome.Failure("spawn_failed", ex.Message);
        }
    }

    private async Task<BridgeOutcome> RunAsync(ShellRequestDto request)
    {
        var payload = request.Request;
        if (payload is null || string.IsNullOrWhiteSpace(payload.Command))
        {
            return BridgeOutcome.Failure("invalid_request", "命令为空");
        }

        var directory = await _projects.ResolveDirectoryAsync(request.ProjectId);
        if (string.IsNullOrEmpty(directory))
        {
            return BridgeOutcome.Failure("project_not_found", $"项目不存在：{request.ProjectId}");
        }

        if (!Directory.Exists(directory))
        {
            return BridgeOutcome.Failure("project_not_found", $"项目目录已被移除：{directory}");
        }

        var limits = await _settings.ReadShellLimitsAsync();
        var (shellPath, shellKind, degraded) = SelectShell(payload.Shell);
        if (shellPath is null)
        {
            return BridgeOutcome.Failure("shell_unavailable", "本机没有可用的命令解释器（bash / sh）");
        }

        var workingDirectory = ResolveWorkingDirectory(directory, payload.Cwd);
        if (workingDirectory is null)
        {
            return BridgeOutcome.Failure("invalid_request", $"工作目录越出项目根：{payload.Cwd}");
        }

        var timeoutSeconds = payload.TimeoutMs is > 0
            ? Math.Clamp(payload.TimeoutMs.Value / 1000, 1, limits.MaxTimeoutSeconds)
            : limits.DefaultTimeoutSeconds;

        return await ExecuteAsync(
            shellPath,
            shellKind,
            degraded,
            payload.Command,
            workingDirectory,
            TimeSpan.FromSeconds(timeoutSeconds),
            limits.MaxOutputChars,
            payload.SessionId);
    }

    private async Task<BridgeOutcome> ExecuteAsync(
        string shellPath,
        string shellKind,
        bool degraded,
        string command,
        string workingDirectory,
        TimeSpan timeout,
        int maxOutputChars,
        string? sessionId)
    {
        var startInfo = new ProcessStartInfo(shellPath)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(command);

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var stopwatch = Stopwatch.StartNew();

        using var process = new Process { StartInfo = startInfo };

        void Forward(string stream, string chunk, StringBuilder sink)
        {
            if (sink.Length < maxOutputChars)
            {
                var room = maxOutputChars - sink.Length;
                sink.Append(chunk.Length <= room ? chunk : chunk[..room]);
            }

            if (string.IsNullOrEmpty(sessionId)) return;

            // 推送失败不能影响执行：终端面板只是「看得见」，结果照样从返回值里拿
            _ = _bridge.PushAsync($$"""{"sessionId":{{JsonText(sessionId)}},"stream":"{{stream}}","chunk":{{JsonText(chunk)}}}""");
        }

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) Forward("stdout", e.Data + "\n", stdout);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) Forward("stderr", e.Data + "\n", stderr);
        };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            return BridgeOutcome.Failure("spawn_failed", ex.Message);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var cts = new CancellationTokenSource(timeout);
        var timedOut = false;

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            TryKill(process);
        }

        // 进程退出后仍可能有缓冲没读完；给它一个短暂的收尾窗口
        try
        {
            await process.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(2)).Token);
        }
        catch (OperationCanceledException)
        {
            // 收尾超时就到此为止，已经拿到的输出照样返回
        }

        stopwatch.Stop();

        var exitCode = timedOut ? -1 : SafeExitCode(process);

        return BridgeOutcome.Success(new
        {
            shell = shellKind,
            degraded,
            exitCode,
            stdout = stdout.ToString(),
            stderr = stderr.ToString(),
            timedOut,
            elapsedMs = (long)stopwatch.ElapsedMilliseconds,
        });
    }

    /// <summary>
    /// 选一个能用的壳。请求的壳用不了时降级到 bash / sh，并把 <c>degraded</c> 标出来，
    /// 让前端能告诉用户「你选的那个没有，换成了这个」。
    /// </summary>
    private static (string? Path, string Kind, bool Degraded) SelectShell(string? requested)
    {
        var candidates = OperatingSystem.IsWindows()
            ? new (string Kind, string File)[]
            {
                ("powershell", "powershell.exe"),
                ("cmd", "cmd.exe"),
            }
            : new (string Kind, string File)[]
            {
                ("bash", "/bin/bash"),
                ("sh", "/bin/sh"),
            };

        var requestedKind = string.IsNullOrWhiteSpace(requested) || requested == "auto" ? null : requested;

        if (requestedKind is not null)
        {
            var exact = candidates.FirstOrDefault(c => c.Kind == requestedKind);
            if (exact.File is not null && File.Exists(exact.File))
            {
                return (exact.File, exact.Kind, false);
            }
        }

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate.File)) return (candidate.File, candidate.Kind, requestedKind is not null);
        }

        return (null, requestedKind ?? "sh", false);
    }

    /// <summary>项目内相对目录。越出项目根直接拒绝——<c>cwd</c> 不是用户可以随便填的。</summary>
    private static string? ResolveWorkingDirectory(string projectRoot, string? cwd)
    {
        var root = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar);
        var relative = (cwd ?? "").Replace('\\', '/').TrimStart('/');
        var combined = Path.GetFullPath(Path.Combine(root, relative));

        if (!string.Equals(combined, root, StringComparison.Ordinal) &&
            !combined.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return null;
        }

        return combined;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // 已经退出或没有权限，都无关紧要
        }
    }

    private static int SafeExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (Exception)
        {
            return -1;
        }
    }

    private static string JsonText(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');

        foreach (var ch in value)
        {
            switch (ch)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (ch < 0x20)
                    {
                        builder.Append("\\u").Append(((int)ch).ToString("x4"));
                    }
                    else
                    {
                        builder.Append(ch);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }
}
