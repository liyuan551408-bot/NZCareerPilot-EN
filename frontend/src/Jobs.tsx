import { Panel } from './Panel'
import { date, useNotice } from './utils'
import { useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import {
  Search,
  Columns3,
  List,
  GripVertical,
  MapPin,
  Pencil,
  Trash2,
} from 'lucide-react'
import { motion, useDragControls, useReducedMotion } from 'motion/react'
import {
  api,
  client,
  reload,
  stages,
  useWorkspace,
  type Item,
  type Job,
  type Stage,
  type Draft,
} from './api'
import { Button, Empty, State, Status, ErrorText } from './ui'

type Mode = 'new' | 'edit' | 'detail'
type Actions = {
  search: string
  move: (item: Item, s: Stage) => void
  busy: boolean
}
function JobLink({ item, search }: { item: Item; search: string }) {
  return (
    <Link className="jobLink" to={'/jobs/' + item.id + search}>
      <b>{item.title}</b>
      <small>{item.company}</small>
    </Link>
  )
}
function StagePicker({ item, actions }: { item: Item; actions: Actions }) {
  return (
    <Status
      item={item}
      busy={actions.busy}
      change={(stage) => actions.move(item, stage)}
    />
  )
}
function DraggableJob({
  item,
  actions,
  highlight,
}: {
  item: Item
  actions: Actions
  highlight: (s?: Stage) => void
}) {
  const controls = useDragControls()
  const reduce = useReducedMotion()
  function target(x: number, y: number) {
    const column = document
      .elementsFromPoint(x, y)
      .find(
        (el): el is HTMLElement =>
          el instanceof HTMLElement && el.hasAttribute('data-column'),
      )
    return column?.dataset.column as Stage | undefined
  }
  return (
    <motion.article
      className="tile"
      drag
      dragListener={false}
      dragControls={controls}
      dragMomentum={false}
      dragSnapToOrigin
      dragTransition={{ bounceStiffness: 600, bounceDamping: 50 }}
      whileDrag={{
        zIndex: 3,
        pointerEvents: 'none',
        opacity: reduce ? 1 : 0.92,
      }}
      onDrag={(e) => {
        const point = e as PointerEvent
        highlight(target(point.clientX, point.clientY))
      }}
      onDragEnd={(event, info) => {
        highlight()
        const point = event as PointerEvent
        const stage = target(point.clientX, point.clientY)
        if (
          point.type !== 'pointercancel' &&
          stage &&
          stage !== item.status &&
          Math.hypot(info.offset.x, info.offset.y) > 8
        )
          actions.move(item, stage)
      }}
    >
      <div className="row">
        <JobLink item={item} search={actions.search} />
        <button
          className="grip"
          disabled={actions.busy}
          tabIndex={-1}
          aria-label={'Drag ' + item.title}
          onPointerDown={(e) => controls.start(e, { distanceThreshold: 8 })}
        >
          <GripVertical size={18} />
        </button>
      </div>
      <small>{item.location}</small>
      <StagePicker item={item} actions={actions} />
    </motion.article>
  )
}
function Board({ items, actions }: { items: Item[]; actions: Actions }) {
  const [over, highlight] = useState<Stage>()
  return (
    <div
      className="board"
      tabIndex={0}
      role="region"
      aria-label="Application board"
    >
      {stages.map((stage) => {
        const cards = items.filter((i) => i.status === stage)
        return (
          <section
            key={stage}
            data-column={stage}
            className={'column ' + (over === stage ? 'over' : '')}
          >
            <h3>
              {stage} <span>{cards.length}</span>
            </h3>
            {cards.map((item) => (
              <DraggableJob
                key={item.id}
                item={item}
                actions={actions}
                highlight={highlight}
              />
            ))}
          </section>
        )
      })}
    </div>
  )
}
export default function Jobs({ mode }: { mode?: Mode }) {
  const { id } = useParams(),
    navigate = useNavigate(),
    notice = useNotice()
  const [params, setParams] = useSearchParams()
  const { items, pending, error } = useWorkspace()

  const param = (key: string) => params.get(key) ?? ''
  function update(key: string, value: string) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next, { replace: true, flushSync: true })
  }
  const search = params.size ? '?' + params.toString() : ''
  const board = param('view') === 'board'
  const mutation = useMutation({
    mutationFn: ({ item, status }: { item: Item; status: Stage }) =>
      api.change(item.id, status),
    onMutate: async ({ item, status }) => {
      const queryKey = ['applications']
      await client.cancelQueries({ queryKey })
      const previous =
        client.getQueryData<Awaited<ReturnType<typeof api.tracking>>>(queryKey)
      if (previous)
        client.setQueryData(
          queryKey,
          previous.map((a) => (a.jobId === item.id ? { ...a, status } : a)),
        )
      return { previous }
    },
    onError: (_error, _vars, context) => {
      if (context?.previous && client.getQueryState(['applications']))
        client.setQueryData(['applications'], context.previous)
    },
    onSuccess: () => notice('Status updated'),
    onSettled: reload,
  })
  const actions: Actions = {
    busy: mutation.isPending,
    search,
    move: (item, status) => mutation.mutate({ item, status }),
  }
  const keyword = param('q').trim().toLowerCase(),
    city = param('location').trim().toLowerCase()
  const shown = items.filter(
    (i) =>
      [i.title, i.company, i.description].some((t) =>
        t.toLowerCase().includes(keyword),
      ) &&
      i.location.toLowerCase().includes(city) &&
      (!param('status') || i.status === param('status')),
  )
  if (param('sort') === 'oldest') shown.reverse()
  if (param('sort') === 'title')
    shown.sort((a, b) => a.title.localeCompare(b.title))
  if (param('sort') === 'company')
    shown.sort((a, b) => a.company.localeCompare(b.company))
  const close = () => navigate('/jobs' + search, { replace: true })
  return (
    <>
      <div className="row pageHead">
        <h1>Jobs</h1>
        <Link className="btn" to={'/jobs/new' + search}>
          ＋ Add job
        </Link>
      </div>
      <div className="filters">
        <div className="inputIcon">
          <Search />
          <input
            type="search"
            aria-label="Search jobs"
            placeholder="Search jobs or companies"
            value={param('q')}
            onChange={(e) => update('q', e.target.value)}
          />
        </div>
        <div className="inputIcon">
          <MapPin />
          <input
            type="search"
            aria-label="Location filter"
            placeholder="Location"
            value={param('location')}
            onChange={(e) => update('location', e.target.value)}
          />
        </div>
        <select
          aria-label="Filter status"
          value={param('status')}
          onChange={(e) => update('status', e.target.value)}
        >
          <option value="">All statuses</option>
          {stages.map((s) => (
            <option key={s}>{s}</option>
          ))}
        </select>
        <select
          aria-label="Sort jobs"
          value={param('sort')}
          onChange={(e) => update('sort', e.target.value)}
        >
          <option value="">Newest first</option>
          <option value="oldest">Oldest first</option>
          <option value="title">Job title</option>
          <option value="company">Company</option>
        </select>
        <div className="toggle">
          {[List, Columns3].map((Icon, i) => (
            <button
              key={i}
              className="icon"
              aria-label={i ? 'Board view' : 'List view'}
              aria-pressed={Boolean(i) === board}
              onClick={() => update('view', i ? 'board' : '')}
            >
              <Icon />
            </button>
          ))}
        </div>
      </div>
      {!mode && <ErrorText error={mutation.error} />}
      {pending || error ? (
        <State error={error} retry={reload} />
      ) : !items.length ? (
        <div className="card">
          <Empty />
        </div>
      ) : !shown.length ? (
        <div className="card state">
          <h2>No matching jobs</h2>
          <Button
            className="secondary"
            onClick={() => setParams(board ? { view: 'board' } : {})}
          >
            Clear filters
          </Button>
        </div>
      ) : board ? (
        <Board items={shown} actions={actions} />
      ) : (
        <div className="card list">
          <div className="record labels">
            <span>Job & company</span>
            <span>Location</span>
            <span>Status</span>
            <span>Added</span>
          </div>
          {shown.map((i) => (
            <article className="record" key={i.id}>
              <JobLink item={i} search={search} />
              <span>{i.location}</span>
              <StagePicker item={i} actions={actions} />
              <small>{date(i.createdAt)}</small>
            </article>
          ))}
        </div>
      )}
      {mode && (
        <JobPanel
          mode={mode}
          key={mode + id}
          id={id}
          actions={actions}
          item={items.find((i) => i.id === id)}
          close={close}
          statusError={mutation.error}
        />
      )}
    </>
  )
}

