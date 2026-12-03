// scripts/checks/shell-runner-check.ts
import { mkdtemp, mkdir, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join as join2 } from "node:path";

// apps/packages/platform/src/shell.ts
var DEFAULT_SHELL_LIMITS = {
  defaultTimeoutSeconds: 60,
  maxTimeoutSeconds: 120,
  maxOutputChars: 32e3
};
var SHELL_LIMITS_BOUNDS = {
  defaultTimeoutSeconds: { min: 5, max: 150 },
  maxTimeoutSeconds: { min: 10, max: 165 },
  maxOutputChars: { min: 1e3, max: 1e5 }
};
function clampInt(value, min, max, fallback) {
  if (typeof value !== "number" || !Number.isFinite(value)) return fallback;
  return Math.min(Math.max(Math.round(value), min), max);
}
function clampShellLimits(input) {
  const maxTimeoutSeconds = clampInt(
    input?.maxTimeoutSeconds,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.min,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.max,
    DEFAULT_SHELL_LIMITS.maxTimeoutSeconds
  );
  return {
    // 默认值不能大于上限，否则"不填就用默认"会直接顶到 clamp
    defaultTimeoutSeconds: Math.min(
      clampInt(
        input?.defaultTimeoutSeconds,
        SHELL_LIMITS_BOUNDS.defaultTimeoutSeconds.min,
        SHELL_LIMITS_BOUNDS.defaultTimeoutSeconds.max,
        DEFAULT_SHELL_LIMITS.defaultTimeoutSeconds
      ),
      maxTimeoutSeconds
    ),
    maxTimeoutSeconds,
    maxOutputChars: clampInt(
      input?.maxOutputChars,
      SHELL_LIMITS_BOUNDS.maxOutputChars.min,
      SHELL_LIMITS_BOUNDS.maxOutputChars.max,
      DEFAULT_SHELL_LIMITS.maxOutputChars
    )
  };
}

// apps/packages/fs-node/src/shell/runner.ts
import { stat } from "node:fs/promises";

// apps/packages/fs-node/src/paths.ts
import { join, resolve, sep } from "node:path";

// apps/packages/fs/src/errors.ts
var FileSystemError = class extends Error {
  code;
  constructor(code, message, options) {
    super(message, options);
    this.name = "FileSystemError";
    this.code = code;
  }
};

// apps/packages/fs/src/paths.ts
var INVALID_SEGMENTS = /* @__PURE__ */ new Set(["..", "."]);
function normalizePath(input) {
  const trimmed = input.trim();
  if (trimmed.length === 0) return "/";
  const segments = [];
  for (const segment of trimmed.split("/")) {
    if (segment.length === 0) continue;
    if (INVALID_SEGMENTS.has(segment)) {
      throw new FileSystemError("invalid_path", `\u8DEF\u5F84\u4E0D\u80FD\u5305\u542B "${segment}"\uFF1A${input}`);
    }
    segments.push(segment);
  }
  return segments.length === 0 ? "/" : `/${segments.join("/")}`;
}

// apps/packages/fs-node/src/paths.ts
function trimTrailingSep(value) {
  if (value.length <= 1) return value;
  if (/^[a-zA-Z]:[\\/]$/.test(value)) return value;
  return value.replace(/[\\/]+$/, "");
}
function rootPath(root) {
  return trimTrailingSep(resolve(root));
}
function resolveInside(root, virtualPath) {
  const normalized = normalizePath(virtualPath);
  if (normalized.includes("\\") || normalized.includes("\0") || process.platform === "win32" && normalized.includes(":")) {
    throw new FileSystemError("invalid_path", `\u8DEF\u5F84\u5305\u542B\u975E\u6CD5\u5B57\u7B26\uFF1A${virtualPath}`);
  }
  if (normalized === "/") return root;
  const target = join(root, normalized);
  const prefix = root.endsWith(sep) ? root : `${root}${sep}`;
  if (!target.startsWith(prefix)) {
    throw new FileSystemError("invalid_path", `\u8DEF\u5F84\u8D8A\u754C\uFF1A${virtualPath}`);
  }
  return target;
}

