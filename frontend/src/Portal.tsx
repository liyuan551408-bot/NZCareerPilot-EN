import { useState } from 'react'
import { useQuery, useMutation } from '@tanstack/react-query'
import { Link, useLocation, useParams } from 'react-router-dom'
import { Building2, ShieldCheck, RefreshCw, Plus } from 'lucide-react'
import { Button, ErrorText, State } from './ui'
import { client, useProfile } from './api'
import { Panel } from './Panel'
import { date } from './utils'
import {
  portal,
  refreshPortal,
  type Company,
  type Vacancy,
  type Candidate,
} from './portal-api'
import { ApplyPage, MyApplications } from './Applications'

function Header({ title, admin = false }: { title: string; admin?: boolean }) {
  const Icon = admin ? ShieldCheck : Building2
  return (
    <div className="jrow">
      <div>
        <small className="jstrip">
          <Icon size={17} />
          {admin ? 'Administration' : 'Employer workspace'}
        </small>
        <h1>{title}</h1>
      </div>
      <Button className="secondary" onClick={() => refreshPortal()}>
        <RefreshCw size={16} />
        Refresh
      </Button>
    </div>
  )
}
function Enrol({ company: c }: { company: Company | null }) {
  const save = useMutation({
    mutationFn: portal.register,
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: ['me'] })
      await refreshPortal()
    },
  })
  return (
    <form
      className="card stack max-w-2xl"
      onSubmit={(e) => {
        e.preventDefault()
        const f = new FormData(e.currentTarget)
        save.mutate({
          name: String(f.get('name')).trim(),
          website: String(f.get('site')).trim(),
          contact: String(f.get('email')).trim(),
          revision: c?.revision ?? 0,
        })
      }}
    >
      <h2>{c ? 'Update your request' : 'Register your company'}</h2>
      <p>
        We review your company before you can post jobs. Applicants see your
        company name. The review team can see your website and work email.
      </p>
      <label>
        Company name
        <input required name="name" maxLength={120} defaultValue={c?.name} />
      </label>
      <label>
        Company website
        <input
          name="site"
          required
          type="url"
          placeholder="https://example.co.nz"
          maxLength={300}
          defaultValue={c?.website}
        />
      </label>
      <label>
        Work email
        <input
          name="email"
          type="email"
          required
          maxLength={180}
          defaultValue={c?.contact}
        />
      </label>
      <ErrorText error={save.error} />
      <Button busy={save.isPending}>Submit for review</Button>
    </form>
  )
}
function NewJob({ close }: { close: () => void }) {
  const save = useMutation({
    mutationFn: portal.create,
    onSuccess: async () => {
      await refreshPortal()
      close()
    },
  })
  return (
    <Panel title="New posting" close={close}>
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault()
          const f = new FormData(e.currentTarget),
            get = (k: string) => String(f.get(k)).trim()
          save.mutate({
            title: get('title'),
            location: get('location'),
            mode: get('mode'),
            type: get('type'),
            description: get('description'),
          })
        }}
      >
        <label>
          Role title
          <input required maxLength={140} name="title" />
        </label>
        <label>
          Location
          <input
            required
            maxLength={120}
            name="location"
            placeholder="Auckland, New Zealand"
          />
        </label>
        <label>
          Workplace
          <select name="mode">
            <option>Hybrid</option>
            <option>Remote</option>
            <option value="OnSite">On-site</option>
          </select>
        </label>
        <label>
          Job type
          <select name="type">
            <option value="FullTime">Full-time</option>
            <option value="PartTime">Part-time</option>
            <option>Contract</option>
            <option>Intern</option>
            <option>Temporary</option>
          </select>
        </label>
        <label>
          Job description
          <textarea
            rows={9}
            name="description"
            required
            minLength={20}
            maxLength={18000}
            placeholder="Responsibilities, requirements and application details"
          />
        </label>
        <small>
          Approved postings appear in Discover. Review your text before
          submission.
        </small>
        <ErrorText error={save.error} />
        <Button busy={save.isPending}>Submit posting</Button>
      </form>
    </Panel>
  )
}
export function JobText({ job: j }: { job: Vacancy }) {
  return (
    <>
      <p>
        {j.company} · {j.location} · {j.mode} · {j.type}
      </p>
      <details>
        <summary>Job description</summary>
        <p className="whitespace-pre-wrap">{j.description}</p>
      </details>
    </>
  )
}
function EmployerJob({ job: j, count }: { job: Vacancy; count: number }) {
  const [open, set] = useState(false)
  const close = useMutation({
    mutationFn: portal.close,
    onSuccess: async () => {
      await refreshPortal()
      set(false)
    },
  })
  return (
    <article className="card stack">
      <div className="jrow">
        <h2>{j.title}</h2>
        <span className="jtag">{j.status}</span>
      </div>
      <JobText job={j} />
      {j.reason && <p>Review note · {j.reason}</p>}
      <div className="jrow">
        <Link className="link" to={'/employer/applicants?job=' + j.id}>
          Applicants · {count}
        </Link>
        {['Published', 'Pending'].includes(j.status) && (
          <Button className="secondary" onClick={() => set(true)}>
            Close posting
          </Button>
        )}
      </div>
      {open && (
        <Panel title="Close posting?" small close={() => set(false)}>
          <p>
            {j.title} will stop accepting applications. You can still review
            existing applicants.
          </p>
          <ErrorText error={close.error} />
          <Button busy={close.isPending} onClick={() => close.mutate(j)}>
            Confirm closure
          </Button>
        </Panel>
      )}
    </article>
  )
}
function Applicant({ row: c, title }: { row: Candidate; title: string }) {
  const [decision, set] = useState('')
  const update = useMutation({
    mutationFn: () => portal.change(c, decision),
    onSuccess: async () => {
      await refreshPortal()
      set('')
    },
  })
  return (
    <article className="card stack">
      <div className="jrow">
        <h2>{c.name}</h2>
        <span className="jtag">{c.status}</span>
      </div>
      <small>
        {title} · {date(c.updated)} · {c.email}
      </small>
      <details>
        <summary>Submitted materials</summary>
        <p className="whitespace-pre-wrap">{c.message}</p>
        {c.resume && (
          <>
            <h3>CV text</h3>
            <p className="whitespace-pre-wrap">{c.resume}</p>
          </>
        )}
      </details>
      {['Applied', 'Interview'].includes(c.status) && (
        <div className="jstrip">
          <Button
            onClick={() => set(c.status === 'Applied' ? 'Interview' : 'Offer')}
          >
            {c.status === 'Applied' ? 'Move to interview' : 'Mark offer'}
          </Button>
          <Button className="secondary" onClick={() => set('Rejected')}>
            Reject
          </Button>
        </div>
      )}
      {decision && (
        <Panel title="Update application?" close={() => set('')} small>
          <p>
            {c.name} will see the new status <b>{decision}</b> in My
            applications. No email will be sent.
          </p>
          <ErrorText error={update.error} />
          <Button busy={update.isPending} onClick={() => update.mutate()}>
            Confirm status
          </Button>
        </Panel>
      )}
    </article>
  )
}
function Employer() {
  const { pathname, search } = useLocation()
  const { data, error, refetch } = useQuery({
    queryKey: ['portal', 'employer'],
    queryFn: portal.employer,
    gcTime: 0,
    staleTime: 0,
    refetchInterval: 30000,
    retry: false,
  })
  const [open, set] = useState(false)
  if (error || !data) return <State error={error} retry={refetch} />
  const { company: c, openings, candidates } = data
  const filter = new URLSearchParams(search).get('job')
  const rows = candidates.filter((x) => !filter || x.openingId === filter)
  if (c?.status !== 'Approved')
    return (
      <>
        <Header title="Company access" />
        {c && (
          <section className="card stack">
            <div className="jrow">
              <h2>{c.name}</h2>
              <span className="jtag">{c.status}</span>
            </div>
            <p>
              {c.reason ||
                (c.status === 'Pending'
                  ? 'Your request is awaiting review. Refresh to check its status.'
                  : 'Contact the review team for assistance.')}
            </p>
          </section>
        )}
        {(!c || c.status === 'Declined') && <Enrol company={c} />}
      </>
    )
  if (pathname === '/employer/applicants')
    return (
      <>
        <Header title="Applicants" />
        {filter && (
          <Link className="link" to="/employer/applicants">
            All applicants
          </Link>
        )}
        {!rows.length ? (
          <p className="card">No applications in this view.</p>
        ) : (
          rows.map((x) => (
            <Applicant
              key={x.id}
              row={x}
              title={
                openings.find((j) => j.id === x.openingId)?.title ?? 'Posting'
              }
            />
          ))
        )}
      </>
    )
  const home = pathname === '/employer'
  return (
    <>
      <Header title={home ? c.name : 'Postings'} />
      {home && (
        <>
          <section className="portalStats">
            {['Pending', 'Published', 'Applicants'].map((k) => (
              <Link
                key={k}
                to={
                  k === 'Applicants' ? '/employer/applicants' : '/employer/jobs'
                }
                className="card"
              >
                <small>{k}</small>
                <b className="pcount">
                  {k === 'Applicants'
                    ? candidates.length
                    : openings.filter((x) => x.status === k).length}
                </b>
              </Link>
            ))}
          </section>
          <div className="card stack">
            <div className="jrow">
              <h2>Company profile</h2>
              <span className="jtag">Approved</span>
            </div>
            <p>
              {c.website}
              <br />
              {c.contact}
            </p>
          </div>
        </>
      )}
      <div className="jrow">
        <h2>{home ? 'Recent postings' : c.name}</h2>
        <Button onClick={() => set(true)}>
          <Plus size={16} />
          New posting
        </Button>
      </div>
      {!openings.length ? (
        <p className="card">
          Your first role will appear here after you submit it.
        </p>
      ) : (
        openings
          .slice(0, home ? 3 : undefined)
          .map((j) => (
            <EmployerJob
              key={j.id}
              job={j}
              count={candidates.filter((x) => x.openingId === j.id).length}
            />
          ))
      )}
      {open && <NewJob close={() => set(false)} />}
    </>
  )
}
function Review({ item }: { item: Company | Vacancy }) {
  const [choice, choose] = useState(''),
    [reason, edit] = useState('')
  const company = 'website' in item
  const review = useMutation({
    mutationFn: () =>
      portal.review(
        company ? 'company' : 'opening',
        item,
        choice,
        reason.trim(),
      ),
    onSuccess: async () => {
      await refreshPortal()
      choose('')
      edit('')
    },
  })
  const options = company
    ? item.status === 'Pending'
      ? ['Approved', 'Declined']
      : item.status === 'Approved'
        ? ['Suspended']
        : item.status === 'Suspended'
          ? ['Approved']
          : []
    : item.status === 'Pending'
      ? ['Published', 'Declined']
      : item.status === 'Published'
        ? ['Closed']
        : []
  const name = company ? item.name : item.title
  return (
    <article className="card stack">
      <div className="jrow">
        <h2>{name}</h2>
        <span className="jtag">{item.status}</span>
      </div>
      {company ? (
        <p>
          {item.website}
          <br />
          {item.contact}
        </p>
      ) : (
        <JobText job={item} />
      )}
      {item.reason && <p>Review note · {item.reason}</p>}
      {!!options.length && (
        <div className="jstrip">
          {options.map((s, i) => (
            <Button
              key={s}
              className={
                i || ['Closed', 'Suspended'].includes(s) ? 'secondary' : ''
              }
              onClick={() => choose(s)}
            >
              {
                {
                  Approved: 'Approve company',
                  Declined: 'Decline',
                  Published: 'Publish job',
                  Suspended: 'Suspend',
                  Closed: 'Close posting',
                }[s]
              }
            </Button>
          ))}
        </div>
      )}
      {choice && (
        <Panel title="Review decision" close={() => choose('')} small>
          <form
            className="stack"
            onSubmit={(e) => {
              e.preventDefault()
              review.mutate()
            }}
          >
            <p>
              {name} → <b>{choice}</b>
            </p>
            {choice === 'Suspended' && (
              <p>
                This hides all company postings and blocks access to
                applications until reinstated.
              </p>
            )}
            {choice === 'Approved' && item.status === 'Suspended' && (
              <p>
                Reinstating the company will restore its published postings and
                access to applicants.
              </p>
            )}
            <label>
              Note for the employer
              <textarea
                rows={3}
                maxLength={400}
                value={reason}
                required={!['Published', 'Approved'].includes(choice)}
                onChange={(e) => edit(e.target.value)}
              />
            </label>
            <ErrorText error={review.error} />
            <Button busy={review.isPending}>Confirm decision</Button>
          </form>
        </Panel>
      )}
    </article>
  )
}
function Admin() {
  const { pathname } = useLocation()
  const me = useProfile()
  const [pending, filter] = useState(true)
  const { data, error, refetch } = useQuery({
    queryKey: ['portal', 'admin'],
    queryFn: portal.admin,
    enabled: me.data?.isAdmin === true,
    staleTime: 0,
    gcTime: 0,
    retry: false,
  })
  if (!me.data?.isAdmin)
    return (
      <div className="card stack">
        <h1>Access restricted</h1>
        <p>This account does not have administrator access.</p>
        <Link to="/dashboard" className="link">
          Return to job seeker
        </Link>
      </div>
    )
  if (error || !data) return <State error={error} retry={refetch} />
  if (pathname === '/admin/audit')
    return (
      <>
        <Header title="Audit log" admin />
        <small>Latest 100 moderation decisions</small>
        {!data.events.length && <p>No decisions yet.</p>}
        {data.events.map((e) => (
          <article key={e.id} className="card stack">
            <div className="jrow">
              <b>{e.name}</b>
              <span className="jtag">{e.action}</span>
            </div>
            <small>
              {new Date(e.created).toLocaleString()} · {e.kind} · {e.subject}
              <br />
              Reviewer · {e.actor}
            </small>
            {e.reason && <p>{e.reason}</p>}
          </article>
        ))}
      </>
    )
  const home = pathname === '/admin'
  const source = home ? data.companies : data.openings
  const rows = source.filter((x) => !pending || x.status === 'Pending')
  return (
    <>
      <Header title={home ? 'Companies' : 'Posting review'} admin />
      <div className="portalStats">
        <Link to="/admin" className="card">
          <small>Companies pending</small>
          <b className="pcount">
            {data.companies.filter((x) => x.status === 'Pending').length}
          </b>
        </Link>
        <Link to="/admin/jobs" className="card">
          <small>Jobs pending</small>
          <b className="pcount">
            {data.openings.filter((x) => x.status === 'Pending').length}
          </b>
        </Link>
        <Link to="/admin/audit" className="card">
          <small>Recent decisions</small>
          <b className="pcount">{data.events.length}</b>
        </Link>
      </div>
      <div className="jstrip">
        {['Pending', 'All'].map((x, i) => (
          <Button
            key={x}
            aria-pressed={pending === !i}
            className={pending === !i ? '' : 'secondary'}
            onClick={() => filter(!i)}
          >
            {x}
          </Button>
        ))}
      </div>
      {!rows.length ? (
        <p className="card">No records in this view.</p>
      ) : (
        rows.map((x) => <Review key={x.id} item={x} />)
      )}
    </>
  )
}
export default function Portal() {
  const { pathname } = useLocation(),
    { id } = useParams()
  return (
    <div className="journey portalPage">
      {pathname === '/company-registration' ? (
        <>
          <Header title="Register your company" />
          <Enrol company={null} />
        </>
      ) : pathname.startsWith('/admin') ? (
        <Admin />
      ) : pathname.startsWith('/employer') ? (
        <Employer />
      ) : id ? (
        <ApplyPage key={id} id={id} />
      ) : (
        <MyApplications />
      )}
    </div>
  )
}
