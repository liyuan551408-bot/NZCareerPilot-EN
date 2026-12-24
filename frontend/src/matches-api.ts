import { z } from 'zod'
import { request } from './api'
const str = z.string(),
  num = z.number(),
  flag = z.boolean().nullable()
const rights = z.object({
  rightsToWork: flag,
  sponsorship: flag,
  limitedHours: flag,
  updatedAt: str.nullable(),
})
export type Rights = z.infer<typeof rights>
export const auth = z.object({
  consentGiven: z.boolean(),
  versionId: str,
  indexId: str,
  sourceHash: str,
  jobHash: str,
  profileHash: str,
  provider: str,
  model: str,
  generationModel: str,
  dimensions: num,
})
const chunk = z.object({
  sequence: num,
  section: str,
  source: str,
  line: num,
  start: num,
  end: num,
  text: str,
})
const preview = z.object({
  authorization: auth,
  job: z.object({ title: str, company: str, location: str, description: str }),
  version: num,
  passages: chunk.array(),
})
const summary = z.object({
  id: str,
  jobId: str,
  title: str,
  version: num,
  status: str,
  createdAt: str,
  score: num.nullable(),
  recommendation: str.nullable(),
})
const result = z.object({
  job: z.object({
    title: str,
    company: str,
    location: str,
    jobType: str,
    requirements: z.array(
      z.object({
        id: num,
        kind: str,
        term: str,
        quote: str,
        offset: num,
        required: z.boolean(),
      }),
    ),
  }),
  dimensions: z.array(
    z.object({ name: str, weight: num, score: num.nullable() }),
  ),
  score: num.nullable(),
  eligibility: str,
  decisions: z.array(
    z.object({
      requirement: num,
      status: str,
      reason: str,
      evidence: z.object({ chunk, score: num }).nullable(),
    }),
  ),
  gaps: z.array(
    z.object({
      requirement: num,
      priority: str,
      action: str,
      steps: str.array(),
    }),
  ),
  advice: z.object({
    recommendation: str,
    improvements: str.array(),
    questions: str.array(),
    projects: num.array(),
  }),
  rules: z.object({
    scoringVersion: str,
    requiredSkillWeight: num,
    partial: num,
    transferable: num,
  }),
})
const report = summary.omit({ score: true, recommendation: true }).extend({
  authorization: auth,
  finishedAt: str.nullable(),
  error: str.nullable(),
  result: result.nullable(),
})
const letter = z.object({
  id: str,
  content: str,
  citations: num.array(),
  updatedAt: str,
})
export type Report = z.infer<typeof report>
export type Summary = z.infer<typeof summary>
export type Result = z.infer<typeof result>
export type Letter = z.infer<typeof letter>
export const running = (status?: string) =>
  ['Queued', 'Parsing', 'Retrieving', 'Evaluating', 'Scoring'].includes(
    status ?? '',
  )
export const matches = {
  analysisPreview: (id: string) =>
    request(
      'jobs/' + id + '/analysis/preview',
      preview.pick({ job: true, authorization: true }),
    ),
  analysis: (id: string, consent?: z.infer<typeof auth>) =>
    request(
      'jobs/' + id + '/analysis',
      result.shape.job,
      consent ? 'POST' : 'GET',
      consent ? { ...consent, consentGiven: true } : undefined,
    ),
  rights: () => request('profile/work-eligibility', rights),
  save: (p: Rights) => request('profile/work-eligibility', rights, 'PUT', p),
  recommended: () => request('matches/recommended-jobs', summary.array()),
  history: (job: string) =>
    request('jobs/' + job + '/matches', summary.array()),
  preview: (job: string, versionId: string) =>
    request('jobs/' + job + '/matches/preview', preview, 'POST', { versionId }),
  start: (job: string, a: z.infer<typeof auth>) =>
    request('jobs/' + job + '/matches', str, 'POST', {
      ...a,
      consentGiven: true,
    }),
  get: (id: string) => request('matches/' + id, report),
  cancel: (id: string) => request('matches/' + id + '/cancel', num, 'POST'),
  remove: (id: string) => request('matches/' + id, num, 'DELETE'),
  letters: (id: string) =>
    request('matches/' + id + '/cover-letters', letter.array()),
  generate: (r: Report) =>
    request('matches/' + r.id + '/cover-letters', letter, 'POST', {
      ...r.authorization,
      letterFor: r.id,
      consentGiven: true,
    }),
  edit: (id: string, content: string) =>
    request('cover-letters/' + id, num, 'PUT', { content }),
  deleteLetter: (id: string) => request('cover-letters/' + id, num, 'DELETE'),
}
