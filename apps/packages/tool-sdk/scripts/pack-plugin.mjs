#!/usr/bin/env node
/**
 * @kiriyama-agent/tool-sdk 插件打包脚本
 *
 * 将基于 `definePlugin(...)` 编写的 TypeScript / JavaScript 插件打包为符合平台安装规范的独立目录：
 *
 *   <out>/<folderName>/
 *   ├── manifest.json       # 通过 pluginManifestSchema 严格校验的清单
 *   ├── icon.svg            # 可选：manifest.icon 指定的图标文件
 *   ├── tools/index.cjs     # runtime="native" 时：esbuild 单文件 CJS bundle
 *   ├── index.js            # runtime="browser" 时：esbuild 单文件 ESM bundle
 *   ├── skills/...          # 可选：manifest.skills[].file 声明的 Markdown 技能文档
 *   └── README.md           # 可选
 *
 * 用法：
 *   kiriyama-pack-plugin --entry ./src/plugin.ts [--out ./.dist] [--name my-plugin] [--assets .]
 */
import { randomUUID } from 'node:crypto'
import { cp, mkdir, mkdtemp, rm, stat, writeFile } from 'node:fs/promises'
import { createRequire } from 'node:module'
import { tmpdir } from 'node:os'
import { basename, dirname, isAbsolute, join, relative, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { build } from 'esbuild'

const require = createRequire(import.meta.url)

function parseArgs(argv) {
  const args = {
    entry: '',
    out: '.dist',
    name: '',
    assets: '',
    randomGuid: false,
  }

  for (let i = 0; i < argv.length; i += 1) {
    const token = argv[i]
    const next = argv[i + 1]
    if ((token === '--entry' || token === '-e') && next) {
      args.entry = next
      i += 1
    } else if ((token === '--out' || token === '-o') && next) {
      args.out = next
      i += 1
    } else if ((token === '--name' || token === '-n') && next) {
      args.name = next
      i += 1
    } else if ((token === '--assets' || token === '-a') && next) {
      args.assets = next
      i += 1
    } else if (token === '--random-guid') {
      args.randomGuid = true
    } else if (!token.startsWith('-') && !args.entry) {
      args.entry = token
    }
  }

  if (!args.entry) {
    console.error(
      '用法: kiriyama-pack-plugin --entry <plugin.ts> [--out ./.dist] [--name <folderName>] [--assets <dir>]'
    )
    process.exit(1)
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

function extractDefinedPlugin(loaded) {
  const candidates = [loaded?.default, loaded]
  if (loaded && typeof loaded === 'object') {
    for (const value of Object.values(loaded)) {
      candidates.push(value)
    }
  }
  for (const candidate of candidates) {
    if (
      candidate &&
      typeof candidate === 'object' &&
      'manifest' in candidate &&
      candidate.manifest &&
      typeof candidate.manifest === 'object' &&
      'id' in candidate.manifest &&
      'tools' in candidate &&
      Array.isArray(candidate.tools)
    ) {
      return candidate
    }
  }
  return null
}

async function resolveAssetFile(relativePath, candidateDirs) {
  if (!relativePath || isAbsolute(relativePath)) return null
  const safeCandidates = candidateDirs
    .map((dir) => {
      const full = resolve(dir, relativePath)
      const rel = relative(dir, full)
      return rel.startsWith('..') || isAbsolute(rel) ? null : full
    })
    .filter(Boolean)

  const checks = await Promise.all(
    safeCandidates.map(async (full) => ((await exists(full)) ? full : null))
  )
  return checks.find(Boolean) ?? null
}

async function main() {
  const options = parseArgs(process.argv.slice(2))
  const cwd = process.cwd()
  const entryPath = resolve(cwd, options.entry)

  if (!(await exists(entryPath))) {
    console.error(`[tool-sdk] 找不到插件入口文件: ${entryPath}`)
    process.exit(1)
  }

  const outBaseDir = resolve(cwd, options.out)
  const assetSearchDirs = [
    ...(options.assets ? [resolve(cwd, options.assets)] : []),
    cwd,
    dirname(entryPath),
  ]

  // 1. 先打临时 CJS 包并加载，提取 definePlugin 产出的真实 manifest + tools Schema
  const inspectDir = await mkdtemp(join(tmpdir(), 'kiriyama-pack-inspect-'))
  let plugin
  try {
    const inspectOutfile = join(inspectDir, 'inspect.cjs')
    await build({
      entryPoints: [entryPath],
      bundle: true,
      platform: 'node',
      format: 'cjs',
      target: 'node20',
      outfile: inspectOutfile,
      logLevel: 'silent',
    })

    const loaded = require(inspectOutfile)
    plugin = extractDefinedPlugin(loaded)
    if (!plugin) {
      console.error(
        `[tool-sdk] 入口 ${entryPath} 未导出有效的 DefinedToolPlugin（需通过 definePlugin(...) 导出）。`
      )
      process.exit(1)
    }
  } finally {
    await rm(inspectDir, { recursive: true, force: true })
  }

  const rawManifest = plugin.manifest
  // 契约轴是「在哪执行」，esbuild 的 platform/format 是「怎么构建」——两者不要混用一个变量名
  const runtime = rawManifest.runtime === 'browser' ? 'browser' : 'native'
  const platforms =
    Array.isArray(rawManifest.platforms) && rawManifest.platforms.length > 0
      ? rawManifest.platforms
      : runtime === 'native'
        ? ['desktop']
        : ['desktop', 'browser']
  const appIds =
    Array.isArray(rawManifest.appIds) && rawManifest.appIds.length > 0 ? rawManifest.appIds : ['*']

  if (runtime === 'native' && !platforms.includes('desktop')) {
    console.error(`[tool-sdk] 契约错误: runtime="native" 插件必须包含 "desktop" 平台。`)
    process.exit(1)
  }

  const folderName = sanitizeFolderName(options.name || rawManifest.id || basename(cwd))
  const pluginOutDir = join(outBaseDir, folderName)

  await rm(pluginOutDir, { recursive: true, force: true })
  await mkdir(pluginOutDir, { recursive: true })

  // 2. 按 runtime 打包运行时脚本
  //    native 侧仍产出 CJS，是因为宿主原生侧的加载器目前吃 CJS；换 NuGet 插件通道后这段会改成
  //    「只校验产物、不负责打包」——CJS 是过渡期的产物格式，不是契约的一部分。
  const entryBundleRel = runtime === 'native' ? 'tools/index.cjs' : 'index.js'
  const entryBundleAbs = join(pluginOutDir, entryBundleRel)
  await mkdir(dirname(entryBundleAbs), { recursive: true })

  await build({
    entryPoints: [entryPath],
    bundle: true,
    platform: runtime === 'native' ? 'node' : 'browser',
    format: runtime === 'native' ? 'cjs' : 'esm',
    target: runtime === 'native' ? 'node20' : 'esnext',
    outfile: entryBundleAbs,
    minify: false,
    sourcemap: false,
    logLevel: 'warning',
  })

  // 3. 构造并写入标准化 manifest.json（每个工具指向打包后的入口脚本）
  const normalizedTools = (rawManifest.tools ?? []).map((tool) => {
    const entry = {
      name: tool.name,
      description: tool.description,
      file: entryBundleRel,
      parameters: tool.parameters,
    }
    if (tool.platforms) entry.platforms = tool.platforms
    if (tool.appIds) entry.appIds = tool.appIds
    return entry
  })

  const pluginGuid =
    options.randomGuid || !rawManifest.guid ? randomUUID() : String(rawManifest.guid)
  const dependencies = Array.isArray(rawManifest.dependencies) ? rawManifest.dependencies : []

  const finalManifest = {
    id: rawManifest.id,
    guid: pluginGuid,
    name: rawManifest.name,
    version: rawManifest.version,
    description: rawManifest.description,
    ...(rawManifest.icon ? { icon: rawManifest.icon } : {}),
    ...(rawManifest.author ? { author: rawManifest.author } : {}),
    runtime,
    platforms,
    appIds,
    dependencies,
    config: rawManifest.config ?? [],
    tools: normalizedTools,
    skills: rawManifest.skills ?? [],
  }

  // 用 SDK 的 parsePluginManifest 校验最终清单（若可解析则强校验）
  const sdkManifestTs = resolve(dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), '../src/manifest.ts')
  if (await exists(sdkManifestTs)) {
    const verifyDir = await mkdtemp(join(tmpdir(), 'kiriyama-pack-verify-'))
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
      const { parsePluginManifest } = await import(pathToFileURL(verifyOut).href)
      const parsed = parsePluginManifest(finalManifest)
      if (!parsed.success) {
        console.error('[tool-sdk] manifest.json 契约校验失败:', parsed.error.issues)
        process.exit(1)
      }
    } finally {
      await rm(verifyDir, { recursive: true, force: true })
    }
  }

  await writeFile(join(pluginOutDir, 'manifest.json'), `${JSON.stringify(finalManifest, null, 2)}\n`, 'utf-8')

  // 4. 复制静态资源（icon、skills 文档、README.md）
  const copiedAssets = []

  if (finalManifest.icon && !finalManifest.icon.startsWith('data:')) {
    const iconSrc = await resolveAssetFile(finalManifest.icon, assetSearchDirs)
    if (iconSrc) {
      const iconDest = join(pluginOutDir, finalManifest.icon)
      await mkdir(dirname(iconDest), { recursive: true })
      await cp(iconSrc, iconDest)
      copiedAssets.push(finalManifest.icon)
    }
  }

  const skillFiles = finalManifest.skills.map((skill) => skill.file).filter(Boolean)
  const copiedSkills = await Promise.all(
    skillFiles.map(async (skillFile) => {
      const skillSrc = await resolveAssetFile(skillFile, assetSearchDirs)
      if (!skillSrc) return null
      const skillDest = join(pluginOutDir, skillFile)
      await mkdir(dirname(skillDest), { recursive: true })
      await cp(skillSrc, skillDest)
      return skillFile
    })
  )
  for (const copied of copiedSkills) {
    if (copied) copiedAssets.push(copied)
  }

  const readmeSrc = await resolveAssetFile('README.md', assetSearchDirs)
  if (readmeSrc) {
    await cp(readmeSrc, join(pluginOutDir, 'README.md'))
    copiedAssets.push('README.md')
  }

  console.error(
    `[tool-sdk] 打包成功: ${pluginOutDir}\n` +
      `  id:           ${finalManifest.id} (${finalManifest.version})\n` +
      `  guid:         ${finalManifest.guid}\n` +
      `  runtime:      ${finalManifest.runtime}\n` +
      `  platforms:    ${finalManifest.platforms.join(', ')}\n` +
      `  appIds:       ${finalManifest.appIds.join(', ')}\n` +
      `  dependencies: ${finalManifest.dependencies.length > 0 ? finalManifest.dependencies.map((d) => `${d.id} [${d.guid}]`).join(', ') : '(none)'}\n` +
      `  bundle:       ${entryBundleRel}\n` +
      `  tools:        ${finalManifest.tools.length} (${finalManifest.tools.map((t) => t.name).join(', ')})\n` +
      `  assets:       ${copiedAssets.length > 0 ? copiedAssets.join(', ') : '(none)'}`
  )
}

main().catch((error) => {
  console.error('[tool-sdk] 打包失败:', error)
  process.exit(1)
})