// apps/packages/fs-node/src/shell/errors.ts
var ShellError = class extends Error {
  constructor(code, message) {
    super(message);
    this.code = code;
    this.name = "ShellError";
  }
};
function toShellFailure(error) {
  if (error instanceof ShellError) return { code: error.code, message: error.message };
  if (error instanceof Error) return { code: "unknown", message: error.message };
  return { code: "unknown", message: String(error) };
}

// apps/packages/fs-node/src/shell/process.ts
import { spawn } from "node:child_process";
function isMissingExecutable(error) {
  return error?.code === "ENOENT";
}
function runProcess(options) {
  return new Promise((resolve2, reject) => {
    const started = Date.now();
    const child = spawn(options.file, options.args, { cwd: options.cwd, windowsHide: true, shell: false });
    let stdout = "";
    let stderr = "";
    let timedOut = false;
    let settled = false;
    let hardTimer;
    const finish = (exitCode) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      if (hardTimer) clearTimeout(hardTimer);
      resolve2({
        exitCode,
        stdout: clip(stdout, options.maxOutputChars),
        stderr: clip(stderr, options.maxOutputChars),
        timedOut,
        elapsedMs: Date.now() - started
      });
    };
    const timer = setTimeout(() => {
      timedOut = true;
      child.kill();
      hardTimer = setTimeout(() => finish(-1), 2e3);
    }, options.timeoutMs);
    child.stdout?.on("data", (chunk) => {
      if (stdout.length < options.maxOutputChars) stdout += chunk.toString();
    });
    child.stderr?.on("data", (chunk) => {
      if (stderr.length < options.maxOutputChars) stderr += chunk.toString();
    });
    child.once("error", (error) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      if (hardTimer) clearTimeout(hardTimer);
      reject(error);
    });
    child.once("close", (code) => finish(code ?? -1));
  });
}
function clip(text, max) {
  if (text.length <= max) return text;
  return `${text.slice(0, max)}
\u2026[truncated ${text.length - max} chars]`;
}

// apps/packages/fs-node/src/shell/shells.ts
var isWindows = process.platform === "win32";
var SHELLS = {
  powershell: {
    files: isWindows ? ["powershell.exe", "pwsh"] : ["pwsh", "powershell"],
    args: (command) => ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", command]
  },
  cmd: {
    files: ["cmd.exe"],
    args: (command) => ["/d", "/s", "/c", command]
  },
  bash: {
    files: ["bash"],
    args: (command) => ["-c", command]
  },
  sh: {
    files: ["sh"],
    args: (command) => ["-c", command]
  }
};
var FALLBACKS = {
  powershell: ["powershell", "cmd", "bash", "sh"],
  cmd: ["cmd", "powershell", "bash", "sh"],
  bash: ["bash", "sh"],
  sh: ["sh", "bash"]
};
function shellChain(selection) {
  if (selection !== "auto") return FALLBACKS[selection];
  return isWindows ? ["powershell", "cmd", "bash", "sh"] : ["bash", "sh"];
}
function shellSpec(kind) {
  return SHELLS[kind];
}

