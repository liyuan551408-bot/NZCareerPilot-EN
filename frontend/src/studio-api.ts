import { z } from 'zod'
import { request } from './api'
import { step } from './agent-api'
const str = z.string(),
  num = z.number(),
  id = str.nullable()
const models = z.object({
  provider: str,
  model: str,
  generationModel: str,
  dimensions: num,
  available: z.boolean(),
})
const note = z.object({
  id: str,
  text: str,
  model: str,
  provider: str,
  dimensions: num,
  created: str,
  similarity: num.nullable(),
})
const work = z.object({ tool: str, position: num, query: str })
const mission = z.object({
  cycles: num,
  goal: str,
  model: str,
  provider: str,
  jobId: id,
  versionId: id,
  memoryIds: str.array().nullable(),
})
const record = z.object({
  agent: str,
  step: work,
  action: step,
  acknowledged: z.boolean(),
  guidance: id,
})
const review = z.object({ verdict: str, reason: str, repair: work.nullable() })
const run = z.object({
  id: str,
  state: str,
  revision: num,
  updated: str,
  data: z.object({
    request: mission,
    plan: work.array(),
    log: record.array(),
    reviews: review.array(),
    past: z
      .object({ finished: str, log: record.array(), reviews: review.array() })
      .array()
      .nullable(),
    nextAt: id,
    error: id,
  }),
})
export type Models = z.infer<typeof models>
export type Note = z.infer<typeof note>
export type Run = z.infer<typeof run>
export type Selection = { jobId: string | null; versionId: string | null }
function body(m: Models, text: string, extract = false) {
  return {
    text,
    provider: m.provider,
    model: extract ? m.generationModel : m.model,
    dimensions: m.dimensions,
    consent: true,
  }
}
export const studio = {
  models: () => request('agent/studio', models),
  notes: () => request('agent/memory', note.array()),
  recall: (m: Models, text: string) =>
    request('agent/memory/search', note.array(), 'POST', body(m, text)),
  extract: (m: Models, text: string) =>
    request('agent/memory/extract', str.array(), 'POST', body(m, text, true)),
  save: (m: Models, text: string) =>
    request('agent/memory', note, 'POST', body(m, text)),
  remove: (id: string) => request('agent/memory/' + id, z.boolean(), 'DELETE'),
  runs: () => request('agent/runs', run.array()),
  start: (input: z.infer<typeof mission>) =>
    request('agent/runs', run, 'POST', { ...input, consent: true }),
  control: (r: Run, action: string, selection: Selection) =>
    request(
      'agent/runs/' + r.id + (action === 'cancel' ? '/cancel' : ''),
      run,
      'POST',
      {
        revision: r.revision,
        action,
        ...selection,
      },
    ),
  delete: (id: string) => request('agent/runs/' + id, z.boolean(), 'DELETE'),
}
