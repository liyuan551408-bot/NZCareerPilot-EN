import { QueryClient, useQuery } from '@tanstack/react-query'
import { useSyncExternalStore } from 'react'
import { z } from 'zod'

export const client = new QueryClient({
  defaultOptions: { queries: { retry: 1, staleTime: 30000 } },
})
export const stages = [
  'Saved',
  'Applied',
  'Interview',
  'Offer',
  'Rejected',
  'Withdrawn',
] as const
export type Stage = (typeof stages)[number]
const account = z.object({
  id: z.string(),
  email: z.string(),
  displayName: z.string().nullable(),
  isAdmin: z.boolean().optional(),
  workspace: z.enum(['Admin', 'Employer', 'Seeker']).optional(),
  employerRegistration: z.boolean().optional(),
})
const job = z.object({
  sourceUrl: z.string().nullable().optional(),
  id: z.string(),
  title: z.string(),
  company: z.string(),
  location: z.string(),
  description: z.string(),
  salaryMin: z.number().nullable(),
  salaryMax: z.number().nullable(),
  createdAt: z.string(),
  sourceType: z.string(),
})
export type Job = z.infer<typeof job>
export type Draft = Omit<Job, 'id' | 'sourceType' | 'createdAt'>
const application = z.object({
  jobId: z.string(),
  status: z.enum(stages),
  updatedAt: z.string(),
})
const activity = application
  .omit({ updatedAt: true })
  .extend({ id: z.string(), occurredAt: z.string() })
const session = z.object({
  accessToken: z.string(),
  refreshToken: z.string(),
  expiresIn: z.number(),
})
let current: z.infer<typeof session> | null = null
let expires = 0
const listeners = new Set<() => void>()
function subscribe(fn: () => void) {
  listeners.add(fn)
  return () => {
    listeners.delete(fn)
  }
}
export function useSignedIn() {
  return useSyncExternalStore(subscribe, () => !!current)
}
let generation = 0
export function signOut() {
  current = null
  generation++
  refreshing = null
  client.clear()
  listeners.forEach((fn) => fn())
}
function setSession(value: z.infer<typeof session>) {
  current = value
  expires = Date.now() + value.expiresIn * 1000
  listeners.forEach((fn) => fn())
}

