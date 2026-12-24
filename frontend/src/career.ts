import { useState, useEffect } from 'react'
import { z } from 'zod'
import { request } from './api'
const str = z.string(),
  num = z.number(),
  optional = str.nullable(),
  flag = z.boolean()
const pref = z.object({
  role: str,
  city: str,
  skills: str,
  mode: str,
  type: str,
  minimum: num.nullable(),
  maximum: num.nullable(),
  sponsorship: flag,
  days: num,
  confirmedOnly: flag,
})
const listing = z.object({
  key: str,
  title: str,
  company: str,
  location: str,
  mode: str,
  type: str,
  description: str,
  published: str,
  url: z.union([
    str.startsWith('https://jobs.ashbyhq.com/'),
    str.regex(/^\/opportunities\/[a-f0-9-]{36}$/i),
  ]),
  visa: str,
  salary: optional,
})
const ranked = z.object({
  job: listing,
  signals: str.array(),
  savedId: optional,
  similarity: num.nullable(),
})
const board = z.object({
  preferences: pref,
  results: ranked.array(),
  updated: str,
  failed: str.array(),
  provider: str,
  model: str,
  available: flag,
})
const round = z.object({
  topic: str,
  question: str,
  answer: optional,
  strength: optional,
  improve: optional,
  followUp: optional,
  model: optional,
})
const practice = z.object({
  id: str,
  jobId: str,
  started: str,
  revision: num,
  rounds: round.array(),
})
const plan = z.object({
  jobId: str,
  stage: str,
  updated: str,
  revision: num,
  steps: z.object({ name: str, delay: num, due: str, done: flag }).array(),
})
export type Preferences = z.infer<typeof pref>
export type Ranked = z.infer<typeof ranked>
export type Plan = z.infer<typeof plan>
export type Practice = z.infer<typeof practice>
type Share = { provider: string; model: string; consent: true }
export const career = {
  discover: () => request('career/discover', board),
  configure: (p: Preferences) => request('career/preferences', pref, 'PUT', p),
  save: (key: string) => request('career/discover/' + key, str, 'POST'),
  rank: (approval: Share, query: string, keys: string[]) =>
    request('career/semantic', ranked.array(), 'POST', {
      approval,
      query,
      keys,
    }),
  history: (job: string) => request('career/practice/' + job, practice.array()),
  start: (job: string, report: string) =>
    request(
      'career/practice/' +
        job +
        (report ? '?report=' + encodeURIComponent(report) : ''),
      practice,
      'POST',
    ),
  respond: (p: Practice, text: string, approval: Share | null) =>
    request('career/practice/' + p.id + '/answer', practice, 'POST', {
      text,
      approval,
      revision: p.revision,
    }),
  remove: (id: string) => request('career/practice/' + id, flag, 'DELETE'),
  plans: () => request('career/plans', plan.array()),
  change: (p: Plan, index: number, done: boolean, due: string) =>
    request('career/plans/' + p.jobId, plan, 'PATCH', {
      updated: p.updated,
      revision: p.revision,
      index,
      done,
      due,
    }),
}
export function day(value: string) {
  const d = new Date(value)
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000)
    .toISOString()
    .slice(0, 10)
}
export function useToday() {
  const [today, set] = useState(() => day(new Date().toISOString()))
  useEffect(() => {
    const timer = setInterval(() => set(day(new Date().toISOString())), 60000)
    return () => clearInterval(timer)
  }, [])
  return today
}
