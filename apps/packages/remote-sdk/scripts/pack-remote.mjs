#!/usr/bin/env node
/**
 * @kiriyama-agent/remote-sdk 微应用打包脚本
 *
 * 将基于 Vite + Vue + `defineRemoteApp(...)` 的扩展微应用打包为可本地拖入安装 / OTA 空中更新的标准目录（与可选 .zip）：
 *
 *   <out>/<folderName>/
 *   ├── app.manifest.json   # 通过 remoteAppManifestSchema 校验，含 guid、sha256 与 readme
 *   ├── remoteEntry.js      # Module Federation 入口
 *   ├── assets/...          # JS chunks、独立编译 CSS、字体等
 *   ├── icon.svg            # 可选：nav.icon 声明的本地图标
 *   └── README.md           # 可选：根项目 README.md，供 remote-Tools 展示应用详情
 *
 * 用法：
 *   kiriyama-pack-remote --manifest ./app.manifest.ts [--dist ./dist] [--out ./.dist] [--name <id>] [--skip-build] [--zip] [--random-guid]
 */
import { execFile } from 'node:child_process'
import { createHash, randomUUID } from 'node:crypto'
import { cp, mkdir, mkdtemp, readdir, readFile, rm, stat, writeFile } from 'node:fs/promises'
import { createRequire } from 'node:module'
import { tmpdir } from 'node:os'
import { basename, dirname, isAbsolute, join, relative, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { promisify } from 'node:util'
import { build } from 'esbuild'

const require = createRequire(import.meta.url)
const execFileAsync = promisify(execFile)

function parseArgs(argv) {
  const args = {
    manifest: './app.manifest.ts',
    dist: './dist',
    out: './.dist',
    name: '',
    skipBuild: false,
    zip: false,
    randomGuid: false,
  }

  for (let i = 0; i < argv.length; i += 1) {
    const token = argv[i]
    const next = argv[i + 1]
    if ((token === '--manifest' || token === '-m') && next) {
      args.manifest = next
      i += 1
    } else if ((token === '--dist' || token === '-d') && next) {
      args.dist = next
      i += 1
    } else if ((token === '--out' || token === '-o') && next) {
      args.out = next
      i += 1
    } else if ((token === '--name' || token === '-n') && next) {
      args.name = next
      i += 1
    } else if (token === '--skip-build') {
      args.skipBuild = true
    } else if (token === '--zip') {
      args.zip = true
    } else if (token === '--random-guid') {
      args.randomGuid = true
    }
  }

  return args
}

async function exists(filePath) {
  try {
    await stat(filePath)
    return true
  } catch {
    return false
  }
}

function sanitizeFolderName(raw) {
  return raw
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9._-]+/g, '-')
    .replace(/^-+|-+$/g, '')
}

function extractManifest(loaded) {
  const candidates = [loaded?.default, loaded?.manifest, loaded]
  if (loaded && typeof loaded === 'object') {
    for (const value of Object.values(loaded)) {
      candidates.push(value)
    }
  }
  for (const candidate of candidates) {
    if (
      candidate &&
      typeof candidate === 'object' &&
      typeof candidate.id === 'string' &&
      typeof candidate.federationName === 'string' &&
      typeof candidate.version === 'string'
    ) {
      return candidate
    }
  }
  return null
}

async function collectFilesSorted(rootDir, currentDir = rootDir) {
  const entries = await readdir(currentDir, { withFileTypes: true })
  const nested = await Promise.all(
    entries.map(async (entry) => {
      const full = join(currentDir, entry.name)
      if (entry.isDirectory()) return collectFilesSorted(rootDir, full)
      if (entry.isFile()) return [relative(rootDir, full).replaceAll('\\', '/')]
      return []
    })
  )
  return nested.flat().toSorted((a, b) => a.localeCompare(b))
}

async function hashDirectory(dirPath) {
  const files = await collectFilesSorted(dirPath)
  const hash = createHash('sha256')
  const contents = await Promise.all(
    files
      .filter((rel) => rel !== 'app.manifest.json')
      .map(async (rel) => ({ rel, buf: await readFile(join(dirPath, rel)) }))
  )
  for (const item of contents) {
    hash.update(item.rel)
    hash.update('\0')
    hash.update(item.buf)
    hash.update('\0')
  }
  return hash.digest('hex')
}

