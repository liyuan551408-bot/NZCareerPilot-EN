import { z } from 'zod'
import { request, client } from './api'
const s = z.string(),
  n = z.number()
const company = z.object({
  id: s,
  name: s,
  website: s,
  contact: s,
  status: s,
  reason: s,
  revision: n,
})
const vacancy = z.object({
  id: s,
  company: s,
  companyId: s,
  title: s,
  location: s,
  description: s,
  mode: s,
  type: s,
  status: s,
  reason: s,
  revision: n,
  updated: s,
})
const sent = z.object({
  id: s,
  openingId: s,
  status: s,
  revision: n,
  updated: s,
})
const candidate = sent.extend({ name: s, email: s, message: s, resume: s })
const receipt = sent.extend({ title: s, company: s })
const employer = z.object({
  company: company.nullable(),
  openings: vacancy.array(),
  candidates: candidate.array(),
})
const admin = z.object({
  companies: company.array(),
  openings: vacancy.array(),
  events: z
    .object({
      id: s,
      actor: s,
      subject: s,
      kind: s,
      name: s,
      action: s,
      reason: s,
      created: s,
    })
    .array(),
})
export type Company = z.infer<typeof company>
export type Vacancy = z.infer<typeof vacancy>
export type Candidate = z.infer<typeof candidate>
type Enrol = Pick<Company, 'name' | 'contact' | 'website' | 'revision'>
type Draft = Pick<
  Vacancy,
  'title' | 'location' | 'description' | 'mode' | 'type'
>
export type Pitch = Pick<Candidate, 'name' | 'email' | 'message' | 'resume'>
export const portal = {
  employer: () => request('portal/employer', employer),
  register: (data: Enrol) => request('portal/employer', company, 'POST', data),
  create: (data: Draft) => request('portal/employer/jobs', s, 'POST', data),
  close: (v: Vacancy) =>
    request(
      'portal/employer/jobs/' + v.id + '/close?revision=' + v.revision,
      z.boolean(),
      'POST',
    ),
  change: (c: Candidate, status: string) =>
    request('portal/employer/applications/' + c.id, z.boolean(), 'POST', {
      status,
      revision: c.revision,
    }),
  admin: () => request('portal/admin', admin),
  review: (
    kind: 'company' | 'opening',
    row: Company | Vacancy,
    status: string,
    reason: string,
  ) =>
    request('portal/admin/' + kind + '/' + row.id, z.boolean(), 'POST', {
      status,
      revision: row.revision,
      reason,
    }),
  get: (id: string) =>
    request('portal/jobs/' + encodeURIComponent(id), vacancy),
  send: (v: Vacancy, data: Pitch) =>
    request('portal/jobs/' + v.id + '/apply', s, 'POST', {
      ...data,
      revision: v.revision,
      consent: true,
    }),
  mine: () => request('portal/applications', receipt.array()),
  withdraw: (row: z.infer<typeof receipt>) =>
    request(
      'portal/applications/' + row.id + '/withdraw?revision=' + row.revision,
      z.boolean(),
      'POST',
    ),
}
export function refreshPortal() {
  void client.invalidateQueries({ queryKey: ['discover'] })
  return client.invalidateQueries({ queryKey: ['portal'] })
}
