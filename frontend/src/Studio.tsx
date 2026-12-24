import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import {
  ArrowRight,
  Bookmark,
  CheckCircle2,
  Clock3,
  RefreshCw,
} from 'lucide-react'
import {
  studio,
  type Models,
  type Run,
  type Note,
  type Selection,
} from './studio-api'
import { client } from './api'
import { Button, ErrorText, State } from './ui'
import { Panel } from './Panel'
import { AgentActions } from './AgentActions'

type Props = {
  tab: 'Tasks' | 'Memory'
  draft: string
  edit: (s: string) => void
  last?: string
  selection: Selection
  notes: Note[]
  attach: (n: Note[]) => void
  mode: (tab: 'Tasks' | 'Chat') => void
}
const active = (r: Run) => ['Running', 'Queued'].includes(r.state)
const refresh = () => client.invalidateQueries({ queryKey: ['agent', 'runs'] })
const readable = (s: string) => s.replace(/([a-z])([A-Z])/g, '$1 $2')

function Memory({
  models: m,
  draft,
  last,
  notes,
  attach,
  mode,
}: Props & { models: Models }) {
  const [text, edit] = useState(draft || last || '')
  const [confirm, set] = useState<Note | null>(null)
  const all = useQuery({
    queryKey: ['agent', 'memory'],
    queryFn: studio.notes,
    gcTime: 0,
  })
  const search = useMutation({
    mutationFn: () => studio.recall(m, text.trim()),
    gcTime: 0,
  })
  const suggest = useMutation({
    mutationFn: () => studio.extract(m, text.trim()),
    gcTime: 0,
  })
  const save = useMutation({
    mutationFn: () => studio.save(m, text.trim()),
    onSuccess: async () => {
      edit('')
      search.reset()
      suggest.reset()
      await client.invalidateQueries({ queryKey: ['agent', 'memory'] })
    },
    gcTime: 0,
  })
  const forget = useMutation({
    mutationFn: studio.remove,
    onSuccess: async (_, id) => {
      set(null)
      search.reset()
      attach(notes.filter((n) => n.id !== id))
      await client.invalidateQueries({ queryKey: ['agent', 'memory'] })
    },
  })
  const busy = search.isPending || save.isPending || suggest.isPending
  const disabled = busy || !m.available || !text.trim()
  const choose = (note: Note) =>
    attach(
      notes.some((n) => n.id === note.id)
        ? notes.filter((n) => n.id !== note.id)
        : [...notes, note],
    )
  return (
    <div className="stack">
      <section className="card stack">
        <h2>Career memory</h2>
        <p>
          Keep useful preferences across chats. Only notes you attach are shared
          with a chat or task. Avoid sensitive details.
        </p>
        <label>
          Preference or question
          <textarea
            rows={3}
            maxLength={1200}
            value={text}
            disabled={busy}
            placeholder="I prefer hybrid roles in Auckland."
            onChange={(e) => {
              edit(e.target.value)
              suggest.reset()
              search.reset()
              save.reset()
            }}
          />
        </label>
        <small>
          Save and search send this text to {m.provider} · {m.model}. Extract
          uses {m.generationModel} to suggest exact quotes. Charges may apply.
        </small>
        <div className="jstrip">
          <Button
            busy={save.isPending}
            disabled={disabled || text.trim().length > 500}
            onClick={() => save.mutate()}
          >
            <Bookmark size={16} />
            Save note
          </Button>
          <Button
            className="secondary"
            disabled={disabled}
            busy={search.isPending}
            onClick={() => search.mutate()}
          >
            Semantic search
          </Button>
          <Button
            className="secondary"
            disabled={disabled}
            busy={suggest.isPending}
            onClick={() => suggest.mutate()}
          >
            Extract preferences
          </Button>
        </div>
        {text.trim().length > 500 && (
          <small>
            Shorten the note to 500 characters or extract a quote first.
          </small>
        )}
        {suggest.data && (
          <div className="stack">
            <b>
              {suggest.data.length
                ? 'Select a quote to review before saving'
                : 'No explicit preferences found.'}
            </b>
            {suggest.data.map((s) => (
              <button
                key={s}
                className="link text-left"
                onClick={() => {
                  edit(s)
                  suggest.reset()
                  search.reset()
                }}
              >
                {s} →
              </button>
            ))}
          </div>
        )}
        <ErrorText error={save.error || search.error || suggest.error} />
        {save.isSuccess && <small role="status">Note saved</small>}
      </section>
      <div className="jrow">
        <h2>{search.data ? 'Closest notes' : 'Saved notes'}</h2>
        {search.data && (
          <button className="link" onClick={() => search.reset()}>
            Show all notes
          </button>
        )}
      </div>
      {!all.data ? (
        <State error={all.error} retry={() => all.refetch()} />
      ) : !(search.data ?? all.data).length ? (
        <p>No notes available for this view.</p>
      ) : (
        (search.data ?? all.data).map((n) => {
          const selected = notes.some((x) => x.id === n.id),
            compatible =
              n.provider === m.provider &&
              n.model === m.model &&
              n.dimensions === m.dimensions
          return (
            <article className="card stack" key={n.id}>
              <p>{n.text}</p>
              <small>
                {n.provider} · {n.model} ·{' '}
                {new Date(n.created).toLocaleDateString()}{' '}
                {n.similarity != null
                  ? ' · Similarity ' + n.similarity.toFixed(3)
                  : ''}
              </small>
              <div className="jrow">
                <Button
                  className="secondary"
                  aria-pressed={selected}
                  disabled={!selected && (!compatible || notes.length >= 3)}
                  onClick={() => choose(n)}
                >
                  {selected
                    ? 'Detach'
                    : compatible
                      ? 'Attach note'
                      : 'Different model'}
                </Button>
                <button className="link red" onClick={() => set(n)}>
                  Forget
                </button>
              </div>
            </article>
          )
        })
      )}
      {notes.length > 0 && (
        <div className="jrow">
          <small>{notes.length} of 3 attached</small>
          <Button onClick={() => mode('Chat')}>Use in chat</Button>
          <Button className="secondary" onClick={() => mode('Tasks')}>
            Use in task
          </Button>
        </div>
      )}
      {confirm && (
        <Panel title="Forget this note?" small close={() => set(null)}>
          <p>{confirm.text}</p>
          <small>
            This deletes the embedding too. It cannot retract earlier requests
            and may interrupt tasks using this note.
          </small>
          <ErrorText error={forget.error} />
          <Button
            busy={forget.isPending}
            onClick={() => forget.mutate(confirm.id)}
          >
            Delete note
          </Button>
        </Panel>
      )}
    </div>
  )
}