// apps/packages/fs-node/src/shell/runner.ts
function createShellRunner(options) {
  async function projectRoot(projectId) {
    const directory = await options.resolveProject(projectId);
    if (!directory) throw new ShellError("project_not_found", `\u9879\u76EE\u4E0D\u5B58\u5728\u6216\u76EE\u5F55\u5DF2\u88AB\u79FB\u9664\uFF1A${projectId}`);
    return rootPath(directory);
  }
  async function workingDirectory(projectId, cwd) {
    const root = await projectRoot(projectId);
    const target = resolveInside(root, cwd ?? "/");
    const info = await stat(target).catch(() => null);
    if (!info?.isDirectory()) throw new ShellError("invalid_request", `\u5DE5\u4F5C\u76EE\u5F55\u4E0D\u5B58\u5728\uFF1A${cwd}`);
    return target;
  }
  return {
    async run(projectId, request) {
      if (!request.command.trim()) throw new ShellError("invalid_request", "command \u4E0D\u80FD\u4E3A\u7A7A");
      const limits = options.limits();
      const cwd = await workingDirectory(projectId, request.cwd);
      const wanted = request.shell ?? "auto";
      return attempt(candidates(wanted), {
        command: request.command,
        cwd,
        timeoutMs: timeoutFor(request.timeoutMs, limits),
        maxOutputChars: limits.maxOutputChars,
        wanted
      });
    },
    async ssh(projectId, request) {
      if (!request.host.trim()) throw new ShellError("invalid_request", "host \u4E0D\u80FD\u4E3A\u7A7A");
      if (!request.command.trim()) throw new ShellError("invalid_request", "command \u4E0D\u80FD\u4E3A\u7A7A");
      const limits = options.limits();
      const cwd = await workingDirectory(projectId, void 0);
      const timeoutMs = timeoutFor(request.timeoutMs, limits);
      const port = request.port ?? 22;
      const args = [
        // BatchMode 关掉一切交互：没有密钥就直接失败，否则进程会卡在密码提示上等到超时
        "-o",
        "BatchMode=yes",
        "-o",
        "StrictHostKeyChecking=accept-new",
        "-o",
        `ConnectTimeout=${Math.max(1, Math.ceil(timeoutMs / 1e3))}`,
        "-p",
        String(port)
      ];
      if (request.identityFile) args.push("-i", resolveInside(cwd, request.identityFile));
      args.push(request.user ? `${request.user}@${request.host}` : request.host, request.command);
      try {
        const outcome = await runProcess({
          file: "ssh",
          args,
          cwd,
          timeoutMs,
          maxOutputChars: limits.maxOutputChars
        });
        return {
          exitCode: outcome.exitCode,
          stdout: outcome.stdout,
          stderr: outcome.stderr,
          timedOut: outcome.timedOut,
          elapsedMs: outcome.elapsedMs
        };
      } catch (error) {
        if (isMissingExecutable(error)) {
          throw new ShellError("ssh_unavailable", "\u672C\u673A\u6CA1\u6709 ssh \u5BA2\u6237\u7AEF\uFF1AWindows \u53EF\u5728\u300C\u53EF\u9009\u529F\u80FD\u300D\u91CC\u5B89\u88C5 OpenSSH \u5BA2\u6237\u7AEF");
        }
        throw new ShellError("spawn_failed", error instanceof Error ? error.message : String(error));
      }
    }
  };
}
function timeoutFor(value, limits) {
  const fallback = limits.defaultTimeoutSeconds * 1e3;
  if (!value || !Number.isFinite(value)) return fallback;
  return Math.min(Math.max(value, 1e3), limits.maxTimeoutSeconds * 1e3);
}
function candidates(selection) {
  return shellChain(selection).flatMap((kind) => shellSpec(kind).files.map((file) => ({ kind, file })));
}
async function attempt(list, context) {
  const [next, ...rest] = list;
  if (!next) {
    throw new ShellError("shell_unavailable", `\u627E\u4E0D\u5230\u53EF\u7528\u7684 shell\uFF1A\u4F9D\u6B21\u8BD5\u8FC7 ${list.map((item) => item.file).join(" / ")}`);
  }
  try {
    const outcome = await runProcess({
      file: next.file,
      args: shellSpec(next.kind).args(context.command),
      cwd: context.cwd,
      timeoutMs: context.timeoutMs,
      maxOutputChars: context.maxOutputChars
    });
    return {
      shell: next.kind,
      // 请求的是 auto 时本来就要挑，不算退化；只有指定了壳却换了别的才提示
      degraded: context.wanted !== "auto" && context.wanted !== next.kind,
      ...outcome
    };
  } catch (error) {
    if (!isMissingExecutable(error)) {
      throw new ShellError("spawn_failed", error instanceof Error ? error.message : String(error));
    }
    return attempt(rest, context);
  }
}

// apps/packages/fs-node/src/shell/handler.ts
async function handleShellRequest(runner, request) {
  try {
    const value = request.method === "run" ? await runner.run(request.projectId, request.request) : await runner.ssh(request.projectId, request.request);
    return { ok: true, value };
  } catch (error) {
    return { ok: false, error: toShellFailure(error) };
  }
}

