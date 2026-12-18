#!/usr/bin/env node
/**
 * @kiriyama-agent/plugin-tool 统一插件打包脚本（内置 Vue 3 SFC 单文件组件编译器）
 *
 * 将基于 `definePlugin(...)` 编写的 TypeScript / Vue SFC (`.vue`) 插件打包为符合平台安装规范的独立目录（与可选 .zip）：
 *
 *   <out>/<folderName>/
 *   ├── manifest.json       # 通过 pluginManifestSchema 严格校验的清单
 *   ├── icon.svg            # 可选：manifest.icon 指定的图标文件
 *   ├── tools/index.cjs     # runtime="node" 时：esbuild 单文件 CJS bundle（供 utilityProcess 隔离执行）
 *   ├── ui/index.js         # runtime="node" 且含 uiExtensions 时：浏览器端 ESM UI 扩展 bundle（含编译后 .vue 组件）
 *   ├── index.js            # runtime="browser" 时：esbuild 单文件 ESM bundle（同时承载 tools 与 .vue uiExtensions）
 *   ├── skills/...          # 可选：manifest.skills[].file 声明的 Markdown 技能文档
 *   └── README.md           # 可选
 *
 * 用法：
 *   kiriyama-pack-plugin --entry ./src/plugin.ts [--out ./.dist] [--name my-plugin] [--assets .] [--zip]
 */
