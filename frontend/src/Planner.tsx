import { downloadPlan } from './calendar'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import { career, day, useToday, type Plan } from './career'
import { api, client, type Job } from './api'
import { Button, State, ErrorText } from './ui'
import { Panel } from './Panel'

function Draft({
  job,
  thanks,
  close,
}: {
  job: Job
  thanks: boolean
  close: () => void
}) {
  const [text, set] = useState(
    'Hello,\n\n' +
      (thanks
        ? 'Thank you for taking the time to discuss the ' +
          job.title +
          ' position. I would be glad to provide any further information.'
        : 'I am following up on my application for the ' +
          job.title +
          ' role at ' +
          job.company +
          '. Is there an update on next steps?') +
      '\n\nKind regards,\n[Your name]',
  )
  const copy = useMutation({
    mutationFn: () => navigator.clipboard.writeText(text),
  })
  return (
    <Panel title={thanks ? 'Thank-you draft' : 'Follow-up draft'} close={close}>
      <div className="stack">
        <label>
          Review and edit
          <textarea
            rows={10}
            value={text}
            onChange={(e) => {
              set(e.target.value)
              copy.reset()
            }}
          />
        </label>
        <small>
          This template stays in this window. No email will be sent.
        </small>
        <Button disabled={!text.trim()} onClick={() => copy.mutate()}>
          {copy.isSuccess ? 'Copied' : 'Copy draft'}
        </Button>
        <ErrorText error={copy.error} />
      </div>
    </Panel>
  )
}
function Task({
  today,
  plan: p,
  index: i,
  job: j,
}: {
  today: string
  plan: Plan
  index: number
  job: Job
}) {
  const [open, set] = useState(false)
  const [pending, setPending] = useState<boolean | null>(null)
  const s = p.steps[i],
    due = day(s.due)
  const edit = useMutation({
    mutationFn: ({ done, date }: { done: boolean; date: string }) =>
      career.change(p, i, done, date),
    onSuccess: (value) =>
      client.setQueryData(['plans'], (old: Plan[] | undefined) =>
        old?.map((x) => (x.jobId === p.jobId ? value : x)),
      ),
    onError: () => client.invalidateQueries({ queryKey: ['plans'] }),
    onSettled: () => setPending(null),
  })
  const path = '/jobs/' + p.jobId
  return (
    <div className="jtask stack">
      <div className="jrow">
        <div className="jstrip">
          <label>
            <input
              type="checkbox"
              checked={pending ?? s.done}
              disabled={edit.isPending}
              onChange={(e) => {
                setPending(e.target.checked)
                edit.mutate({ done: e.target.checked, date: s.due })
              }}
            />
            <span className={s.done ? 'line-through' : ''}>{s.name}</span>
          </label>
        </div>
        <div className="jstrip">
          {!s.done && due <= today && (
            <span className={due === today ? 'jtag' : 'red'}>
              {due === today ? 'Today' : 'Overdue'}
            </span>
          )}
          <input
            aria-label={'Due date for ' + s.name}
            type="date"
            defaultValue={due}
            key={due + String(edit.isError)}
            disabled={edit.isPending}
            min="1900-01-02"
            max="2199-12-31"
            onBlur={(e) => {
              const v = e.target.value
              if (v && e.target.validity.valid && v !== due)
                edit.mutate({
                  date: new Date(v + 'T12:00:00').toISOString(),
                  done: s.done,
                })
              else e.target.value = due
            }}
          />
        </div>
      </div>
      {!s.done && (
        <div className="jstrip">
          {p.stage === 'Saved' && i < 2 ? (
            <Link
              className="link"
              to={path + '/matches' + (i ? '#history' : '')}
            >
              {i ? 'Open match history' : 'Analyze Match'} →
            </Link>
          ) : p.stage === 'Saved' &&
            j.sourceUrl?.startsWith('https://jobs.ashbyhq.com/') ? (
            <a
              href={j.sourceUrl}
              className="link"
              target="_blank"
              rel="noreferrer"
            >
              Employer posting ↗
            </a>
          ) : p.stage === 'Interview' && i === 0 ? (
            <Link className="link" to={'/practice/' + p.jobId}>
              Open practice →
            </Link>
          ) : (p.stage === 'Applied' && i === 1) ||
            (p.stage === 'Interview' && i === 2) ? (
            <button className="link" onClick={() => set(true)}>
              Prepare draft →
            </button>
          ) : (
            <Link to={path} className="link">
              Review job →
            </Link>
          )}
        </div>
      )}
      <ErrorText error={edit.error} />
      {open && (
        <Draft
          job={j}
          thanks={p.stage === 'Interview'}
          close={() => set(false)}
        />
      )}
    </div>
  )
}
export default function Planner() {
  const today = useToday()
  const jobs = useQuery({ queryKey: ['jobs'], queryFn: api.jobs })
  const plans = useQuery({
    queryKey: ['plans'],
    queryFn: career.plans,
    staleTime: 0,
  })
  const [params, filter] = useSearchParams()
  const [mode, view] = useState('All')
  if (!jobs.data || !plans.data)
    return (
      <State
        error={jobs.error || plans.error}
        retry={() => {
          void jobs.refetch()
          void plans.refetch()
        }}
      />
    )
  const focus = params.get('job')

  const all = plans.data.filter((p) => !focus || p.jobId === focus)
  const steps = all.flatMap((p) => p.steps)
  const due = steps.filter((s) => !s.done && day(s.due) <= today).length
  const earliest = (p: Plan) =>
    Math.min(...p.steps.filter((s) => !s.done).map((s) => Date.parse(s.due)))
  return (
    <div className="journey">
      <div className="jrow">
        <h1>Planner</h1>
        <select
          className="max-w-64"
          aria-label="Filter by job"
          value={focus ?? ''}
          onChange={(e) =>
            filter(e.target.value ? { job: e.target.value } : {})
          }
        >
          <option value="">All jobs</option>
          {jobs.data.map((j) => (
            <option value={j.id} key={j.id}>
              {j.title} · {j.company}
            </option>
          ))}
        </select>
      </div>
      <div className="card stack">
        <div className="jrow">
          <h2>{due} due or overdue</h2>
          <small>
            {steps.filter((s) => s.done).length} of {steps.length} complete
          </small>
        </div>
        <progress
          aria-label="Tasks complete"
          max={steps.length || 1}
          value={steps.filter((s) => s.done).length}
        />
        <p>
          Suggested dates follow your job stage. Change a date to reschedule.
          Changing the stage replaces its checklist. Checking tasks never sends
          an application.
        </p>
      </div>
      {steps.some((s) => !s.done) && (
        <div className="jrow">
          <small>
            Export open tasks and suggested dates. Calendar files won’t sync
            later changes.
          </small>
          <Button className="secondary" onClick={() => downloadPlan(all)}>
            Download calendar
          </Button>
        </div>
      )}
      <div className="jstrip">
        {['All', 'Due', 'Completed'].map((m) => (
          <Button
            key={m}
            className={m === mode ? '' : 'secondary'}
            aria-pressed={m === mode}
            onClick={() => view(m)}
          >
            {m}
          </Button>
        ))}
      </div>
      {all
        .sort((a, b) => earliest(a) - earliest(b))
        .map((p) => {
          const j = jobs.data.find((j) => j.id === p.jobId)
          const items = p.steps
            .map((s, i) => ({ s, i }))
            .filter(
              ({ s }) =>
                mode === 'All' ||
                (mode === 'Completed'
                  ? s.done
                  : !s.done && day(s.due) <= today),
            )
            .sort((a, b) => Date.parse(a.s.due) - Date.parse(b.s.due))
          return j && items.length ? (
            <section key={p.jobId + p.updated} className="card stack">
              <div className="jrow">
                <div>
                  <Link to={'/jobs/' + j.id} className="link">
                    {j.title}
                  </Link>
                  <p>
                    {j.company} · Ref {j.id.slice(0, 8)}
                  </p>
                </div>
                <span className="jtag">{p.stage}</span>
              </div>
              {items.map(({ i }) => (
                <Task today={today} key={i} index={i} plan={p} job={j} />
              ))}
            </section>
          ) : null
        })}
      {(!all.length ||
        (mode === 'Due' && !due) ||
        (mode === 'Completed' && !steps.some((s) => s.done))) && (
        <div className="card">
          No tasks in this view.{' '}
          <Link to="/jobs" className="link">
            Manage jobs →
          </Link>
        </div>
      )}
    </div>
  )
}