async function createZipArchive(sourceDir, zipPath) {
  await rm(zipPath, { force: true })
  if (process.platform === 'win32') {
    try {
      await execFileAsync('tar.exe', ['-a', '-cf', zipPath, '-C', sourceDir, '.'])
      return
    } catch {
      await rm(zipPath, { force: true })
      const escapedSrc = sourceDir.replaceAll("'", "''")
      const escapedDest = zipPath.replaceAll("'", "''")
      await execFileAsync('powershell.exe', [
        '-NoProfile',
        '-NonInteractive',
        '-Command',
        `$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.IO.Compression.FileSystem; [System.IO.Compression.ZipFile]::CreateFromDirectory('${escapedSrc}', '${escapedDest}')`,
      ])
      return
    }
  }
  await execFileAsync('zip', ['-rq', zipPath, '.'], { cwd: sourceDir })
}

async function runViteBuild(cwd) {
  const localRequire = createRequire(join(cwd, 'package.json'))
  const viteBin = join(dirname(localRequire.resolve('vite/package.json')), 'bin/vite.js')
  await execFileAsync(
    process.execPath,
    [viteBin, 'build', '--mode', 'remote-pack', '--configLoader', 'runner'],
    {
      cwd,
      maxBuffer: 10 * 1024 * 1024,
    }
  )
}

