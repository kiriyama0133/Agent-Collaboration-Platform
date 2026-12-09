/*
 * 桌面宿主桥。
 *
 * 这是 Avalonia 壳与 Web 界面之间唯一的接缝：把宿主的一条 JSON-RPC 通道
 * （`window.invokeCSharpAction` 出去、`window.__hostBridgeResolve` 回来）
 * 铺成前端认识的 `window.agentBridge` 形状。
 *
 * 为什么必须放在 `index.html` 的最前面：
 * `@agent/platform` 的 `detectRuntime()` 会缓存第一次判定的结果，而它只看
 * `window.agentBridge` 在不在。晚一步注入，整个前端就会永久判定成「纯 Web」，
 * 之后所有磁盘能力都退化成 OPFS。
 *
 * 为什么 Electron 时代不需要这个文件：
 * Electron 的 preload 在页面脚本之前就执行完了，天生满足时序。这里没有 preload 了，
 * 时序只能靠「第一个 script」来保证。用 `invokeCSharpAction` 是否存在作为开关，
 * 所以在浏览器里打开同一个页面不会误激活。
 */
(function () {
  if (typeof window === 'undefined') return
  if (typeof window.invokeCSharpAction !== 'function') return
  if (window.agentBridge) return

  let nextId = 1
  const pending = new Map()
  const shellListeners = new Set()
  const windowStateListeners = new Set()

  function parse(raw) {
    if (typeof raw !== 'string') return raw
    try {
      return JSON.parse(raw)
    } catch {
      return null
    }
  }

  /** 把宿主回包分发给等待中的 Promise。C# 侧保证 id 原样带回。 */
  window.__hostBridgeResolve = function (raw) {
    const message = parse(raw)
    if (!message || message.id == null) return

    const entry = pending.get(message.id)
    if (!entry) return
    pending.delete(message.id)

    if (message.ok) {
      entry.resolve(message.value)
      return
    }

    const error = new Error((message.error && message.error.message) || '宿主调用失败')
    // code 是前端唯一该分支的字段，必须带出去（fs 的 FileSystemError 靠它分流）
    error.code = (message.error && message.error.code) || 'unknown'
    entry.reject(error)
  }

  /** 宿主主动推送：目前只有命令执行的流式输出用。 */
  window.__hostBridgeEmit = function (raw) {
    const event = parse(raw)
    if (!event) return

    if (event.sessionId && event.stream) {
      shellListeners.forEach(function (listener) {
        try {
          listener(event)
        } catch (error) {
          // 一个监听器抛错不该影响其它监听器
          console.error('[host-bridge] shell 监听器异常', error)
        }
      })
    }
  }

  function invoke(method, params) {
    return new Promise(function (resolve, reject) {
      const id = nextId++
      pending.set(id, { resolve: resolve, reject: reject })

      try {
        window.invokeCSharpAction(
          JSON.stringify({ id: id, method: method, params: params == null ? null : params })
        )
      } catch (error) {
        pending.delete(id)
        reject(error)
      }
    })
  }

  /**
   * 把「桥抛错」翻成协议里那种 `{ ok, value | error }` 结果。
   *
   * fs / projects / shell 的接口形状就是结果对象而不是抛出：`@agent/fs` 的
   * `bridgeFileSystem` 直接读 `result.ok`，它不会去 catch——抛出去就成了未捕获异常。
   */
  function asResult(method, params) {
    return invoke(method, params).then(
      function (value) {
        return { ok: true, value: value }
      },
      function (error) {
        return {
          ok: false,
          error: {
            code: error && error.code ? error.code : 'unknown',
            message: (error && error.message) || String(error),
          },
        }
      }
    )
  }

  function noop() {}

  /*
   * 把页面侧的未捕获错误转给宿主。
   *
   * WebView 没有可打开的控制台，`type="module"` 的加载失败也不会显示在任何地方——
   * 表现为窗口一片空白且宿主日志干净，排查只能靠猜。这条通道让失败至少有一条线索。
   * 上报本身失败要静默：它不能成为新的错误来源。
   */
  function report(message, detail) {
    invoke('host.log', { level: 'error', message: String(message), detail: String(detail || '') }).catch(noop)
  }

  /*
   * 别让 WebView 用默认行为处理「掉到窗口里的文件」。
   *
   * WebKit 收到文件拖放却没人 preventDefault 时，会直接导航到 file:// ——
   * 整个界面被替换成文件内容，看起来像应用崩了。安装区自己会 preventDefault，
   * 这里只是兜住落在别处的那一下（侧边栏、留白）。
   * 用冒泡阶段的 document 监听，元素自己的拖放逻辑仍然先跑。
   */
  document.addEventListener('dragover', function (event) {
    event.preventDefault()
  })

  document.addEventListener('drop', function (event) {
    event.preventDefault()
  })

  window.addEventListener('error', function (event) {
    report(event.message || 'script error', (event.filename || '') + ':' + (event.lineno || 0))
  })

  window.addEventListener('unhandledrejection', function (event) {
    const reason = event.reason
    report(
      reason && reason.message ? reason.message : 'unhandledrejection',
      reason && reason.stack ? reason.stack : String(reason)
    )
  })

  /**
   * 拖入文件的真实路径。
   *
   * 沙箱里的 File 只有内容和名字，没有路径。宿主在原生 drop 事件里把路径按文件名
   * 先缓存下来，这里再按名字问回去；宿主没拿到就返回 null，调用方降级为上传内容。
   * 只传名字是刻意的：`File` 本身没法过 JSON。
   */
  function resolveLocalPath(file) {
    if (!file || typeof file.name !== 'string') return Promise.resolve(null)

    return invoke('host.resolveLocalPath', { name: file.name }).then(
      function (value) {
        return typeof value === 'string' && value !== '' ? value : null
      },
      function () {
        return null
      }
    )
  }

  function detectPlatform() {
    const ua = navigator.userAgent || ''
    if (/Windows/i.test(ua)) return 'win32'
    if (/Mac OS X|Macintosh/i.test(ua)) return 'darwin'
    return 'linux'
  }

  /**
   * 尚未实现的能力统一显式拒绝。
   *
   * 目前只剩设计工具的本地文件读写（fig 文件、manifest）走这条路——它们原先依赖
   * Electron 主进程的文件锁，还没移植到 Avalonia 宿主。显式拒绝而不是静默返回空，
   * 是为了让「设计稿保存不了」立刻暴露，而不是等用户以为存上了。
   */
  function notImplemented(method) {
    return function () {
      return Promise.reject(new Error('能力 "' + method + '" 在当前 Avalonia 宿主中尚未实现'))
    }
  }

  /**
   * 安装类方法统一把「桥抛错」翻成 `{ ok, error }`。
   *
   * 契约里 `installFromPath` 的返回类型是结果对象而不是异常：调用方会直接读
   * `result.ok` 渲染提示。让错误冒成未捕获的 rejection，等于把一次可预期的
   * 「这个包不合格」变成 UI 上的一片空白。
   */
  function installResult(method, params) {
    return invoke(method, params).then(
      function (value) {
        return value
      },
      function (error) {
        return { ok: false, error: (error && error.message) || '安装失败' }
      }
    )
  }

  function listOrEmpty(method, params) {
    return invoke(method, params).then(
      function (value) {
        return Array.isArray(value) ? value : []
      },
      function () {
        return []
      }
    )
  }

  function orNull(method, params) {
    return invoke(method, params).catch(function () {
      return null
    })
  }

  function orFalse(method, params) {
    return invoke(method, params).catch(function () {
      return false
    })
  }

  window.agentBridge = {
    /** 宿主自述，用于能力协商——「有桌面桥」不等于「能跑原生插件」 */
    hostInfo: {
      kind: 'avalonia',
      nativePluginHost: 'dotnet',
    },

    /**
     * 与具体领域无关的宿主能力。
     *
     * `pickDirectory` 是拖放之外的替代入口：拿不到拖拽路径时（WebView 里的 File
     * 不带路径），用户仍然可以自己指一个安装包文件夹。
     */
    host: {
      pickDirectory: function (title) {
        return orNull('host.pickDirectory', { title: title || '' })
      },
      /** 页面日志落到宿主 stderr：WebView 没有控制台，这是唯一能带出诊断的地方 */
      log: function (level, message, detail) {
        invoke('host.log', {
          level: level || 'info',
          message: String(message || ''),
          detail: String(detail || ''),
        }).catch(noop)
      },
    },

    fs: function (request) {
      return asResult('fs', request)
    },

    projects: function (request) {
      return asResult('projects', request)
    },

    shell: Object.assign(
      function (request) {
        return asResult('shell', request)
      },
      {
        onOutput: function (listener) {
          shellListeners.add(listener)
          return function () {
            shellListeners.delete(listener)
          }
        },
      }
    ),

    settings: {
      get: function () {
        return invoke('settings.get')
      },
      update: function (patch) {
        return invoke('settings.update', patch)
      },
    },

    window: {
      platform: detectPlatform(),
      minimize: function () {
        invoke('window.minimize').catch(noop)
      },
      toggleMaximize: function () {
        invoke('window.toggleMaximize')
          .then(function () {
            return invoke('window.state')
          })
          .then(function (state) {
            windowStateListeners.forEach(function (listener) {
              try {
                listener(state)
              } catch (error) {
                console.error('[host-bridge] 窗口状态监听器异常', error)
              }
            })

            return null
          })
          .catch(noop)
      },
      close: function () {
        invoke('window.close').catch(noop)
      },
      getState: function () {
        return invoke('window.state')
      },
      onStateChange: function (listener) {
        windowStateListeners.add(listener)
        return function () {
          windowStateListeners.delete(listener)
        }
      },
      /**
       * 把当前主题报给宿主。原生顶栏的颜色全靠这条通道——
       * 设计系统在这里（MD3 的 CSS 变量），宿主只是镜像，不复制一份常量。
       */
      setTheme: function (theme) {
        return invoke('window.setTheme', theme).catch(noop)
      },
    },

    plugins: {
      list: function () {
        return listOrEmpty('plugins.list')
      },
      installFromPath: function (sourcePath) {
        return installResult('plugins.installFromPath', { sourcePath: sourcePath })
      },
      /**
       * 内容上传安装：页面把读到的字节端上去，宿主落成暂存目录再装。
       * 这是「Window 里拿不到文件路径」时的主路径，不是兜底开关。
       */
      installFromUpload: function (pkg) {
        return installResult('plugins.installFromUpload', {
          name: pkg && pkg.name ? pkg.name : '',
          entries: pkg && pkg.entries ? pkg.entries : [],
        })
      },
      uninstall: function (pluginId) {
        return orFalse('plugins.uninstall', { pluginId: pluginId })
      },
      setEnabled: function (pluginId, enabled) {
        return orNull('plugins.setEnabled', { pluginId: pluginId, enabled: !!enabled })
      },
      updateConfig: function (pluginId, config) {
        return orNull('plugins.updateConfig', { pluginId: pluginId, config: config || {} })
      },
      readSkill: function (pluginId, skillName) {
        return orNull('plugins.readSkill', { pluginId: pluginId, skillName: skillName })
      },
      invokeTool: function (pluginId, toolName, args, workspaceDir) {
        return invoke('plugins.invokeTool', {
          pluginId: pluginId,
          toolName: toolName,
          args: args || {},
          workspaceDir: workspaceDir || null,
        })
      },
      readScript: function (pluginId, relativePath) {
        return orNull('plugins.readScript', { pluginId: pluginId, relativePath: relativePath })
      },
      resolveLocalPath: resolveLocalPath,
    },

    remoteApps: {
      list: function () {
        return listOrEmpty('remoteApps.list')
      },
      installFromPath: function (sourcePath) {
        return installResult('remoteApps.installFromPath', { sourcePath: sourcePath })
      },
      installFromUpload: function (pkg) {
        return installResult('remoteApps.installFromUpload', {
          name: pkg && pkg.name ? pkg.name : '',
          entries: pkg && pkg.entries ? pkg.entries : [],
        })
      },
      installFromUrl: function (downloadUrl, expectedSha256) {
        return installResult('remoteApps.installFromUrl', {
          downloadUrl: downloadUrl,
          expectedSha256: expectedSha256 || null,
        })
      },
      rollback: function (appId) {
        return installResult('remoteApps.rollback', { appId: appId })
      },
      setEnabled: function (appId, enabled) {
        return orNull('remoteApps.setEnabled', { appId: appId, enabled: !!enabled })
      },
      uninstall: function (appId) {
        return orFalse('remoteApps.uninstall', { appId: appId })
      },
      readReadme: function (appId) {
        return orNull('remoteApps.readReadme', { appId: appId })
      },
      checkUpdates: function (registryUrl) {
        return listOrEmpty('remoteApps.checkUpdates', { registryUrl: registryUrl })
      },
      readPrivateFile: function (appId, relativePath) {
        return orNull('remoteApps.readPrivateFile', { appId: appId, relativePath: relativePath })
      },
      writePrivateFile: function (appId, relativePath, content) {
        return invoke('remoteApps.writePrivateFile', {
          appId: appId,
          relativePath: relativePath,
          content: content,
        }).then(function () {
          return null
        })
      },
      pickPath: function (appId, options) {
        return orNull('remoteApps.pickPath', { appId: appId, options: options || null })
      },
      openExternal: function (appId, url) {
        return invoke('remoteApps.openExternal', { appId: appId, url: url }).then(function () {
          return null
        })
      },
      resolveLocalPath: resolveLocalPath,
    },

    /**
     * 权限账本。
     *
     * `revoke` 的语义是「回到未询问」，所以设置页撤销后会再次弹确认框——
     * 这和 `denied`（用户明确拒绝的终态）是两件事，不要合并。
     */
    permissions: {
      list: function () {
        return invoke('permissions.list').catch(function () {
          return {}
        })
      },
      revoke: function (subject) {
        return invoke('permissions.revoke', { subject: subject }).then(function () {
          return null
        })
      },
      request: function (request) {
        return invoke('permissions.request', request || {}).then(
          function (value) {
            return !!(value && value.granted)
          },
          function () {
            return false
          }
        )
      },
    },

    design: {
      loadManifest: function () {
        return Promise.resolve(null)
      },
      saveManifest: notImplemented('design.saveManifest'),
      readFig: function () {
        return Promise.resolve(null)
      },
      writeFig: notImplemented('design.writeFig'),
      deleteFig: notImplemented('design.deleteFig'),
    },

    resolveLocalPath: resolveLocalPath,
  }

  /**
   * 读当前主题。
   *
   * 颜色一律从 CSS 变量现读，不在 JS 里写死：`.dark` 类是设计系统切主题的唯一开关，
   * 变量值才是真相。宿主顶栏拿到的就是 WebView 正在用的那几个色，
   * 所以窗口 chrome 和页面内容永远同一套配色。
   */
  function readTheme() {
    const root = document.documentElement
    const computed = getComputedStyle(root)

    const value = function (name, fallback) {
      const raw = (computed.getPropertyValue(name) || '').trim()
      return raw || fallback
    }

    return {
      dark: root.classList.contains('dark'),
      surface: value('--md-sys-color-surface', '#141218'),
      onSurface: value('--md-sys-color-on-surface', '#e6e0e9'),
      card: value('--md-sys-color-surface-container-low', '#1d1b20'),
      outline: value('--md-sys-color-outline-variant', '#49454f'),
    }
  }

  let lastTheme = ''

  function pushTheme() {
    const theme = readTheme()
    const key = theme.dark + theme.surface + theme.card + theme.onSurface + theme.outline
    if (key === lastTheme) return

    lastTheme = key
    window.agentBridge.window.setTheme(theme)
  }

  /**
   * 订阅主题变化。
   *
   * 两条路都接：`class`/`style` 变了（应用内切换）走 MutationObserver，
   * 系统外观变了（跟随 prefers-color-scheme）走媒体查询。前端的主题切换
   * 以后可能加别的开关方式，MutationObserver 对它们全都成立。
   */
  function watchTheme() {
    if (typeof MutationObserver === 'function') {
      new MutationObserver(pushTheme).observe(document.documentElement, {
        attributes: true,
        attributeFilter: ['class', 'style', 'data-theme'],
      })
    }

    if (typeof matchMedia === 'function') {
      matchMedia('(prefers-color-scheme: dark)').addEventListener('change', pushTheme)
    }

    // 首帧：等 Vue 挂载、样式表生效之后再读，否则拿到的是未定义的空值
    requestAnimationFrame(function () {
      requestAnimationFrame(pushTheme)
    })
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', watchTheme)
  } else {
    watchTheme()
  }

  console.info('[host-bridge] Avalonia 宿主桥已就绪')
})()