// scripts/checks/shell-runner-check.ts
async function main() {
  const root = await mkdtemp(join2(tmpdir(), "agent-shell-"));
  await mkdir(join2(root, "sub"), { recursive: true });
  await writeFile(join2(root, "note.txt"), "hello", "utf8");
  let limits = DEFAULT_SHELL_LIMITS;
  const runner = createShellRunner({
    resolveProject: (id) => id === "p1" ? root : null,
    limits: () => limits
  });
  const lines = [];
  const auto = await runner.run("p1", { command: "echo hi" });
  lines.push(`auto: shell=${auto.shell} exit=${auto.exitCode} out=${JSON.stringify(auto.stdout.trim())} degraded=${auto.degraded}`);
  const inSub = await runner.run("p1", { command: "pwd", cwd: "/sub", shell: "sh" });
  lines.push(`cwd: exit=${inSub.exitCode} under-sub=${inSub.stdout.trim().endsWith("sub")}`);
  const exitCode = await runner.run("p1", { command: "exit 3", shell: "sh" });
  lines.push(`exit-code: ${exitCode.exitCode}`);
  const degraded = await runner.run("p1", { command: "echo x", shell: "cmd" });
  lines.push(`degraded-from-cmd: shell=${degraded.shell} degraded=${degraded.degraded} exit=${degraded.exitCode}`);
  const timeout = await runner.run("p1", {
    command: 'sh -c "sleep 5"',
    shell: "sh",
    timeoutMs: 1e3
  });
  lines.push(`timeout: timedOut=${timeout.timedOut} exit=${timeout.exitCode}`);
  limits = { defaultTimeoutSeconds: 2, maxTimeoutSeconds: 2, maxOutputChars: 32e3 };
  const shortened = await runner.run("p1", { command: 'sh -c "sleep 5"', shell: "sh" });
  lines.push(`limits-default-timeout: timedOut=${shortened.timedOut} under-5s=${shortened.elapsedMs < 5e3}`);
  const capped = await runner.run("p1", {
    command: 'sh -c "sleep 5"',
    shell: "sh",
    timeoutMs: 3e4
  });
  lines.push(`limits-max-timeout: timedOut=${capped.timedOut}`);
  limits = { defaultTimeoutSeconds: 2, maxTimeoutSeconds: 2, maxOutputChars: 20 };
  const clipped = await runner.run("p1", { command: 'printf "%060d" 0', shell: "sh" });
  lines.push(`limits-output: len=${clipped.stdout.length} truncated=${clipped.stdout.includes("truncated")}`);
  limits = DEFAULT_SHELL_LIMITS;
  lines.push(
    `clamp: ${JSON.stringify(
      clampShellLimits({ defaultTimeoutSeconds: 999, maxTimeoutSeconds: 20, maxOutputChars: 0 })
    )}`
  );
  lines.push(`clamp-empty: ${JSON.stringify(clampShellLimits())}`);
  const failure = await handleShellRequest(runner, {
    method: "run",
    projectId: "missing",
    request: { command: "echo x" }
  });
  lines.push(`missing-project: ${failure.ok ? "unexpected-ok" : failure.error.code}`);
  const badCwd = await handleShellRequest(runner, {
    method: "run",
    projectId: "p1",
    request: { command: "echo x", cwd: "/nope" }
  });
  lines.push(`bad-cwd: ${badCwd.ok ? "unexpected-ok" : badCwd.error.code}`);
  const badShell = await handleShellRequest(runner, {
    method: "run",
    projectId: "p1",
    request: { command: "echo x", shell: "powershell" }
  });
  lines.push(`powershell-here: ${badShell.ok ? `ok shell=${badShell.value.shell}` : badShell.error.code}`);
  const ssh = await handleShellRequest(runner, {
    method: "ssh",
    projectId: "p1",
    request: { host: "127.0.0.1", port: 1, command: "echo x", timeoutMs: 3e3 }
  });
  lines.push(`ssh: ${ssh.ok ? `exit=${ssh.value.exitCode} stderr=${JSON.stringify(ssh.value.stderr.slice(0, 60))}` : ssh.error.code}`);
  console.log(lines.join("\n"));
}
void main().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});
