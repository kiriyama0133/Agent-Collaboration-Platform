/**
 * 最小 ZIP 写入器（无依赖）。
 *
 * 只用浏览器原生的 `CompressionStream('deflate-raw')` —— zip 的 method 8 要的正是裸 deflate，
 * 拿不到就逐条退回 store（method 0），包照样能被系统解压，只是不省空间。
 * 不写 zip64：工作区是文本文件，单条与总量都远在 4 GB 以下，为它加一套分支不划算。
 */

export interface ZipEntry {
  /** zip 内的相对路径；以 `/` 结尾表示目录（显式条目用来保留空目录） */
  path: string
  data?: Uint8Array
}

const CRC_TABLE = (() => {
  const table = new Uint32Array(256)
  for (let index = 0; index < 256; index += 1) {
    let value = index
    for (let bit = 0; bit < 8; bit += 1) value = (value & 1) === 1 ? 0xedb88320 ^ (value >>> 1) : value >>> 1
    table[index] = value >>> 0
  }
  return table
})()

export function crc32(data: Uint8Array): number {
  let crc = 0xffffffff
  for (const byte of data) crc = CRC_TABLE[(crc ^ byte) & 0xff] ^ (crc >>> 8)
  return (crc ^ 0xffffffff) >>> 0
}

/** 裸 deflate；环境不支持或压缩失败都返回 null，由调用方决定退回 store */
async function deflateRaw(data: Uint8Array): Promise<Uint8Array | null> {
  if (typeof CompressionStream === 'undefined') return null

  try {
    const stream = new Blob([data]).stream().pipeThrough(new CompressionStream('deflate-raw'))
    return new Uint8Array(await new Response(stream).arrayBuffer())
  } catch {
    return null
  }
}

/** DOS 时间戳：1980 起算，秒只存 5 位（2 秒粒度） */
function dosDateTime(source: Date): { time: number; date: number } {
  const year = Math.max(source.getFullYear(), 1980)
  return {
    time: (source.getHours() << 11) | (source.getMinutes() << 5) | (source.getSeconds() >> 1),
    date: ((year - 1980) << 9) | ((source.getMonth() + 1) << 5) | source.getDate(),
  }
}

const LOCAL_HEADER = 30

/** 通用位 11：文件名按 UTF-8 编码，否则中文路径到 Windows 上会变乱码 */
const FLAG_UTF8 = 0x0800

function u16(value: number): Uint8Array {
  return new Uint8Array([value & 0xff, (value >>> 8) & 0xff])
}

function u32(value: number): Uint8Array {
  return new Uint8Array([value & 0xff, (value >>> 8) & 0xff, (value >>> 16) & 0xff, (value >>> 24) & 0xff])
}

function concat(parts: Uint8Array[]): Uint8Array {
  const total = parts.reduce((sum, part) => sum + part.length, 0)
  const output = new Uint8Array(total)
  let offset = 0
  for (const part of parts) {
    output.set(part, offset)
    offset += part.length
  }
  return output
}

export async function createZip(entries: ZipEntry[], now = new Date()): Promise<Blob> {
  const encoder = new TextEncoder()
  const { time, date } = dosDateTime(now)

  // 先并发压缩，再按顺序拼头部：偏移量必须按最终顺序累加，写的时候不能乱序
  const prepared = await Promise.all(
    entries.map(async (entry) => {
      const name = encoder.encode(entry.path)
      const raw = entry.data ?? new Uint8Array()
      const crc = crc32(raw)
      const compressed = entry.path.endsWith('/') || raw.length === 0 ? null : await deflateRaw(raw)

      // 压缩后反而更大就存原文：小文件上 deflate 的头部开销比省下来的还多
      if (compressed && compressed.length < raw.length) return { name, raw, method: 8, payload: compressed, crc }

      return { name, raw, method: 0, payload: raw, crc }
    })
  )

  const body: Uint8Array[] = []
  const central: Uint8Array[] = []
  let offset = 0

  for (const { name, raw, method, payload, crc } of prepared) {
    const header = concat([
      u32(0x04034b50),
      u16(20),
      u16(FLAG_UTF8),
      u16(method),
      u16(time),
      u16(date),
      u32(crc),
      u32(payload.length),
      u32(raw.length),
      u16(name.length),
      u16(0),
      name,
    ])

    body.push(header, payload)

    central.push(
      concat([
        u32(0x02014b50),
        u16(20),
        u16(20),
        u16(FLAG_UTF8),
        u16(method),
        u16(time),
        u16(date),
        u32(crc),
        u32(payload.length),
        u32(raw.length),
        u16(name.length),
        u16(0),
        u16(0),
        u16(0),
        u16(0),
        u32(0),
        u32(offset),
        name,
      ])
    )

    offset += LOCAL_HEADER + name.length + payload.length
  }

  const directory = concat(central)
  const footer = concat([
    u32(0x06054b50),
    u16(0),
    u16(0),
    u16(entries.length),
    u16(entries.length),
    u32(directory.length),
    u32(offset),
    u16(0),
  ])

  if (entries.length > 0xffff || offset + directory.length > 0xffffffff) {
    throw new Error('工作区太大，超出了 zip 在不分卷模式下的上限')
  }

  return new Blob([...body, directory, footer], { type: 'application/zip' })
}