async function main() {
  const options = parseArgs(process.argv.slice(2))
  const cwd = process.cwd()
  const manifestPath = resolve(cwd, options.manifest)

  if (!(await exists(manifestPath))) {
    console.error(`[remote-sdk] 找不到微应用清单文件: ${manifestPath}`)
    process.exit(1)
  }

  // 1. 构建 Vite 联邦产物（除非显式 --skip-build）
  if (!options.skipBuild) {
    console.error('[remote-sdk] 正在执行 vite build --mode remote-pack ...')
    await runViteBuild(cwd)
  }

  const distDir = resolve(cwd, options.dist)
  if (!(await exists(distDir))) {
    console.error(`[remote-sdk] 找不到构建输出目录: ${distDir}`)
    process.exit(1)
  }

  // 2. 加载并提取 defineRemoteApp 产出的清单对象
  const inspectDir = await mkdtemp(join(tmpdir(), 'kiriyama-remote-inspect-'))
  let rawManifest
  try {
    const inspectOut = join(inspectDir, 'manifest.cjs')
    await build({
      entryPoints: [manifestPath],
      bundle: true,
      platform: 'node',
      format: 'cjs',
      target: 'node20',
      outfile: inspectOut,
      logLevel: 'silent',
    })
    const loaded = require(inspectOut)
    rawManifest = extractManifest(loaded)
    if (!rawManifest) {
      console.error(
        `[remote-sdk] ${manifestPath} 未导出有效的 RemoteAppManifest（请使用 defineRemoteApp(...) 导出）。`
      )
      process.exit(1)
    }
  } finally {
    await rm(inspectDir, { recursive: true, force: true })
  }

  const folderName = sanitizeFolderName(options.name || rawManifest.id || basename(cwd))
  const outBaseDir = resolve(cwd, options.out)
  const remoteOutDir = join(outBaseDir, folderName)

  await rm(remoteOutDir, { recursive: true, force: true })
  await mkdir(remoteOutDir, { recursive: true })

  // 3. 复制 Vite 构建产物
  await cp(distDir, remoteOutDir, { recursive: true })

  const entryFile = rawManifest.entry || 'remoteEntry.js'
  if (!(await exists(join(remoteOutDir, entryFile)))) {
    console.error(`[remote-sdk] 构建产物中缺少联邦入口文件: ${entryFile}`)
    process.exit(1)
  }

  // 3.5 若清单声明了 nativeModule，一并打入微应用原生编译产物（native/dist）
  const nativeEntry = rawManifest.nativeModule?.entry
  if (typeof nativeEntry === 'string' && nativeEntry.trim()) {
    const nativeDist = resolve(cwd, 'native/dist')
    const destNativeDir = join(remoteOutDir, dirname(nativeEntry.trim()))
    if (await exists(nativeDist)) {
      await mkdir(destNativeDir, { recursive: true })
      await cp(nativeDist, destNativeDir, { recursive: true })
    }
    if (!(await exists(join(remoteOutDir, nativeEntry.trim())))) {
      console.error(`[remote-sdk] 缺少声明的原生模块文件: ${nativeEntry}（请先执行 npm run build:native）`)
      process.exit(1)
    }
  }

  // 4. 复制相对路径 icon 文件（如 icon.svg）
  const icon = rawManifest.nav?.icon
  if (
    typeof icon === 'string' &&
    icon &&
    !icon.startsWith('lucide:') &&
    !icon.startsWith('data:') &&
    !icon.startsWith('http://') &&
    !icon.startsWith('https://') &&
    !isAbsolute(icon)
  ) {
    const srcIcon = resolve(cwd, icon)
    const rel = relative(cwd, srcIcon)
    if (!rel.startsWith('..') && !isAbsolute(rel) && (await exists(srcIcon))) {
      const destIcon = join(remoteOutDir, icon)
      await mkdir(dirname(destIcon), { recursive: true })
      await cp(srcIcon, destIcon)
    }
  }

  // 4.5 复制根项目 README.md（或 manifest.readme 指定的文档）供 remote-Tools 展示详情
  let bundledReadme
  const readmeCandidate =
    typeof rawManifest.readme === 'string' && rawManifest.readme.trim()
      ? rawManifest.readme.trim()
      : 'README.md'
  if (!isAbsolute(readmeCandidate)) {
    const srcReadme = resolve(cwd, readmeCandidate)
    const relReadme = relative(cwd, srcReadme)
    if (!relReadme.startsWith('..') && !isAbsolute(relReadme) && (await exists(srcReadme))) {
      const destReadme = join(remoteOutDir, readmeCandidate)
      await mkdir(dirname(destReadme), { recursive: true })
      await cp(srcReadme, destReadme)
      bundledReadme = readmeCandidate.replaceAll('\\', '/')
    }
  }

  // 5. 计算产物 SHA-256，补齐 GUID 并用 SDK Schema 强校验
  const sha256 = await hashDirectory(remoteOutDir)
  const finalManifest = {
    ...rawManifest,
    guid: options.randomGuid || !rawManifest.guid ? randomUUID() : String(rawManifest.guid),
    ...(bundledReadme ? { readme: bundledReadme } : {}),
    sha256,
  }

  const sdkManifestTs = resolve(
    dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')),
    '../src/manifest.ts'
  )
  if (await exists(sdkManifestTs)) {
    const verifyDir = await mkdtemp(join(tmpdir(), 'kiriyama-remote-verify-'))
    try {
      const verifyOut = join(verifyDir, 'manifest-schema.mjs')
      await build({
        entryPoints: [sdkManifestTs],
        bundle: true,
        platform: 'node',
        format: 'esm',
        target: 'node20',
        outfile: verifyOut,
        logLevel: 'silent',
      })
      const { parseRemoteAppManifest } = await import(pathToFileURL(verifyOut).href)
      const parsed = parseRemoteAppManifest(finalManifest)
      if (!parsed.success) {
        console.error('[remote-sdk] app.manifest.json 契约校验失败:', parsed.error.issues)
        process.exit(1)
      }
    } finally {
      await rm(verifyDir, { recursive: true, force: true })
    }
  }

  await writeFile(
    join(remoteOutDir, 'app.manifest.json'),
    `${JSON.stringify(finalManifest, null, 2)}\n`,
    'utf-8'
  )

  let zipOutput = ''
  if (options.zip) {
    const zipFileName = `${folderName}-${sanitizeFolderName(finalManifest.version)}.zip`
    zipOutput = join(outBaseDir, zipFileName)
    await createZipArchive(remoteOutDir, zipOutput)
  }

  console.error(
    `[remote-sdk] 微应用打包成功: ${remoteOutDir}\n` +
      `  id:             ${finalManifest.id} (${finalManifest.version})\n` +
      `  federationName: ${finalManifest.federationName}\n` +
      `  guid:           ${finalManifest.guid}\n` +
      `  hostApiVersion: ${finalManifest.hostApiVersion}\n` +
      `  sha256:         ${finalManifest.sha256}\n` +
      `  entry:          ${finalManifest.entry}\n` +
      `  readme:         ${finalManifest.readme ?? '(none)'}\n` +
      `  dependencies:   ${(finalManifest.dependencies ?? []).length > 0 ? finalManifest.dependencies.map((d) => `${d.id} [${d.guid}]`).join(', ') : '(none)'}` +
      (zipOutput ? `\n  zip:            ${zipOutput}` : '')
  )
}

main().catch((error) => {
  console.error('[remote-sdk] 打包失败:', error)
  process.exit(1)
})
