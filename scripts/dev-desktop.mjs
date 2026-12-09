#!/usr/bin/env node
/**
 * 桌面端启动器：构建 → 同步产物 → 启动 Avalonia 外壳。
 *
 * 这里刻意没有 dev server。外壳加载的是**构建好的静态文件**，
 * 和发布时跑的是同一份东西——不存在「等 vite 编译完」「挂不上就重载」这类
 * 只在开发形态下才出现的时序问题，也就没有那套预热逻辑存在的理由。
 *
 * 代价是改前端要重新跑一次本命令（vite build 大约十几秒）。要边改边看，
 * 用 `pnpm dev:web` 在浏览器里调，调完再回来跑这个。
 *
 * 产物布局（与旧 Electron 的 extraResources 一致）：
 *   wwwroot/                  ← apps/host-app/dist
 *   wwwroot/remotes/tools/    ← apps/remote-Tools/dist
 * 外壳里的 Module Federation 按 /remotes/tools/remoteEntry.js 取联邦入口，
 * 与 .env.desktop 里配的同源绝对路径对得上。
 *
 * 参数：
 *   --build-only   只构建并同步产物，不启动外壳
 *   --no-build     跳过前端构建，直接用现有 wwwroot 启动外壳
 *   --url=<地址>   不启本地静态服务，直接加载指定地址（调试外部实例用）
 */
import { spawn, spawnSync } from 'node:child_process'
import { mkdir, readFile, readdir, rm, stat, writeFile } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..')
const hostDist = join(repoRoot, 'apps', 'host-app', 'dist')
const toolsDist = join(repoRoot, 'apps', 'remote-Tools', 'dist')
const projectDir = join(repoRoot, 'apps', 'desktop-avalonia')
const webRoot = join(projectDir, 'wwwroot')

const argv = process.argv.slice(2)
const buildOnly = argv.includes('--build-only')
const noBuild = argv.includes('--no-build')

// 除本脚本自己的开关外，其余参数原样交给外壳（主要是 --url=）
const passthrough = argv.filter((arg) => arg !== '--build-only' && arg !== '--no-build')

const pnpm = process.env.PNPM_BIN || (process.platform === 'win32' ? 'pnpm.cmd' : 'pnpm')

/**
 * 有没有 pnpm。
 *
 * 不是洁癖：桌面构建只跑两个 vite，pnpm 只是「怎么找到它们」的一种方式。
 * 在没有 pnpm 的环境里（精简镜像、只用 corepack 的机器）直调包内的 vite
 * 语义完全等价，没必要因为少一个包管理器就整个流程跑不起来。
 */
const hasPnpm = spawnSync(pnpm, ['--version'], { stdio: 'ignore' }).status === 0

function viteBin(pkg) {
  return join(repoRoot, 'apps', pkg, 'node_modules', '.bin', process.platform === 'win32' ? 'vite.cmd' : 'vite')
}

function run(command, args, label, cwd = repoRoot) {
  return new Promise((resolve, reject) => {
    console.log(`[desktop] ${label}`)

    const child = spawn(command, args, { cwd, stdio: 'inherit', env: process.env })

    child.on('error', reject)
    child.on('exit', (code) => {
      if (code === 0) {
        resolve()
        return
      }

      reject(new Error(`${label} 失败（exit=${code ?? 'null'}）`))
    })
  })
}

/**
 * 等价于包内脚本 `vite build --mode desktop`，产物落在包目录的 dist/。
 *
 * 直调时必须把 cwd 切到包目录：vite 以 cwd 作为项目根，`index.html` 与
 * `envDir` 都是相对它解析的，在仓库根下跑会直接报「找不到入口 index.html」。
 */
function buildApp(pkg, label) {
  const appDir = join(repoRoot, 'apps', pkg)

  return hasPnpm
    ? run(pnpm, ['--filter', pkg.toLowerCase(), 'build:desktop'], label)
    : run(viteBin(pkg), ['build', '--mode', 'desktop'], `${label}（直调 vite）`, appDir)
}

async function requireDir(dir, hint) {
  const info = await stat(dir).catch(() => null)

  if (!info?.isDirectory()) {
    throw new Error(`缺少构建产物：${dir}\n${hint}`)
  }
}

/**
 * 递归复制。
 *
 * 不用 `fs.cp`：它在 Linux 上走 `copy_file_range`，某些文件系统（overlayfs、
 * 容器里的 bind mount）对这个系统调用直接返回 EPERM，整条构建链会以
 * 「operation not permitted」告终，且堆栈里看不出所以然。这里老老实实读+写，
 * 慢一点，但只发生一次、只针对几百 KB 的产物。
 */
async function copyTree(from, to) {
  await mkdir(to, { recursive: true })

  for (const entry of await readdir(from, { withFileTypes: true })) {
    const src = join(from, entry.name)
    const dest = join(to, entry.name)

    if (entry.isDirectory()) {
      await copyTree(src, dest)
    } else if (entry.isFile()) {
      await writeFile(dest, await readFile(src))
    }
  }
}

/**
 * 产物同步。
 *
 * 先整个删掉再铺：vite 的产物名带 hash，增量覆盖会把上几次的旧 chunk 留在目录里，
 * 越积越多而且没人敢删。这里是一次性重建，目录里永远只有当前这一版。
 */
async function syncWebRoot() {
  await requireDir(hostDist, '先跑 pnpm --filter host-app build:desktop')
  await requireDir(toolsDist, '先跑 pnpm --filter remote-tools build:desktop')

  await rm(webRoot, { recursive: true, force: true })
  await copyTree(hostDist, webRoot)
  await copyTree(toolsDist, join(webRoot, 'remotes', 'tools'))

  console.log(`[desktop] 产物已同步：${webRoot}`)
}

async function main() {
  if (!noBuild) {
    await buildApp('remote-Tools', '构建 remote_tools')
    await buildApp('host-app', '构建 host_app')
    await syncWebRoot()
  } else {
    console.log('[desktop] --no-build：沿用现有 wwwroot')
  }

  if (buildOnly) {
    console.log('[desktop] --build-only：不启动外壳')
    return
  }

  await run(
    'dotnet',
    ['run', '--project', projectDir, ...(passthrough.length > 0 ? ['--', ...passthrough] : [])],
    '启动 Avalonia 外壳'
  )
}

main().catch((error) => {
  console.error(`[desktop] ${error.message}`)
  process.exitCode = 1
})