function Task({ r, selection }: { r: Run; selection: Selection }) {
  const [confirm, set] = useState(false)
  const control = useMutation({
    mutationFn: (action: string) => studio.control(r, action, selection),
    onSettled: refresh,
  })
  const remove = useMutation({
    mutationFn: () => studio.delete(r.id),
    onSettled: refresh,
  })
  const { request, plan, log, reviews, error } = r.data
  const scheduled = r.data.nextAt && r.state === 'Queued'
  const open = active(r) || r.state === 'Waiting'
  return (
    <details className="card studioRun" open={open || r.state === 'Failed'}>
      <summary>
        <div className="jrow">
          <b>{request.goal}</b>
          <span className="jtag">{scheduled ? 'Scheduled' : r.state}</span>
        </div>
        <small>
          {new Date(r.updated).toLocaleString()} · {request.provider} ·{' '}
          {request.model} · {log.length}/{plan.length} steps
        </small>
      </summary>
      <div className="stack">
        {r.data.past?.map((c) => (
          <details key={c.finished}>
            <summary>
              Previous run · {new Date(c.finished).toLocaleString()}
            </summary>
            {c.log.map((h, i) => (
              <div key={i}>
                <b>
                  {h.agent} · {h.action.state}
                </b>
                {h.guidance ? (
                  <p>{h.guidance}</p>
                ) : (
                  <AgentActions actions={[h.action]} message={request.goal} />
                )}
              </div>
            ))}
            {c.reviews.map((v, i) => (
              <p key={i}>
                {v.verdict} · {v.reason}
              </p>
            ))}
          </details>
        ))}
        {scheduled && (
          <p>Next run · {new Date(r.data.nextAt!).toLocaleString()}</p>
        )}
        {active(r) && !scheduled && (
          <p role="status">
            {!plan.length
              ? 'Planning steps…'
              : log.length === plan.length
                ? 'Reviewing results…'
                : 'Working on ' + readable(plan[log.length].tool) + '…'}
          </p>
        )}
        {plan.map((step, i) => {
          const entry = log[i]
          return (
            <section key={i} className="studioStep">
              <div className="jstrip">
                {entry?.action.state === 'Ready' ? (
                  <CheckCircle2 size={17} />
                ) : (
                  <Clock3 size={17} />
                )}
                <b>
                  {i + 1}. {readable(step.tool)}
                </b>
              </div>
              <small>
                {entry
                  ? entry.agent +
                    ' · ' +
                    entry.action.state +
                    (entry.acknowledged ? ' · Reviewed by you' : '')
                  : 'Planned'}{' '}
                {(entry?.step.query || step.query) &&
                  ' · ' + (entry?.step.query || step.query)}
              </small>
              {entry?.guidance ? (
                <p className="whitespace-pre-wrap">{entry.guidance}</p>
              ) : (
                entry && (
                  <AgentActions
                    actions={[entry.action]}
                    message={request.goal}
                  />
                )
              )}
            </section>
          )
        })}
        {reviews.map((review, i) => (
          <div key={i} className="jnote">
            <b>Reviewer · {review.verdict}</b>
            <p>{review.reason}</p>
            {review.repair && (
              <small>Added {readable(review.repair.tool)}</small>
            )}
          </div>
        ))}
        {error && (
          <p className="error" role="alert">
            {error}
          </p>
        )}
        {r.state === 'Waiting' && (
          <p>
            Review the action above first. Continue uses your current job and CV
            selections if set. It does not grant permission to send documents.
          </p>
        )}
        <ErrorText error={control.error || remove.error} />
        <div className="jstrip">
          {r.state === 'Waiting' && (
            <Button
              busy={control.isPending}
              onClick={() => control.mutate('continue')}
            >
              Continue after review
            </Button>
          )}
          {r.state === 'Failed' && (
            <Button
              busy={control.isPending}
              onClick={() => control.mutate('retry')}
            >
              Retry step
            </Button>
          )}
          {open ? (
            <Button
              className="secondary"
              disabled={control.isPending}
              onClick={() => control.mutate('cancel')}
            >
              Cancel task
            </Button>
          ) : (
            <button className="link red" onClick={() => set(true)}>
              Delete task
            </button>
          )}
        </div>
      </div>
      {confirm && (
        <Panel small title="Delete task history?" close={() => set(false)}>
          <p>This leaves your saved jobs, notes and reports in place.</p>
          <Button busy={remove.isPending} onClick={() => remove.mutate()}>
            Delete task permanently
          </Button>
        </Panel>
      )}
    </details>
  )
}

