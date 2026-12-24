import { z } from 'zod'
import { request } from './api'
const models = z.object({
  provider: z.string(),
  model: z.string(),
  dimensions: z.number(),
  generationModel: z.string(),
  available: z.boolean(),
})
const chunk = z.object({
  sequence: z.number(),
  section: z.string(),
  source: z.string(),
  line: z.number(),
  start: z.number(),
  end: z.number(),
  text: z.string(),
})
const preview = z.object({ sourceHash: z.string(), chunks: chunk.array() })
const job = z.object({
  id: z.string(),
  status: z.enum(['Queued', 'Building', 'Ready', 'Failed', 'Cancelled']),
  total: z.number(),
  completed: z.number(),
  compatible: z.boolean(),
})
const state = z.object({
  latest: job.nullable(),
  activeId: z.string().nullable(),
})
const hits = z.object({ chunk, score: z.number() }).array()
const answer = z.object({
  text: z.string(),
  citations: z.number().array(),
  sources: hits,
})
export type Passage = z.infer<typeof chunk>
export type Action = 'build' | 'retry' | 'cancel' | 'remove' | 'search' | 'ask'
export const knowledge = (id: string) => {
  const path = 'resume-versions/' + encodeURIComponent(id) + '/'
  return {
    load: async () => {
      const [settings, content] = await Promise.all([
        request('knowledge/providers', models),
        request(path + 'chunks/preview', preview),
      ])
      return { settings, content }
    },
    status: () => request(path + 'knowledge', state),
    perform: async (
      action: Action,
      settings: z.infer<typeof models>,
      sourceHash: string,
      status: z.infer<typeof state>,
      question: string,
    ) => {
      const body = {
        provider: settings.provider,
        model: settings.model,
        dimensions: settings.dimensions,
        sourceHash,
        consent: true,
        indexId: status.activeId,
      }
      const jobPath = 'indexing-jobs/' + status.latest?.id + '/'
      switch (action) {
        case 'build':
          await request(path + 'indexing', z.string(), 'POST', {
            ...body,
            rebuild: !!status.latest,
          })
          break
        case 'retry':
          await request(jobPath + 'retry', z.number(), 'POST', body)
          break
        case 'cancel':
          await request(jobPath + 'cancel', z.number(), 'POST')
          break
        case 'remove':
          await request(path + 'knowledge', z.number(), 'DELETE')
          break
        case 'search':
          return {
            sources: await request(path + 'search', hits, 'POST', {
              ...body,
              question,
              topK: 5,
            }),
            text: '',
            citations: [] as number[],
          }
        case 'ask':
          return request(path + 'ask', answer, 'POST', {
            ...body,
            question,
            topK: 5,
            generationModel: settings.generationModel,
          })
      }
      return null
    },
  }
}
