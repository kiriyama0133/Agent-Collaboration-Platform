import { unwrapMaf, type RemoteHostContext } from '@kiriyama-agent/remote-sdk'
import type { PagedDocumentsDto, RagDocumentDto, RagStatsDto } from './ragDocuments'

export const RAG_SEARCH_CAPABILITY_ID = 'com.kiriyama.rag.search'

export interface RagSearchHit {
  chunkId: string
  documentId: string
  documentName: string
  sourceLabel: string
  headingPath?: string | null
  content: string
  score: number
  chunkIndex: number
}

export interface RagSearchResponse {
  query: string
  embeddingModel: string
  dimensions: number
  elapsedMs: number
  hits: RagSearchHit[]
}

export interface RagSearchCapability {
  isReady(): boolean
  search(options: {
    query: string
    topK?: number
    minScore?: number
    documentIds?: string[]
  }): Promise<RagSearchResponse>
  listDocuments(options?: {
    query?: string
    page?: number
    pageSize?: number
  }): Promise<PagedDocumentsDto>
  getStats(): Promise<RagStatsDto>
}

export function registerRagSearchCapability(host: RemoteHostContext | null | undefined): () => void {
  if (!host?.ipc.maf?.isAvailable) {
    return () => {}
  }

  const maf = host.ipc.maf
  const capability: RagSearchCapability = {
    isReady: () => Boolean(maf.isAvailable),
    async search(options) {
      return unwrapMaf(
        await maf.invoke<RagSearchResponse>('Search.query', {
          query: options.query,
          topK: options.topK,
          minScore: options.minScore,
          documentIds: options.documentIds,
        })
      )
    },
    async listDocuments(options) {
      const res = unwrapMaf(
        await maf.invoke<PagedDocumentsDto>('Document.list', {
          status: 'ready',
          query: options?.query ?? '',
          page: options?.page ?? 1,
          pageSize: options?.pageSize ?? 50,
        })
      )
      return {
        ...res,
        items: res.items.filter((d: RagDocumentDto) => d.enabled),
      }
    },
    async getStats() {
      return unwrapMaf(await maf.invoke<RagStatsDto>('Document.getStats', {}))
    },
  }

  return host.registerCapability(RAG_SEARCH_CAPABILITY_ID, capability)
}
