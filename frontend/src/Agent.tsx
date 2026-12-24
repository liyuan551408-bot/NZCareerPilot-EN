import { Studio } from './Studio'
import type { Note } from './studio-api'
import { useState, useRef, useEffect } from 'react'
import { useNavigate, useLocation, useParams, Link } from 'react-router-dom'
import { useQuery, useMutation } from '@tanstack/react-query'
import {
  Sparkles,
  History,
  Plus,
  ArrowUp,
  Trash2,
  BriefcaseBusiness,
  FileSearch,
  ChartNoAxesColumn,
  ArrowUpRight,
} from 'lucide-react'
import { agent } from './agent-api'
import { AgentActions } from './AgentActions'
import { api, client } from './api'
import { library } from './resumes-api'
import { Panel } from './Panel'
import { Button, ErrorText, State } from './ui'
import { date } from './utils'
import './agent.css'

const starters = [
  {
    icon: BriefcaseBusiness,
    title: 'Review saved jobs',
    text: 'List my recently saved jobs.',
  },
  {
    icon: ChartNoAxesColumn,
    title: 'Find my best matches',
    text: 'Recommend up to three jobs from my completed matches.',
  },
  {
    icon: FileSearch,
    title: 'Check skill gaps',
    text: 'Show the skill gaps for the selected job.',
  },
]
function Chat({ id }: { id?: string }) {
  const [tab, mode] = useState<'Chat' | 'Tasks' | 'Memory'>('Chat')
  const [notes, attach] = useState<Note[]>([])
  const initial = useLocation().state
  const [draft, setDraft] = useState(''),
    [job, setJob] = useState<string>(initial?.job ?? ''),
    [cv, setCv] = useState<string>(initial?.cv ?? ''),
    [version, setVersion] = useState<string>(initial?.version ?? '')
  const [dialog, setDialog] = useState<'history' | 'delete' | null>(null)
  const [more, setMore] = useState(6)
  const input = useRef<HTMLTextAreaElement>(null)
  const latest = useRef<HTMLDivElement>(null)
  const navigate = useNavigate()
  const provider = useQuery({
    queryKey: ['agent', 'provider'],
    queryFn: library.availability,
    staleTime: 0,
  })
  const threads = useQuery({
    queryKey: ['agent', 'threads'],
    queryFn: agent.list,
    enabled: dialog === 'history',
    gcTime: 0,
  })
  const history = useQuery({
    queryKey: ['agent', 'thread', id],
    queryFn: () => agent.read(id!),
    enabled: !!id,
    gcTime: 0,
    retry: false,
  })
  const jobs = useQuery({ queryKey: ['jobs'], queryFn: api.jobs })
  const cvs = useQuery({ queryKey: ['cvs'], queryFn: library.list })
  const versions = useQuery({
    queryKey: ['cv', cv],
    queryFn: () => library.history(cv),
    enabled: !!cv,
  })
  const selected = cv ? version || versions.data?.[0]?.id || null : null
  const thread = history.data?.thread
  const turns = history.data?.turns
  const ai = provider.data
  const blocked =
    thread &&
    (thread.provider !== ai?.provider ||
      thread.model !== ai?.model ||
      thread.revision >= 50)
  const send = useMutation({
    mutationFn: () =>
      agent.send({
        message: draft.trim(),
        memoryIds: notes.map((n) => n.id),
        threadId: id ?? null,
        revision: thread?.revision ?? 0,
        provider: ai!.provider,
        model: ai!.model,
        jobId: job || null,
        versionId: selected,
      }),
    retry: false,
    gcTime: 0,
    onSuccess: (data) => {
      if (!client.getQueryData(['me'])) return
      client.setQueryData(['agent', 'thread', data.thread.id], data)
      void client.invalidateQueries({ queryKey: ['agent', 'threads'] })
      setDraft('')
      attach([])
      if (!id)
        navigate('/agent/' + data.thread.id, {
          replace: true,
          state: { job, cv, version: selected },
        })
    },
  })
  const remove = useMutation({
    mutationFn: () => agent.remove(id!),
    onSuccess: () => {
      client.removeQueries({ queryKey: ['agent', 'threads'] })
      setDialog(null)
      navigate('/agent', { replace: true })
    },
  })
  useEffect(() => {
    if (turns?.length) latest.current?.scrollIntoView({ block: 'nearest' })
  }, [turns?.length])
  const ready =
    ai?.available &&
    !blocked &&
    !send.isPending &&
    (!id || !!thread) &&
    (!cv || !!selected)
  return (
    <div className="agentPage stack">
      <div className="row flex-wrap">
        <h1>Career Agent</h1>
        <div className="flex gap-2">
          <Button
            className="secondary"
            onClick={() => {
              mode('Chat')
              setDialog('history')
            }}
            disabled={send.isPending}
          >
            <History size={17} />
            History
          </Button>
          <Button
            className="secondary"
            disabled={send.isPending}
            onClick={() => {
              mode('Chat')
              attach([])
              if (id) navigate('/agent')
              else {
                setDraft('')
                setJob('')
                setCv('')
                setVersion('')
                send.reset()
              }
            }}
          >
            <Plus size={17} />
            New chat
          </Button>
        </div>
      </div>
      <div className="studioTabs" role="group" aria-label="Agent mode">
        {(['Chat', 'Tasks', 'Memory'] as const).map((t) => (
          <button
            key={t}
            disabled={send.isPending}
            aria-pressed={tab === t}
            onClick={() => mode(t)}
          >
            {t}
            {t === 'Memory' && notes.length ? ' (' + notes.length + ')' : ''}
          </button>
        ))}
      </div>
      {tab !== 'Memory' && (
        <div className="agentScope">
          <label>
            Job
            <select
              disabled={send.isPending}
              value={job}
              onChange={(e) => setJob(e.target.value)}
            >
              <option value="">No selection</option>
              {jobs.data?.map((j) => (
                <option key={j.id} value={j.id}>
                  {j.title} · {j.company}
                </option>
              ))}
            </select>
          </label>
          <label>
            CV
            <select
              disabled={send.isPending}
              value={cv}
              onChange={(e) => {
                setCv(e.target.value)
                setVersion('')
              }}
            >
              <option value="">No selection</option>
              {cvs.data?.map((c) => (
                <option value={c.id} key={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </label>
          {cv && (
            <label>
              Version
              <select
                disabled={send.isPending}
                value={selected ?? ''}
                onChange={(e) => setVersion(e.target.value)}
              >
                {versions.data?.map((v) => (
                  <option value={v.id} key={v.id}>
                    v{v.number} · {v.fileName}
                  </option>
                ))}
              </select>
            </label>
          )}
        </div>
      )}
      <ErrorText error={jobs.error || cvs.error || versions.error} />
      {tab !== 'Memory' && notes.length > 0 && (
        <section className="card stack">
          <b>Included in your next request</b>
          {notes.map((n) => (
            <div className="jrow" key={n.id}>
              <span>{n.text}</span>
              <button
                className="link"
                onClick={() => attach(notes.filter((x) => x.id !== n.id))}
              >
                Detach
              </button>
            </div>
          ))}
        </section>
      )}
      {tab !== 'Chat' ? (
        <Studio
          tab={tab}
          draft={draft}
          edit={setDraft}
          last={turns?.at(-1)?.content}
          selection={{ jobId: job || null, versionId: selected }}
          notes={notes}
          attach={attach}
          mode={mode}
        />
      ) : (
        <>
          {!id ? (
            <section className="agentWelcome">
              <Sparkles size={28} />
              <h2>What would you like to work on?</h2>
              <p>
                Choose a job or CV above for a focused review, or start with
                your saved matches.
              </p>
              <div className="agentChoices">
                {starters.map((s) => (
                  <button
                    key={s.title}
                    className="card"
                    onClick={() => {
                      setDraft(s.text)
                      input.current?.focus()
                    }}
                    disabled={send.isPending}
                  >
                    <s.icon size={21} />
                    {s.title}
                    <ArrowUpRight size={16} />
                  </button>
                ))}
              </div>
            </section>
          ) : history.error || !turns ? (
            <State error={history.error} retry={() => history.refetch()} />
          ) : (
            <>
              {turns.length > more && (
                <Button className="secondary" onClick={() => setMore(more + 6)}>
                  Show earlier messages
                </Button>
              )}
              <div role="log" aria-label="Conversation" className="stack">
                {turns.slice(-more).map((turn) => (
                  <article className="stack" key={turn.ordinal}>
                    <div className="agentBubble whitespace-pre-wrap">
                      {turn.content}
                    </div>
                    <div className="agentAnswer">
                      <small>
                        <Sparkles size={15} /> Career Agent ·{' '}
                        {new Date(turn.createdAt).toLocaleTimeString('en-NZ', {
                          hour: '2-digit',
                          minute: '2-digit',
                        })}
                      </small>
                      {turn.reply && (
                        <>
                          <small>General guidance · No records consulted</small>
                          <div className="whitespace-pre-wrap">
                            {turn.reply}
                          </div>
                        </>
                      )}
                      <AgentActions
                        actions={turn.actions}
                        message={turn.content}
                      />
                    </div>
                  </article>
                ))}
              </div>
            </>
          )}
          <div ref={latest} className="stack">
            {blocked && ai && (
              <p role="status">
                Start a new chat to use the current model or continue past 50
                turns.
              </p>
            )}
            {provider.isPending || provider.error ? (
              <State error={provider.error} retry={() => provider.refetch()} />
            ) : !ai?.available ? (
              <p>AI is not configured on this server.</p>
            ) : (
              !blocked && (
                <form
                  className="agentCompose card stack"
                  onSubmit={(e) => {
                    e.preventDefault()
                    if (ready && draft.trim()) send.mutate()
                  }}
                >
                  <textarea
                    ref={input}
                    aria-label="Message Career Agent"
                    value={draft}
                    placeholder="Ask about a role, your skills or a cover letter…"
                    maxLength={1200}
                    rows={3}
                    readOnly={send.isPending}
                    onChange={(e) => setDraft(e.target.value)}
                    onKeyDown={(e) => {
                      if (
                        e.key === 'Enter' &&
                        (e.ctrlKey || e.metaKey) &&
                        !e.nativeEvent.isComposing
                      )
                        e.currentTarget.form?.requestSubmit()
                    }}
                  />
                  <div className="row flex-wrap">
                    <small>
                      {ai.model} · {draft.length}/1200
                    </small>
                    <Button
                      disabled={!ready || !draft.trim()}
                      busy={send.isPending}
                    >
                      {!send.isPending && <ArrowUp size={17} />}
                      {send.isPending ? 'Planning…' : 'Send to ' + ai.provider}
                    </Button>
                  </div>
                  <small>
                    Sending saves this conversation and shares your message, up
                    to six recent turns, attached notes and tool status with{' '}
                    {ai.provider}. API charges may apply. Leave private details
                    out of chat. Sharing job descriptions or CV passages
                    requires a separate review.
                  </small>
                  {send.isPending && (
                    <small role="status">Checking available tools…</small>
                  )}
                  <ErrorText error={send.error} />
                  {send.error && (
                    <Button
                      type="button"
                      className="secondary"
                      onClick={() => {
                        if (id) void history.refetch()
                        void provider.refetch()
                        send.reset()
                      }}
                    >
                      Refresh context
                    </Button>
                  )}
                </form>
              )
            )}
            {thread && (
              <Button
                className="plain red self-start"
                disabled={send.isPending}
                onClick={() => setDialog('delete')}
              >
                <Trash2 size={16} />
                Delete chat
              </Button>
            )}
          </div>
        </>
      )}
      {dialog === 'history' && (
        <Panel title="Chat history" close={() => setDialog(null)}>
          {threads.error || !threads.data ? (
            <State error={threads.error} retry={() => threads.refetch()} />
          ) : !threads.data.length ? (
            <p>No conversations yet.</p>
          ) : (
            threads.data.map((t) => (
              <Link
                key={t.id}
                className="agentLine link"
                to={'/agent/' + t.id}
                onClick={() => setDialog(null)}
              >
                <span>
                  {t.title}
                  <small>
                    {date(t.updatedAt)} · {t.revision} turns · {t.model}
                  </small>
                </span>
                <ArrowUpRight size={17} />
              </Link>
            ))
          )}
        </Panel>
      )}
      {dialog === 'delete' && (
        <Panel small title="Delete chat?" close={() => setDialog(null)}>
          <p>
            Remove this conversation and its tool history. Saved jobs, CVs,
            reports and drafts will remain.
          </p>
          <ErrorText error={remove.error} />
          <Button
            className="danger"
            busy={remove.isPending}
            onClick={() => remove.mutate()}
          >
            Delete permanently
          </Button>
        </Panel>
      )}
    </div>
  )
}
export default function Agent() {
  const { threadId } = useParams()
  return <Chat id={threadId} key={threadId ?? 'new'} />
}
