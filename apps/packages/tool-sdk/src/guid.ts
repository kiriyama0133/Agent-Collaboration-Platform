/**
 * 纯 JS RFC 4122 UUIDv5 生成器（零平台依赖，Browser 与 Node 结果完全一致）。
 *
 * 用于为插件生成确定性 GUID：
 * - 同一 `id@version` 每次打包生成相同 GUID，保证下游插件 `dependencies[].guid` 引用可复现；
 * - 不同 `id` 或不同 `version` 必然产生不同 GUID，防止插件引用错误或版本错配。
 */

const KIRIYAMA_PLUGIN_NAMESPACE = new Uint8Array([
  0x6b, 0x69, 0x72, 0x69, 0x79, 0x61, 0x6d, 0x61, 0x2d, 0x70, 0x6c, 0x75, 0x67, 0x69, 0x6e, 0x73,
])

function rotl(value: number, bits: number): number {
  return (value << bits) | (value >>> (32 - bits))
}

function sha1(input: Uint8Array): Uint8Array {
  const bitLen = input.length * 8
  const paddedLen = Math.ceil((input.length + 9) / 64) * 64
  const padded = new Uint8Array(paddedLen)
  padded.set(input)
  padded[input.length] = 0x80

  const view = new DataView(padded.buffer)
  view.setUint32(paddedLen - 8, Math.floor(bitLen / 0x1_0000_0000), false)
  view.setUint32(paddedLen - 4, bitLen >>> 0, false)

  let h0 = 0x67452301
  let h1 = 0xefcdab89
  let h2 = 0x98badcfe
  let h3 = 0x10325476
  let h4 = 0xc3d2e1f0

  const w = new Uint32Array(80)

  for (let offset = 0; offset < paddedLen; offset += 64) {
    for (let i = 0; i < 16; i += 1) {
      w[i] = view.getUint32(offset + i * 4, false)
    }
    for (let i = 16; i < 80; i += 1) {
      w[i] = rotl(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1) >>> 0
    }

    let a = h0
    let b = h1
    let c = h2
    let d = h3
    let e = h4

    for (let i = 0; i < 80; i += 1) {
      let f = 0
      let k = 0
      if (i < 20) {
        f = (b & c) | (~b & d)
        k = 0x5a827999
      } else if (i < 40) {
        f = b ^ c ^ d
        k = 0x6ed9eba1
      } else if (i < 60) {
        f = (b & c) | (b & d) | (c & d)
        k = 0x8f1bbcdc
      } else {
        f = b ^ c ^ d
        k = 0xca62c1d6
      }

      const temp = (rotl(a, 5) + f + e + k + w[i]) >>> 0
      e = d
      d = c
      c = rotl(b, 30) >>> 0
      b = a
      a = temp
    }

    h0 = (h0 + a) >>> 0
    h1 = (h1 + b) >>> 0
    h2 = (h2 + c) >>> 0
    h3 = (h3 + d) >>> 0
    h4 = (h4 + e) >>> 0
  }

  const out = new Uint8Array(20)
  const outView = new DataView(out.buffer)
  outView.setUint32(0, h0, false)
  outView.setUint32(4, h1, false)
  outView.setUint32(8, h2, false)
  outView.setUint32(12, h3, false)
  outView.setUint32(16, h4, false)
  return out
}

function toHex(byte: number): string {
  return byte.toString(16).padStart(2, '0')
}

/**
 * 基于插件 `id` 与 `version` 生成确定性 RFC 4122 UUIDv5。
 */
export function generatePluginGuid(id: string, version: string): string {
  const nameBytes = new TextEncoder().encode(`${id.trim()}@${version.trim()}`)
  const combined = new Uint8Array(KIRIYAMA_PLUGIN_NAMESPACE.length + nameBytes.length)
  combined.set(KIRIYAMA_PLUGIN_NAMESPACE, 0)
  combined.set(nameBytes, KIRIYAMA_PLUGIN_NAMESPACE.length)

  const digest = sha1(combined).slice(0, 16)
  // RFC 4122 version 5 (0101) & variant (10xx)
  digest[6] = (digest[6] & 0x0f) | 0x50
  digest[8] = (digest[8] & 0x3f) | 0x80

  const hex = Array.from(digest, toHex).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20, 32)}`
}
