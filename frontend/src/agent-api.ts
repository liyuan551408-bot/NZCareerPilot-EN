import { z } from 'zod'
import { request } from './api'
const id = z.string(),
  ref = id.nullable()
const thread = z.object({
  id,
  title: id,
  provider: id,
  model: id,
  revision: z.number(),
  updatedAt: id,
})
const target = z.object({
  jobId: ref,
  versionId: ref,
  reportId: ref,
  listingKey: ref.optional(),
})
export const step = z.object({
  tool: z.enum([
    'CareerAdvice',
    'SearchJobs',
    'DiscoverJobs',
    'FilterJobs',
    'RecommendNewJobs',
    'GetJobDetails',
    'SaveJob',
    'GetSavedJobs',
    'RecommendJobs',
    'AnalyzeJob',
    'MatchResume',
    'AnalyzeSkillGap',
    'SearchResumeKnowledge',
    'GenerateCoverLetter',
  ]),
  state: id,
  targets: target.array(),
})
const transcript = z.object({
  thread,
  turns: z.array(
    z.object({
      ordinal: z.number(),
      content: id,
      reply: id,
      actions: step.array(),
      createdAt: id,
    }),
  ),
})
export type Action = z.infer<typeof step>
export type Target = z.infer<typeof target>
export type Thread = z.infer<typeof thread>
export const agent = {
  list: () => request('agent/threads', thread.array()),
  read: (key: string) =>
    request('agent/threads/' + encodeURIComponent(key), transcript),
  send: (payload: {
    threadId: string | null
    revision: number
    message: string
    provider: string
    model: string
    memoryIds?: string[]
    jobId: string | null
    versionId: string | null
  }) =>
    request('agent/turns', transcript, 'POST', { ...payload, consent: true }),
  remove: (key: string) =>
    request('agent/threads/' + encodeURIComponent(key), z.boolean(), 'DELETE'),
}
