// 端到端冒烟：本地起一个假的 OpenAI 兼容 SSE 服务，跑完「建会话 → 流式回合 → 落库 → 读回」。
// 库由模块自己开在临时目录里，和真实桌面端走同一条路径（Host.init → SqliteStore）。
// 只用于开发验证，不参与打包。
const http = require('node:http')
const fs = require('node:fs')
const os = require('node:os')
const path = require('node:path')

const maf = require('../dist/Maf.js')

const chunk = (delta, extra = {}) => ({
  id: 'chunk-1',
  object: 'chat.completion.chunk',
  created: 0,
  model: 'fake-model',
  choices: [{ index: 0, delta, finish_reason: null }],
  ...extra
})

function startFakeModel(reply) {
  const server = http.createServer((req, res) => {
    if (!req.url.endsWith('/chat/completions')) {
      res.writeHead(404).end()
      return
    }

    req.resume()
    res.writeHead(200, {
      'content-type': 'text/event-stream',
      'cache-control': 'no-cache',
      connection: 'keep-alive'
    })

    for (const piece of reply) {
      res.write(`data: ${JSON.stringify(chunk({ content: piece }))}\n\n`)
    }
    res.write(
      `data: ${JSON.stringify({ ...chunk({}), choices: [{ index: 0, delta: {}, finish_reason: 'stop' }] })}\n\n`
    )
    res.write('data: [DONE]\n\n')
    res.end()
  })

  return new Promise((resolve) => {
    server.listen(0, '127.0.0.1', () => resolve(server))
  })
}

const dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'maf-smoke-'))
const context = JSON.stringify({ __context: { dataDir } })

function parse(envelope, what) {
  const result = JSON.parse(envelope)
  if (!result.ok) throw new Error(`${what} 失败: ${result.error.code} ${result.error.message}`)
  return result.value
}

function dumpLogs() {
  const { entries } = JSON.parse(maf.Diagnostics.takeLogs('{}')).value
  for (const entry of entries) {
    if (entry.category === 'Chat') {
      console.log('  LOG', entry.level, '|', entry.message.split('\n')[0].slice(0, 220))
    }
  }
}

async function main() {
  const server = await startFakeModel(['你好', '，我是', '假模型。'])
  const port = server.address().port
  const failures = []

  const info = parse(maf.Host.init(context), 'init')
  console.log('init ->', info.version, info.database)

  parse(
    await maf.Settings.configureAi(
      JSON.stringify({ endpoint: `http://127.0.0.1:${port}/v1`, apiKey: 'test-key', modelId: 'fake-model' })
    ),
    'configureAi'
  )
  console.log('snapshot ->', JSON.stringify(JSON.parse(maf.Settings.snapshot()).value.ai))

  const created = parse(await maf.Conversations.create(JSON.stringify({ title: '冒烟会话' })), 'create')
  console.log('create ->', created.conversationId, created.title)

  const started = parse(
    await maf.Chat.start(JSON.stringify({ conversationId: created.conversationId, prompt: '你好，介绍一下自己' })),
    'start'
  )
  console.log('start ->', started.streamId)

  const events = []
  const deltas = []
  for (;;) {
    // 逐个拉取就是流式语义本身
    // eslint-disable-next-line no-await-in-loop
    const raw = await maf.Chat.next(JSON.stringify({ streamId: started.streamId }))
    if (raw === undefined) break

    const event = JSON.parse(raw)
    events.push(event)
    if (event.event === 'message_delta') deltas.push(event.content)
  }

  console.log('events ->', events.map((e) => e.event).join(','))
  console.log('answer ->', deltas.join(''))

  const messages = parse(
    await maf.Conversations.getMessages(JSON.stringify({ conversationId: created.conversationId })),
    'getMessages'
  )
  console.log('persisted ->', messages.map((m) => `${m.role}:${m.text}`).join(' | '))

  parse(await maf.Conversations.rename(JSON.stringify({ conversationId: created.conversationId, title: '改名后' })), 'rename')
  parse(await maf.Conversations.setPinned(JSON.stringify({ conversationId: created.conversationId, pinned: true })), 'setPinned')

  const listed = parse(await maf.Conversations.list(JSON.stringify({})), 'list')
  console.log('list ->', listed.map((c) => `${c.title}(pinned=${c.isPinned})`).join(', '))

  parse(await maf.Conversations.remove(JSON.stringify({ conversationId: created.conversationId })), 'remove')
  console.log('after remove ->', JSON.parse(await maf.Conversations.list('{}')).value.length)

  const missing = JSON.parse(await maf.Chat.start(JSON.stringify({ conversationId: '00000000-0000-0000-0000-000000000000', prompt: 'x' })))
  console.log('missing conversation ->', missing.ok, missing.error?.code)

  if (!deltas.join('').includes('假模型')) failures.push('回答内容为空或不匹配')
  if (!events.some((e) => e.event === 'turn_finished')) failures.push('缺少 turn_finished')
  if (!events.some((e) => e.event === 'conversations_changed')) failures.push('缺少 conversations_changed')
  if (messages.length !== 2) failures.push(`应落库 2 条消息，实际 ${messages.length}`)
  if (missing.ok) failures.push('不存在的会话应当失败')

  if (failures.length > 0) {
    console.log('\nlogs ->')
    dumpLogs()
    server.close()
    throw new Error('冒烟断言失败: ' + failures.join('; '))
  }

  server.close()
  console.log('\nSMOKE OK')
  // .NET 宿主里的后台线程不会自己退出，跑完直接结束进程
  process.exit(0)
}

main().catch((error) => {
  console.error('\nSMOKE FAILED:', error.message)
  process.exit(1)
})