import { execFile } from 'node:child_process'
import { createHash, randomUUID } from 'node:crypto'
import { cp, mkdir, mkdtemp, readFile, rm, stat, writeFile } from 'node:fs/promises'
import { createRequire } from 'node:module'
import { tmpdir } from 'node:os'
import { basename, dirname, isAbsolute, join, relative, resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { promisify } from 'node:util'
import { build } from 'esbuild'

const require = createRequire(import.meta.url)
// 使用 CJS 入口加载 Node 完整版 @vue/compiler-sfc（ESM 入口默认指向 browser 版，缺少 Node TS 类型解析能力）
const {
  compileScript,
  compileStyle,
  compileTemplate,
  parse: parseSfc,
  registerTS,
  rewriteDefault,
} = require('@vue/compiler-sfc')
const ts = require('typescript')
registerTS(() => ts)

const execFileAsync = promisify(execFile)
const sdkRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const sdkEntry = resolve(sdkRoot, 'src/index.ts')
const sdkUiEntry = resolve(sdkRoot, 'src/ui.ts')

function resolveVueTypesEntry() {
  try {
    const vuePkgPath = require.resolve('vue/package.json')
    const vuePkg = require(vuePkgPath)
    return resolve(dirname(vuePkgPath), vuePkg.types || vuePkg.typings || 'dist/vue.d.ts')
  } catch {
    return resolve(sdkRoot, 'node_modules/vue/dist/vue.d.ts')
  }
}

function createSfcCompilerFs(pluginRootDir) {
  const virtualTsconfigAbs = resolve(pluginRootDir, 'tsconfig.json')
  const designSystemCandidate = resolve(sdkRoot, '../design-system/src/index.ts')
  const defaultPaths = {
    '@kiriyama-agent/plugin-tool': [sdkEntry.replaceAll('\\', '/')],
    '@kiriyama-agent/plugin-tool/ui': [sdkUiEntry.replaceAll('\\', '/')],
    '@kiriyama-agent/tool-sdk': [sdkEntry.replaceAll('\\', '/')],
    vue: [resolveVueTypesEntry().replaceAll('\\', '/')],
    ...(ts.sys.fileExists(designSystemCandidate)
      ? { '@agent/design-system': [designSystemCandidate.replaceAll('\\', '/')] }
      : {}),
  }

  const virtualTsconfigContent = JSON.stringify({
    compilerOptions: {
      target: 'ES2022',
      module: 'ESNext',
      moduleResolution: 'Bundler',
      strict: true,
      paths: defaultPaths,
    },
  })

  return {
    fileExists(file) {
      if (ts.sys.fileExists(file)) return true
      return resolve(file) === virtualTsconfigAbs
    },
    readFile(file) {
      if (resolve(file) === virtualTsconfigAbs && !ts.sys.fileExists(file)) {
        return virtualTsconfigContent
      }
      if (basename(file) === 'tsconfig.json' && ts.sys.fileExists(file)) {
        const parsed = ts.readConfigFile(file, ts.sys.readFile)
        if (!parsed.error && parsed.config && typeof parsed.config === 'object') {
          const rawConfig = parsed.config
          const compilerOptions =
            rawConfig.compilerOptions && typeof rawConfig.compilerOptions === 'object'
              ? rawConfig.compilerOptions
              : {}
          return JSON.stringify({
            ...rawConfig,
            compilerOptions: {
              ...compilerOptions,
              paths: {
                ...defaultPaths,
                ...compilerOptions.paths,
              },
            },
          })
        }
      }
      return ts.sys.readFile(file)
    },
    realpath: ts.sys.realpath,
  }
}

const VUE_EXPORT_NAMES = Object.keys(require('vue')).filter(
  (name) => name !== 'default' && name !== '__esModule' && /^[A-Za-z_$][\w$]*$/.test(name)
)

const DESIGN_SYSTEM_EXPORT_NAMES = [
  'Accordion',
  'AgentStepRow',
  'AgentTrace',
  'ArkAccordion',
  'ArkAvatar',
  'ArkCollapsible',
  'ArkDialog',
  'ArkDrawer',
  'ArkMenu',
  'ArkNumberInput',
  'ArkPopover',
  'ArkSelect',
  'ArkSplitter',
  'ArkSwitch',
  'ArkTabs',
  'ArkToast',
  'ArkTooltip',
  'ArkTreeView',
  'Avatar',
  'Badge',
  'Button',
  'Drawer',
  'Dropdown',
  'FileTree',
  'NumberInput',
  'PlanApprovalCard',
  'SearchInput',
  'Skeleton',
  'SplitPane',
  'Switch',
  'Tabs',
  'TitleBar',
  'Toaster',
  'VirtualList',
  'ark',
  'badgeVariants',
  'buttonVariants',
  'cn',
  'countLineChanges',
  'createToaster',
  'toaster',
]

/**
 * 使用 @vue/compiler-sfc 将 `.vue` 单文件组件（支持 `<script setup lang="ts">`、`<template>`、`<style scoped>`）
 * 编译为标准 TypeScript ESM 模块交由 esbuild 打包，并自动注入幂等 `<style>` 标签。
 */
function compileVueSingleFileComponent(filename, source, sfcFs) {
  const scopeHash = createHash('sha256').update(filename).digest('hex').slice(0, 8)
  const scopeId = `data-v-${scopeHash}`
  const { descriptor, errors } = parseSfc(source, { filename })
  if (errors.length > 0) {
    const first = errors[0]
    throw new Error(`[plugin-tool] Vue SFC 解析失败 (${filename}): ${first.message}`)
  }

  const hasScoped = descriptor.styles.some((styleBlock) => styleBlock.scoped)
  const isTs =
    descriptor.scriptSetup?.lang === 'ts' ||
    descriptor.scriptSetup?.lang === 'tsx' ||
    descriptor.script?.lang === 'ts' ||
    descriptor.script?.lang === 'tsx'
  const expressionPlugins = isTs ? ['typescript'] : []

  const output = []

  if (descriptor.script || descriptor.scriptSetup) {
    const useInlineTemplate = Boolean(descriptor.scriptSetup)
    const compiledScript = compileScript(descriptor, {
      id: scopeHash,
      fs: sfcFs,
      inlineTemplate: useInlineTemplate,
      templateOptions: {
        id: scopeHash,
        filename,
        scoped: hasScoped,
        compilerOptions: {
          scopeId: hasScoped ? scopeId : undefined,
          expressionPlugins,
        },
      },
    })

    output.push(rewriteDefault(compiledScript.content, '__sfc_main__', expressionPlugins))

    if (!useInlineTemplate && descriptor.template) {
      const compiledTemplate = compileTemplate({
        id: scopeHash,
        filename,
        source: descriptor.template.content,
        scoped: hasScoped,
        slotted: descriptor.slotted,
        compilerOptions: {
          scopeId: hasScoped ? scopeId : undefined,
          bindingMetadata: compiledScript.bindings,
          expressionPlugins,
        },
      })
      if (compiledTemplate.errors.length > 0) {
        const err = compiledTemplate.errors[0]
        throw new Error(
          `[plugin-tool] Vue 模板编译失败 (${filename}): ${typeof err === 'string' ? err : err.message}`
        )
      }
      output.push(compiledTemplate.code.replace(/\bexport function render\b/, 'function __sfc_render'))
      output.push('__sfc_main__.render = __sfc_render;')
    }
  } else {
    output.push('const __sfc_main__ = {};')
    if (descriptor.template) {
      const compiledTemplate = compileTemplate({
        id: scopeHash,
        filename,
        source: descriptor.template.content,
        scoped: hasScoped,
        slotted: descriptor.slotted,
        compilerOptions: {
          scopeId: hasScoped ? scopeId : undefined,
        },
      })
      if (compiledTemplate.errors.length > 0) {
        const err = compiledTemplate.errors[0]
        throw new Error(
          `[plugin-tool] Vue 模板编译失败 (${filename}): ${typeof err === 'string' ? err : err.message}`
        )
      }
      output.push(compiledTemplate.code.replace(/\bexport function render\b/, 'function __sfc_render'))
      output.push('__sfc_main__.render = __sfc_render;')
    }
  }

  if (hasScoped) {
    output.push(`__sfc_main__.__scopeId = ${JSON.stringify(scopeId)};`)
  }

  if (descriptor.styles.length > 0) {
    const cssChunks = []
    for (const styleBlock of descriptor.styles) {
      const compiledStyle = compileStyle({
        source: styleBlock.content,
        filename,
        id: scopeId,
        scoped: Boolean(styleBlock.scoped),
      })
      if (compiledStyle.errors.length > 0) {
        throw new Error(
          `[plugin-tool] Vue 样式编译失败 (${filename}): ${compiledStyle.errors[0].message}`
        )
      }
      if (compiledStyle.code.trim()) {
        cssChunks.push(compiledStyle.code.trim())
      }
    }

    if (cssChunks.length > 0) {
      const styleDomId = `kiriyama-plugin-sfc-${scopeHash}`
      output.push(
        `if (typeof document !== 'undefined' && !document.getElementById(${JSON.stringify(styleDomId)})) {`,
        `  const __styleEl = document.createElement('style');`,
        `  __styleEl.id = ${JSON.stringify(styleDomId)};`,
        `  __styleEl.textContent = ${JSON.stringify(cssChunks.join('\n'))};`,
        `  document.head.appendChild(__styleEl);`,
        `}`
      )
    }
  }

  output.push('export default __sfc_main__;')
  return {
    code: output.join('\n'),
    loader: isTs ? 'ts' : 'js',
  }
}

function createHostUiShimPlugin(mode, sfcFs) {
  return {
    name: 'kiriyama-plugin-host-ui-shim',
    setup(b) {
      b.onResolve({ filter: /\.md(\?raw)?$/ }, (args) => {
        const cleanPath = args.path.replace(/\?raw$/, '')
        return {
          path: isAbsolute(cleanPath) ? cleanPath : resolve(args.resolveDir, cleanPath),
          namespace: 'kiriyama-raw-md',
        }
      })

      b.onLoad({ filter: /.*/, namespace: 'kiriyama-raw-md' }, async (args) => ({
        loader: 'text',
        contents: await readFile(args.path, 'utf-8'),
      }))

      b.onLoad({ filter: /\.vue$/ }, async (args) => {
        if (mode === 'node-stub') {
          return {
            loader: 'js',
            contents: 'export default { name: "NodeStubVueSfc" };',
          }
        }
        const source = await readFile(args.path, 'utf-8')
        const compiled = compileVueSingleFileComponent(args.path, source, sfcFs)
        return {
          loader: compiled.loader,
          contents: compiled.code,
          resolveDir: dirname(args.path),
        }
      })

      b.onResolve({ filter: /^(vue|@agent\/design-system)$/ }, (args) => ({
        path: args.path,
        namespace: 'kiriyama-ui-shim',
      }))

      b.onLoad({ filter: /.*/, namespace: 'kiriyama-ui-shim' }, (args) => {
        const names = args.path === 'vue' ? VUE_EXPORT_NAMES : DESIGN_SYSTEM_EXPORT_NAMES
        if (mode === 'node-stub') {
          const stubLines = [
            'const __noop = (v) => v ?? {};',
            ...names.map((name) => `export const ${name} = __noop;`),
            'export default {};',
          ]
          return {
            loader: 'js',
            contents: stubLines.join('\n'),
          }
        }

        const field = args.path === 'vue' ? 'vue' : 'designSystem'
        const lines = [
          `const __rt = globalThis[Symbol.for('@kiriyama-agent/plugin-tool/ui-runtime')];`,
          `if (!__rt || !__rt.${field}) {`,
          `  throw new Error('[plugin-tool] Host UI runtime (${args.path}) is not initialized.');`,
          `}`,
          `const __mod = __rt.${field};`,
          ...names.map((name) => `export const ${name} = __mod.${name};`),
          `export default __mod;`,
        ]
        return {
          loader: 'js',
          contents: lines.join('\n'),
        }
      })
    },
  }
}

function parseArgs(argv) {
  const args = {
    entry: '',
    out: '.dist',
    name: '',
    assets: '',
    zip: false,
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
    } else if (token === '--zip') {
      args.zip = true
    } else if (token === '--random-guid') {
      args.randomGuid = true
    } else if (!token.startsWith('-') && !args.entry) {
      args.entry = token
    }
  }

  if (!args.entry) {
    console.error(
      '用法: kiriyama-pack-plugin --entry <plugin.ts> [--out ./.dist] [--name <folderName>] [--assets <dir>] [--zip]'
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
      (('tools' in candidate && Array.isArray(candidate.tools)) ||
        ('uiExtensions' in candidate && Array.isArray(candidate.uiExtensions)))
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

const sdkAliases = {
  '@kiriyama-agent/plugin-tool/ui': sdkUiEntry,
  '@kiriyama-agent/plugin-tool': sdkEntry,
  '@kiriyama-agent/tool-sdk': sdkEntry,
}

async function main() {
  const options = parseArgs(process.argv.slice(2))
  const cwd = process.cwd()
  const entryPath = resolve(cwd, options.entry)

  if (!(await exists(entryPath))) {
    console.error(`[plugin-tool] 找不到插件入口文件: ${entryPath}`)
    process.exit(1)
  }

  const outBaseDir = resolve(cwd, options.out)
  const sfcFs = createSfcCompilerFs(dirname(entryPath))
  const assetSearchDirs = [
    ...(options.assets ? [resolve(cwd, options.assets)] : []),
    cwd,
    dirname(entryPath),
  ]

  // 1. 先打临时 CJS 包并加载，提取 definePlugin 产出的真实 manifest + tools + uiExtensions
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
      alias: sdkAliases,
      plugins: [createHostUiShimPlugin('node-stub', sfcFs)],
      outfile: inspectOutfile,
      logLevel: 'silent',
    })

    const loaded = require(inspectOutfile)
    plugin = extractDefinedPlugin(loaded)
    if (!plugin) {
      console.error(
        `[plugin-tool] 入口 ${entryPath} 未导出有效的 DefinedPlugin（需通过 definePlugin(...) 导出）。`
      )
      process.exit(1)
    }
  } finally {
    await rm(inspectDir, { recursive: true, force: true })
  }

  const rawManifest = plugin.manifest
  const runtime = rawManifest.runtime === 'browser' ? 'browser' : 'node'
  const platforms =
    Array.isArray(rawManifest.platforms) && rawManifest.platforms.length > 0
      ? rawManifest.platforms
      : runtime === 'node'
        ? ['desktop']
        : ['desktop', 'browser']
  const appIds =
    Array.isArray(rawManifest.appIds) && rawManifest.appIds.length > 0 ? rawManifest.appIds : ['*']

  if (runtime === 'node' && !platforms.includes('desktop')) {
    console.error('[plugin-tool] 契约错误: runtime="node" 插件必须包含 "desktop" 平台。')
    process.exit(1)
  }

  const folderName = sanitizeFolderName(options.name || rawManifest.id || basename(cwd))
  const pluginOutDir = join(outBaseDir, folderName)

  await rm(pluginOutDir, { recursive: true, force: true })
  await mkdir(pluginOutDir, { recursive: true })

  const hasTools = Array.isArray(rawManifest.tools) && rawManifest.tools.length > 0
  const hasUiExtensions =
    Array.isArray(rawManifest.uiExtensions) && rawManifest.uiExtensions.length > 0

  // 2. 按 runtime 打包运行时脚本
  const entryBundleRel = runtime === 'node' ? 'tools/index.cjs' : 'index.js'
  if (runtime === 'browser' || hasTools) {
    const entryBundleAbs = join(pluginOutDir, entryBundleRel)
    await mkdir(dirname(entryBundleAbs), { recursive: true })

    await build({
      entryPoints: [entryPath],
      bundle: true,
      platform: runtime === 'node' ? 'node' : 'browser',
      format: runtime === 'node' ? 'cjs' : 'esm',
      target: runtime === 'node' ? 'node20' : 'esnext',
      alias: sdkAliases,
      plugins: [createHostUiShimPlugin(runtime === 'node' ? 'node-stub' : 'browser-runtime', sfcFs)],
      outfile: entryBundleAbs,
      minify: false,
      sourcemap: false,
      logLevel: 'warning',
    })
  }

  const uiBundleRel = runtime === 'node' ? 'ui/index.js' : 'index.js'
  if (runtime === 'node' && hasUiExtensions) {
    const uiBundleAbs = join(pluginOutDir, uiBundleRel)
    await mkdir(dirname(uiBundleAbs), { recursive: true })
    await build({
      entryPoints: [entryPath],
      bundle: true,
      platform: 'browser',
      format: 'esm',
      target: 'esnext',
      alias: sdkAliases,
      plugins: [createHostUiShimPlugin('browser-runtime', sfcFs)],
      outfile: uiBundleAbs,
      minify: false,
      sourcemap: false,
      logLevel: 'warning',
    })
  }

  // 3. 构造并写入标准化 manifest.json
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

  const normalizedUiExtensions = (rawManifest.uiExtensions ?? []).map((ext) => {
    const entry = {
      id: ext.id,
      slot: ext.slot,
      file: uiBundleRel,
      order: typeof ext.order === 'number' ? ext.order : 0,
    }
    if (ext.platforms) entry.platforms = ext.platforms
    if (ext.appIds) entry.appIds = ext.appIds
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
    uiExtensions: normalizedUiExtensions,
  }

  const sdkManifestTs = resolve(sdkRoot, 'src/manifest.ts')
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
        console.error('[plugin-tool] manifest.json 契约校验失败:', parsed.error.issues)
        process.exit(1)
      }
    } finally {
      await rm(verifyDir, { recursive: true, force: true })
    }
  }

  await writeFile(
    join(pluginOutDir, 'manifest.json'),
    `${JSON.stringify(finalManifest, null, 2)}\n`,
    'utf-8'
  )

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

  let zipOutput = ''
  if (options.zip) {
    zipOutput = join(outBaseDir, `${folderName}-${finalManifest.version}.zip`)
    await createZipArchive(pluginOutDir, zipOutput)
  }

  console.error(
    `[plugin-tool] 打包成功: ${pluginOutDir}\n` +
      `  id:           ${finalManifest.id} (${finalManifest.version})\n` +
      `  guid:         ${finalManifest.guid}\n` +
      `  runtime:      ${finalManifest.runtime}\n` +
      `  platforms:    ${finalManifest.platforms.join(', ')}\n` +
      `  appIds:       ${finalManifest.appIds.join(', ')}\n` +
      `  dependencies: ${finalManifest.dependencies.length > 0 ? finalManifest.dependencies.map((d) => `${d.id} [${d.guid}]`).join(', ') : '(none)'}\n` +
      `  tools:        ${finalManifest.tools.length} (${finalManifest.tools.map((t) => t.name).join(', ') || 'none'})\n` +
      `  uiExtensions: ${finalManifest.uiExtensions.length} (${finalManifest.uiExtensions.map((u) => `${u.id}@${u.slot}`).join(', ') || 'none'})\n` +
      `  assets:       ${copiedAssets.length > 0 ? copiedAssets.join(', ') : '(none)'}` +
      (zipOutput ? `\n  zip:          ${zipOutput}` : '')
  )
}

main().catch((error) => {
  console.error('[plugin-tool] 打包失败:', error)
  process.exit(1)
})