class HttpError extends Error {
  constructor(publicCode: number, message: string) {
    super(message)
    this.code = publicCode
  }
  readonly code: number
}
async function send<T>(
  path: string,
  schema: z.ZodType<T>,
  method = 'GET',
  body?: unknown,
  token?: string,
) {
  const response = await fetch('/api/v1/' + path, {
    method,
    headers: {
      ...(body && !(body instanceof FormData)
        ? { 'Content-Type': 'application/json' }
        : {}),
      ...(token ? { Authorization: 'Bearer ' + token } : {}),
    },
    body:
      body instanceof FormData ? body : body ? JSON.stringify(body) : undefined,
    signal: AbortSignal.timeout(
      path.endsWith('/ask') ||
        path.endsWith('/cover-letters') ||
        path === 'agent/turns' ||
        path.startsWith('agent/memory') ||
        path.endsWith('/answer') ||
        path.endsWith('/semantic') ||
        path.endsWith('/analysis')
        ? 115000
        : /\/(parsing|search)$/.test(path)
          ? 60000
          : 20000,
    ),
  }).catch(() => {
    throw new Error(
      'Cannot reach CareerPilot. Check your connection and try again.',
    )
  })
  if (!response.ok) {
    if (
      (path.startsWith('portal/') ||
        path.startsWith('agent/') ||
        path.startsWith('career/') ||
        path.endsWith('/analysis')) &&
      [400, 403, 404, 409, 422, 502, 503, 504].includes(response.status)
    ) {
      const problem = await response.json().catch(() => null)
      throw new HttpError(
        response.status,
        problem?.detail || 'Request failed. Check your details and try again.',
      )
    }
    if (
      /(^|\/)(matches|cover-letters|work-eligibility)(\/|$)/.test(path) &&
      [400, 404, 409, 422, 502, 503, 504].includes(response.status)
    ) {
      const problem = await response.json().catch(() => null)
      throw new HttpError(
        response.status,
        problem?.detail || 'Report unavailable. Check your CV and try again.',
      )
    }
    if (
      /^(indexing-jobs|knowledge)\/|\/(knowledge|indexing|ask|search)$/.test(
        path,
      ) &&
      [400, 404, 409, 422, 502, 503, 504].includes(response.status)
    ) {
      const problem = await response.json().catch(() => null)
      throw new HttpError(
        response.status,
        problem?.detail || 'Knowledge Base unavailable. Refresh and try again.',
      )
    }
    if (path.startsWith('resume')) {
      if (
        path.endsWith('/parsing') &&
        [400, 409, 422, 502, 503, 504].includes(response.status)
      ) {
        const problem = await response.json().catch(() => null)
        throw new HttpError(
          response.status,
          problem?.detail ||
            'AI review is unavailable. Continue editing manually.',
        )
      }
      if (response.status === 422) {
        const problem = await response.json().catch(() => null)
        throw new HttpError(
          422,
          problem?.detail || 'Use a readable PDF or DOCX.',
        )
      }
      if (response.status === 413)
        throw new HttpError(413, 'Choose a file up to 5 MB.')
      if (response.status === 404)
        throw new HttpError(404, 'This CV is no longer available.')
      if (response.status === 409)
        throw new HttpError(
          409,
          'This CV changed. Reload the version before saving.',
        )
    }
    const messages: Record<number, string> = {
      400: 'Check your details and try again.',
      401: 'Check your email and password, and confirm your email before signing in.',
      404: 'This job is no longer available.',
      409: 'This job changed. Try again.',
      429: 'Too many requests. Please try again later.',
    }
    throw new HttpError(
      response.status,
      messages[response.status] ??
        'The service is unavailable. Please try again.',
    )
  }
  const decoded = schema.safeParse(
    response.status === 204 ? undefined : await response.json(),
  )
  if (!decoded.success) throw new Error('Unexpected response from CareerPilot.')
  return decoded.data
}
let refreshing: Promise<void> | null = null
function refresh() {
  if (refreshing) return refreshing
  const expected = current,
    version = generation
  if (!expected) throw new Error('Sign in to continue.')
  refreshing = send('auth/refresh', session, 'POST', {
    refreshToken: expected.refreshToken,
  })
    .then((next) => {
      if (current === expected) setSession(next)
    })
    .catch((error) => {
      if (
        current === expected &&
        error instanceof HttpError &&
        [400, 401].includes(error.code)
      )
        signOut()
      throw error
    })
    .finally(() => {
      if (generation === version) refreshing = null
    })
  return refreshing
}
export async function request<T>(
  path: string,
  schema: z.ZodType<T>,
  method = 'GET',
  body?: unknown,
) {
  const version = generation
  if (Date.now() >= expires - 30000) await refresh()
  const used = current
  if (!used || version !== generation) throw new Error('Sign in to continue.')
  async function transmit(token: string) {
    const result = await send(path, schema, method, body, token)
    // Never repopulate the cache from a request that outlived sign-out.
    if (version !== generation) throw new Error('Session ended.')
    return result
  }
  try {
    return await transmit(used.accessToken)
  } catch (error) {
    if (
      !(error instanceof HttpError && error.code === 401) ||
      version !== generation
    )
      throw error
    if (used === current) await refresh()
    if (!current || version !== generation) throw error
    try {
      return await transmit(current.accessToken)
    } catch (next) {
      if (
        next instanceof HttpError &&
        next.code === 401 &&
        version === generation
      )
        signOut()
      throw next
    }
  }
}
export async function authenticate(
  mode: 'login' | 'register',
  email: string,
  password: string,
  employerRegistration = false,
) {
  const result = await send(
    'auth/' + mode,
    z.union([session, z.object({ confirmationRequired: z.literal(true) })]),
    'POST',
    { email, password, ...(employerRegistration && { employerRegistration }) },
  )
  if ('confirmationRequired' in result) return false
  setSession(result)
  return true
}
export const api = {
  profile: () => request('auth/me', account),
  rename: (displayName: string) =>
    request('auth/me', account, 'PUT', { displayName }),
  jobs: () => request('jobs', job.array()),
  get: (id: string) => request('jobs/' + encodeURIComponent(id), job),
  save: (input: Draft, id?: string) =>
    request(id ? 'jobs/' + id : 'jobs', job, id ? 'PUT' : 'POST', input),
  remove: (id: string) => request('jobs/' + id, z.undefined(), 'DELETE'),
  tracking: () => request('applications', application.array()),
  change: (id: string, status: Stage) =>
    request('applications/' + id + '/status', application, 'PATCH', { status }),
  recent: () => request('activities', activity.array()),
}
export const useProfile = () =>
  useQuery({ queryKey: ['me'], queryFn: api.profile })
export function useWorkspace() {
  const jobs = useQuery({ queryKey: ['jobs'], queryFn: api.jobs })
  const tracking = useQuery({
    queryKey: ['applications'],
    queryFn: api.tracking,
  })
  const byId = new Map(tracking.data?.map((a) => [a.jobId, a.status]))
  return {
    items: (jobs.data ?? []).map((item) => ({
      ...item,
      status: byId.get(item.id),
    })),
    pending: jobs.isPending || tracking.isPending,
    error: jobs.error || tracking.error,
  }
}
export type Item = Job & { status: Stage | undefined }
export function reload() {
  return client.invalidateQueries({
    predicate: (q) =>
      [
        'jobs',
        'job',
        'applications',
        'activities',
        'discover',
        'plans',
      ].includes(String(q.queryKey[0])),
  })
}