function Tasks({
  models: m,
  draft,
  edit,
  selection,
  notes,
  attach,
}: Props & { models: Models }) {
  const [cycles, schedule] = useState(1)
  const runs = useQuery({
    queryKey: ['agent', 'runs'],
    queryFn: studio.runs,
    staleTime: 0,
    gcTime: 0,
    refetchInterval: (q) =>
      q.state.data?.some((r) => active(r) && !r.data.nextAt)
        ? 4000
        : q.state.data?.some(active)
          ? 60000
          : false,
  })
  const start = useMutation({
    mutationFn: () =>
      studio.start({
        cycles,
        goal: draft.trim(),
        provider: m.provider,
        model: m.generationModel,
        ...selection,
        memoryIds: notes.map((n) => n.id),
      }),
    onSuccess: async () => {
      edit('')
      schedule(1)
      attach([])
      await refresh()
    },
    retry: false,
    gcTime: 0,
  })
  return (
    <div className="stack">
      <div className="card stack">
        <div>
          <h2>Background tasks</h2>
          <p>
            A planner breaks down your goal. Specialists use approved tools and
            a reviewer checks for gaps.
          </p>
        </div>
        <label>
          Task goal
          <textarea
            disabled={start.isPending}
            rows={3}
            value={draft}
            maxLength={1200}
            onChange={(e) => edit(e.target.value)}
            placeholder="List my saved jobs and review the skill gaps for the first one."
          />
        </label>
        <label>
          Schedule
          <select
            value={cycles}
            onChange={(e) => schedule(Number(e.target.value))}
            disabled={start.isPending}
          >
            <option value="1">Run once</option>
            <option value="3">Daily · 3 runs</option>
            <option value="7">Daily · 7 runs</option>
          </select>
        </label>
        {cycles > 1 && (
          <p>
            Authorize {cycles} runs, 24 hours apart after each review. Future
            runs use the same goal and notes. Cancel any time to stop future
            requests.
          </p>
        )}
        <small>
          Starting shares the goal, attached notes and tool status with{' '}
          {m.provider} · {m.generationModel}. Up to eight steps per run,
          including two repairs. Multiple calls and retries may incur charges.
          You can leave this page. The server pauses for approvals.
        </small>
        <div className="jrow">
          <small>Independent of chat history</small>
          <Button
            busy={start.isPending}
            disabled={!m.available || !draft.trim()}
            onClick={() => start.mutate()}
          >
            Start with {m.provider}
            <ArrowRight size={16} />
          </Button>
        </div>
        <ErrorText error={start.error} />
      </div>
      <div className="jrow">
        <h2>Task history</h2>
        <button className="link" onClick={() => runs.refetch()}>
          <RefreshCw className="inline" size={15} /> Refresh tasks
        </button>
      </div>
      {!runs.data || runs.error ? (
        <State error={runs.error} retry={() => runs.refetch()} />
      ) : runs.data.length ? (
        runs.data.map((r) => <Task key={r.id} r={r} selection={selection} />)
      ) : (
        <p>Your plans, results and reviews will appear here.</p>
      )}
    </div>
  )
}
export function Studio(props: Props) {
  const models = useQuery({
    queryKey: ['agent', 'studio'],
    queryFn: studio.models,
    staleTime: 0,
  })
  if (!models.data)
    return <State error={models.error} retry={() => models.refetch()} />
  return (
    <>
      {!models.data.available && (
        <p role="status">AI unavailable. You can still review your history.</p>
      )}
      {props.tab === 'Memory' ? (
        <Memory {...props} models={models.data} />
      ) : (
        <Tasks {...props} models={models.data} />
      )}
    </>
  )
}
