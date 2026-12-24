import { z } from 'zod'
import { request } from './api'

const summary = z.object({
  id: z.string(),
  name: z.string(),
  latestVersion: z.number(),
  updatedAt: z.string(),
})
const entry = z.object({
  id: z.string(),
  number: z.number(),
  fileName: z.string(),
  createdAt: z.string(),
  reviewedAt: z.string().nullable(),
})
const fields = z.object({
  education: z.string(),
  experience: z.string(),
  projects: z.string(),
  skills: z.string(),
})
const details = entry.extend({
  ...fields.shape,
  resumeId: z.string(),
  originalText: z.string(),
})
export type Version = z.infer<typeof details>
export type Review = z.infer<typeof fields>
export const library = {
  availability: () =>
    request(
      'resume-versions/parsing',
      z.object({
        available: z.boolean(),
        provider: z.string(),
        model: z.string(),
      }),
    ),
  preview: (id: string, target: { provider: string; model: string }) =>
    request(
      'resume-versions/' + encodeURIComponent(id) + '/parsing',
      fields,
      'POST',
      { consent: true, provider: target.provider, model: target.model },
    ),
  list: () => request('resumes', summary.array()),
  history: (id: string) =>
    request('resumes/' + encodeURIComponent(id) + '/versions', entry.array()),
  version: (id: string) =>
    request('resume-versions/' + encodeURIComponent(id), details),
  upload: (file: File, id?: string) => {
    const form = new FormData()
    form.append('file', file)
    return request(
      id ? 'resumes/' + encodeURIComponent(id) + '/versions' : 'resumes',
      details,
      'POST',
      form,
    )
  },
  save: (id: string, review: Review) =>
    request('resume-versions/' + id + '/review', details, 'PUT', review),
  remove: (id: string) => request('resumes/' + id, z.undefined(), 'DELETE'),
}
