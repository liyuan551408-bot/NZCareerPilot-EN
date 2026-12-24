import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router-dom'
import { useProfile } from './api'
import { portal, refreshPortal, type Pitch } from './portal-api'
import { library } from './resumes-api'
import { Button, State, ErrorText } from './ui'
import { Panel } from './Panel'
import { date } from './utils'

const mine = {
  queryKey: ['portal', 'applications'],
  queryFn: portal.mine,
  gcTime: 0,
  staleTime: 0,
}
function ImportCV({ copy }: { copy: (s: string) => void }) {
  const [cv, set] = useState(''),
    [version, select] = useState('')
  const resumes = useQuery({ queryKey: ['cvs'], queryFn: library.list })
  const versions = useQuery({
    queryKey: ['cv', cv],
    queryFn: () => library.history(cv),
    enabled: !!cv,
  })
  const load = useMutation({
    mutationFn: library.version,
    onSuccess: (data) => copy(data.originalText),
    gcTime: 0,
  })
  return (
    <div className="stack">
      <label>
        CV
        <select
          value={cv}
          onChange={(e) => {
            set(e.target.value)
            select('')
          }}
        >
          <option value="">Choose a CV</option>
          {resumes.data?.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </select>
      </label>
      {cv && (
        <label>
          Version
          <select value={version} onChange={(e) => select(e.target.value)}>
            <option value="">Choose a version</option>
            {versions.data?.map((v) => (
              <option key={v.id} value={v.id}>
                v{v.number} · {v.fileName}
              </option>
            ))}
          </select>
        </label>
      )}
      <ErrorText error={resumes.error || versions.error || load.error} />
      <Button
        className="secondary"
        disabled={!version}
        busy={load.isPending}
        type="button"
        onClick={() => load.mutate(version)}
      >
        Copy text into form
      </Button>
    </div>
  )
}
export function ApplyPage({ id }: { id: string }) {
  const data = useQuery({
    queryKey: ['portal', 'vacancy', id],
    queryFn: () => portal.get(id),
    retry: false,
    staleTime: 0,
  })
  const history = useQuery(mine),
    me = useProfile(),
    go = useNavigate()
  const [resume, write] = useState(''),
    [attach, toggle] = useState(false),
    [pitch, show] = useState<Pitch | null>(null)
  const send = useMutation({
    mutationFn: (input: Pitch) => portal.send(data.data!, input),
    gcTime: 0,
    retry: false,
    onSuccess: () => {
      void refreshPortal()
      go('/applications', { replace: true })
    },
  })
  if (data.error || history.error || !data.data || !history.data)
    return (
      <>
        <Link to="/discover" className="link">
          ← Discover
        </Link>
        <State
          error={data.error || history.error}
          retry={() => {
            void data.refetch()
            void history.refetch()
          }}
        />
      </>
    )
  const j = data.data
  return (
    <>
      <Link to="/discover" className="link">
        ← Discover
      </Link>
      <div>
        <h1>{j.title}</h1>
        <p>
          {j.company} · {j.location} · {j.mode} · {j.type}
        </p>
      </div>
      <details className="card" open>
        <summary>Posting details</summary>
        <p className="whitespace-pre-wrap">{j.description}</p>
      </details>
      {history.data.some((x) => x.openingId === id) ? (
        <Link className="link" to="/applications">
          View your application →
        </Link>
      ) : (
        <form
          className="card stack"
          onSubmit={(e) => {
            e.preventDefault()
            const f = new FormData(e.currentTarget)
            show({
              name: String(f.get('name')).trim(),
              email: String(f.get('email')).trim(),
              message: String(f.get('message')).trim(),
              resume: resume.trim(),
            })
          }}
        >
          <h2>Apply to {j.company}</h2>
          <p>
            Only the information you review below will be shared. Your private
            job tracker, CV library and AI history stay private.
          </p>
          <label>
            Full name
            <input
              name="name"
              defaultValue={me.data?.displayName ?? ''}
              required
              maxLength={100}
            />
          </label>
          <label>
            Contact email
            <input
              name="email"
              defaultValue={me.data?.email}
              required
              maxLength={180}
              type="email"
            />
          </label>
          <label>
            Message to employer
            <textarea name="message" rows={6} maxLength={2500} required />
          </label>
          <button
            type="button"
            className="link text-left"
            onClick={() => toggle(!attach)}
          >
            {attach ? 'Close CV picker' : 'Import from my CVs'}
          </button>
          {attach && (
            <ImportCV
              copy={(s) => {
                write(s)
                toggle(false)
              }}
            />
          )}
          <label>
            CV text (optional)
            <textarea
              rows={7}
              maxLength={30000}
              value={resume}
              onChange={(e) => write(e.target.value)}
              placeholder="Paste relevant experience or import a copy to edit."
            />
          </label>
          <small>
            {resume.length}/30,000 · Remove private details before sharing.
            Editing this copy will not change your saved CV.
          </small>
          <Button disabled={resume.length > 30000}>Review application</Button>
        </form>
      )}
      {pitch && (
        <Panel
          title="Confirm application"
          close={() => {
            if (!send.isPending) show(null)
          }}
        >
          <div className="stack portalReview">
            <b>
              {j.title} · {j.company}
            </b>
            <p>
              {pitch.name}
              <br />
              {pitch.email}
            </p>
            <p>{pitch.message}</p>
            {pitch.resume && (
              <>
                <h3>CV text</h3>
                <p>{pitch.resume}</p>
              </>
            )}
            <p>
              Submitting shares this copy with {j.company} in CareerPilot. You
              can withdraw it later. The employer may already have read or
              copied it. You can only apply once.
            </p>
            <ErrorText error={send.error} />
            <Button busy={send.isPending} onClick={() => send.mutate(pitch)}>
              Submit to {j.company}
            </Button>
          </div>
        </Panel>
      )}
    </>
  )
}
export function MyApplications() {
  const { data, error, refetch } = useQuery({ ...mine, refetchInterval: 30000 })
  const [id, set] = useState('')
  const selected = data?.find((x) => x.id === id)
  const withdraw = useMutation({
    mutationFn: portal.withdraw,
    onSuccess: async () => {
      set('')
      await refreshPortal()
    },
  })
  if (error || !data) return <State error={error} retry={refetch} />
  return (
    <>
      <div className="jrow">
        <h1>My applications</h1>
        <Link className="link" to="/discover">
          Discover jobs →
        </Link>
      </div>
      <p>
        Applications submitted to CareerPilot employers appear here. Your
        personal Jobs board is managed separately.
      </p>
      {!data.length && (
        <div className="card">No applications submitted yet.</div>
      )}
      {data.map((a) => (
        <article key={a.id} className="card stack">
          <div className="jrow">
            <h2>{a.title}</h2>
            <span className="jtag">{a.status}</span>
          </div>
          <p>
            {a.company} · Updated {date(a.updated)}
          </p>
          <div className="jrow">
            <Link className="link" to={'/opportunities/' + a.openingId}>
              View posting
            </Link>
            {a.status !== 'Withdrawn' && (
              <Button className="secondary" onClick={() => set(a.id)}>
                Withdraw
              </Button>
            )}
          </div>
        </article>
      ))}
      {selected && (
        <Panel title="Withdraw application?" small close={() => set('')}>
          <p>
            Your application materials for {selected.company} will be erased
            from CareerPilot. Earlier copies held by the employer cannot be
            recalled. You cannot reapply to this posting.
          </p>
          <ErrorText error={withdraw.error} />
          <Button
            busy={withdraw.isPending}
            onClick={() => withdraw.mutate(selected)}
          >
            Confirm withdrawal
          </Button>
        </Panel>
      )}
    </>
  )
}