function JobPanel({
  mode,
  id,
  actions,
  item,
  close,
  statusError,
}: {
  mode: Mode
  id?: string
  actions: Actions
  item?: Item
  close: () => void
  statusError: Error | null
}) {
  const navigate = useNavigate(),
    notice = useNotice()
  const [confirm, setConfirm] = useState(false)
  const detail = useQuery({
    queryKey: ['job', id],
    queryFn: () => api.get(id!),
    enabled: !!id,
  })
  const job = detail.data
  const remove = useMutation({
    mutationFn: () => api.remove(id!),
    onSuccess: () => {
      close()
      notice('Job deleted')
      void reload()
    },
  })
  const save = useMutation({
    mutationFn: (input: Draft) => api.save(input, id),
    onSuccess: (saved) => {
      client.setQueryData(['job', saved.id], saved)
      notice(id ? 'Changes saved' : 'Job added')
      void reload()
      navigate('/jobs/' + saved.id + actions.search, { replace: true })
    },
  })
  if (confirm)
    return (
      <Panel small title="Delete job?" close={() => setConfirm(false)}>
        <p>
          Delete {job?.title} and its application history, match reports and
          cover letters? This cannot be undone.
        </p>
        <ErrorText error={remove.error} />
        <div className="row">
          <Button className="secondary" onClick={() => setConfirm(false)}>
            Cancel
          </Button>
          <Button
            className="danger"
            busy={remove.isPending}
            onClick={() => remove.mutate()}
          >
            Delete job
          </Button>
        </div>
      </Panel>
    )
  const salary = job
    ? [job.salaryMin, job.salaryMax].map((v) =>
        v == null ? '' : v.toLocaleString('en-NZ'),
      )
    : []
  return (
    <Panel
      title={
        mode === 'new'
          ? 'Add job'
          : mode === 'edit'
            ? 'Edit job'
            : 'Job details'
      }
      close={close}
    >
      {id && !job ? (
        <State error={detail.error} retry={() => detail.refetch()} />
      ) : mode === 'detail' && job ? (
        <div className="stack details">
          <div>
            <h2>{job.title}</h2>
            <p>
              {job.company} · {job.location}
            </p>
          </div>
          <div className="row">
            <Link className="btn" to={'/jobs/' + job.id + '/matches'}>
              Analyze Match
            </Link>
            <Link className="link" to={'/jobs/' + job.id + '/matches#history'}>
              Match history
            </Link>
          </div>
          <div className="row">
            <b>Application status</b>
            {item && <StagePicker item={item} actions={actions} />}
          </div>
          <ErrorText error={statusError} />
          <div>
            <b>Salary</b>
            <p>
              {salary[0] && salary[1]
                ? salary.join(' – ')
                : salary[0]
                  ? 'From ' + salary[0]
                  : salary[1]
                    ? 'Up to ' + salary[1]
                    : 'Not disclosed'}
            </p>
          </div>
          <div>
            <b>Description</b>
            <p className="whitespace-pre-wrap">{job.description}</p>
          </div>
          <div className="row flex-wrap">
            <Link className="link" to={'/practice/' + job.id}>
              Practise interview
            </Link>
            <Link className="link" to={'/planner?job=' + job.id}>
              View plan
            </Link>
            {job.sourceUrl?.startsWith('/opportunities/') && (
              <Link className="link" to={job.sourceUrl}>
                Review & apply →
              </Link>
            )}
            {job.sourceUrl?.startsWith('https://jobs.ashbyhq.com/') && (
              <a
                className="link"
                href={job.sourceUrl}
                target="_blank"
                rel="noreferrer"
              >
                Original posting ↗
              </a>
            )}
          </div>
          <small>
            Added {date(job.createdAt)} · {job.sourceType}
          </small>
          <div className="row">
            <Button className="plain red" onClick={() => setConfirm(true)}>
              <Trash2 size={16} />
              Delete
            </Button>
            <Link className="btn" to={'/jobs/' + id + '/edit' + actions.search}>
              <Pencil size={16} />
              Edit job
            </Link>
          </div>
        </div>
      ) : (
        <JobForm
          job={job}
          submit={(v) => save.mutate(v)}
          busy={save.isPending}
          error={save.error}
          cancel={close}
        />
      )}
    </Panel>
  )
}
function JobForm({
  job,
  submit,
  busy,
  error,
  cancel,
}: {
  job?: Job
  submit: (v: Draft) => void
  busy: boolean
  error: Error | null
  cancel: () => void
}) {
  const [warning, set] = useState('')
  return (
    <form
      className="stack"
      onSubmit={(e) => {
        e.preventDefault()
        const data = new FormData(e.currentTarget),
          text = (key: string) => String(data.get(key) ?? '').trim()
        const title = text('title'),
          company = text('company'),
          location = text('location'),
          description = text('description')
        const salaryMin = text('min') ? Number(text('min')) : null,
          salaryMax = text('max') ? Number(text('max')) : null
        if (!title || !company || !location || !description)
          return set('Complete all required fields.')
        if (salaryMin !== null && salaryMax !== null && salaryMin > salaryMax)
          return set('Minimum salary cannot exceed maximum salary.')
        set('')
        submit({ title, company, location, description, salaryMin, salaryMax })
      }}
    >
      <label>
        Job title
        <input required name="title" defaultValue={job?.title} />
      </label>
      <label>
        Company
        <input required name="company" defaultValue={job?.company} />
      </label>
      <label>
        Location
        <input required name="location" defaultValue={job?.location} />
      </label>
      <label>
        Description
        <textarea
          required
          rows={5}
          name="description"
          defaultValue={job?.description}
        />
      </label>
      <div className="grid grid-cols-2 gap-3">
        <label>
          Minimum salary
          <input
            type="number"
            min="0"
            step="any"
            name="min"
            placeholder="Optional"
            defaultValue={job?.salaryMin ?? ''}
          />
        </label>
        <label>
          Maximum salary
          <input
            type="number"
            min="0"
            step="any"
            name="max"
            placeholder="Optional"
            defaultValue={job?.salaryMax ?? ''}
          />
        </label>
      </div>
      {warning && (
        <p className="error" role="alert">
          {warning}
        </p>
      )}
      <ErrorText error={error} />
      <div className="row">
        <Button type="button" className="secondary" onClick={cancel}>
          Cancel
        </Button>
        <Button busy={busy}>{job ? 'Save changes' : 'Save job'}</Button>
      </div>
    </form>
  )
}
