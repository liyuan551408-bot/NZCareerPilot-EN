import { useState } from 'react'
import { useQuery, useMutation } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { career, type Practice as Session } from './career'
import { api, client } from './api'
import { matches } from './matches-api'
import { library } from './resumes-api'
import { State, Button, ErrorText } from './ui'
import { Panel } from './Panel'

function Interview({
  session,
  update,
}: {
  session: Session
  update: (s: Session | null) => void
}) {
  const [text, edit] = useState(''),
    [modal, show] = useState('')
  const ai = useQuery({
    queryKey: ['agent', 'provider'],
    queryFn: library.availability,
    staleTime: 0,
  })
  const answer = useMutation({
    mutationFn: (share: boolean) =>
      career.respond(
        session,
        text,
        share
          ? {
              consent: true,
              model: ai.data!.model,
              provider: ai.data!.provider,
            }
          : null,
      ),
    retry: false,
    gcTime: 0,
    onSuccess: (s) => {
      edit('')
      show('')
      update(s)
    },
  })
  const remove = useMutation({
    mutationFn: () => career.remove(session.id),
    onSuccess: () => update(null),
  })
  const current = session.rounds[session.revision]
  return (
    <>
      <div className="card stack">
        <div className="jrow">
          <span className="jtag">{current?.topic || 'Session complete'}</span>
          <small>
            {session.revision} of {session.rounds.length} answered
          </small>
        </div>
        <progress
          value={session.revision}
          max={session.rounds.length}
          aria-label="Practice progress"
        />
        {current ? (
          <>
            <h2>{current.question}</h2>
            <label>
              Your answer
              <textarea
                rows={6}
                disabled={answer.isPending}
                value={text}
                onChange={(e) => edit(e.target.value)}
                maxLength={2500}
                placeholder="Give one concrete example in your own words."
              />
            </label>
            <div className="jrow">
              <Button
                className="secondary"
                disabled={!text.trim() || answer.isPending}
                onClick={() => answer.mutate(false)}
              >
                Save for self-review
              </Button>
              <Button
                disabled={
                  !text.trim() || answer.isPending || !ai.data?.available
                }
                onClick={() => show('send')}
              >
                Review with AI
              </Button>
            </div>
            <small>
              Self-review saves your answer privately and shows a practice tip.
              AI feedback requires approval for each answer.
            </small>
            {ai.data && !ai.data.available && (
              <p>AI is unavailable. Self-review is available.</p>
            )}
            <ErrorText error={ai.error || answer.error} />
          </>
        ) : (
          <h2>Review your answers and try another round.</h2>
        )}
      </div>
      {session.revision > 0 && (
        <div className="stack">
          <h2>Feedback</h2>
          {session.rounds
            .slice(0, session.revision)
            .reverse()
            .map((r, i) => (
              <details className="card stack" key={r.topic} open={i === 0}>
                <summary>
                  {r.topic} · {r.model}
                </summary>
                <p>{r.question}</p>
                <div className="jnote">{r.answer}</div>
                <b>{r.strength}</b>
                <p>{r.improve}</p>
                {r.followUp && <p>Follow-up · {r.followUp}</p>}
              </details>
            ))}
        </div>
      )}
      <div>
        <Button
          className="plain red"
          disabled={answer.isPending}
          onClick={() => show('delete')}
        >
          Delete session
        </Button>
      </div>
      {modal === 'delete' && (
        <Panel title="Delete this practice?" close={() => show('')} small>
          <p>All answers and feedback in this session will be removed.</p>
          <ErrorText error={remove.error} />
          <Button busy={remove.isPending} onClick={() => remove.mutate()}>
            Delete permanently
          </Button>
        </Panel>
      )}
      {modal === 'send' && current && ai.data && (
        <Panel title="Review before sharing" close={() => show('')}>
          <div className="stack">
            <p>
              Only this question and answer will be sent to {ai.data.provider} ·{' '}
              {ai.data.model}. Charges may apply. The last core answer also
              generates a follow-up round.
            </p>
            <b>{current.question}</b>
            <div className="jnote">{text}</div>
            <ErrorText error={answer.error} />
            <Button busy={answer.isPending} onClick={() => answer.mutate(true)}>
              Send to {ai.data.provider}
            </Button>
          </div>
        </Panel>
      )}
    </>
  )
}
function Sessions({ job }: { job: string }) {
  const [id, select] = useState(''),
    [report, choose] = useState('')
  const history = useQuery({
    queryKey: ['practice', job],
    queryFn: () => career.history(job),
    gcTime: 0,
  })
  const reports = useQuery({
    queryKey: ['practiceReports', job],
    queryFn: () => matches.history(job),
  })
  const current = history.data?.find((s) => s.id === id) ?? history.data?.[0]
  function update(session: Session | null) {
    void client.invalidateQueries({ queryKey: ['plans'] })
    if (!client.getQueryData(['me'])) return
    client.setQueryData(['practice', job], (rows: Session[] = []) =>
      session
        ? [session, ...rows.filter((x) => x.id !== session.id)]
        : rows.filter((x) => x.id !== current?.id),
    )
    select(session?.id ?? '')
  }
  const start = useMutation({
    mutationFn: () => career.start(job, report),
    onSuccess: update,
  })
  if (!history.data)
    return <State error={history.error} retry={() => history.refetch()} />
  return (
    <>
      <div className="card stack">
        <div className="jrow">
          <label>
            Technical question
            <select value={report} onChange={(e) => choose(e.target.value)}>
              <option value="">Role-based</option>
              {reports.data
                ?.filter((r) => r.status === 'Completed')
                .map((r) => (
                  <option key={r.id} value={r.id}>
                    CV v{r.version} · {new Date(r.createdAt).toLocaleString()}
                  </option>
                ))}
            </select>
          </label>
          <Button busy={start.isPending} onClick={() => start.mutate()}>
            Start practice
          </Button>
        </div>
        <ErrorText error={start.error || reports.error} />
        {current ? (
          <label>
            Session history
            <select value={current.id} onChange={(e) => select(e.target.value)}>
              {history.data.map((p) => (
                <option key={p.id} value={p.id}>
                  {new Date(p.started).toLocaleString()} · {p.revision}/
                  {p.rounds.length}
                </option>
              ))}
            </select>
          </label>
        ) : (
          <p>
            Practise motivation, technical and behavioural questions. Choose a
            completed match to use its technical question.
          </p>
        )}
      </div>
      {current && (
        <Interview key={current.id} session={current} update={update} />
      )}
    </>
  )
}
export default function Practice() {
  const jobs = useQuery({ queryKey: ['jobs'], queryFn: api.jobs })
  const { job } = useParams(),
    go = useNavigate()
  const selected = job ?? jobs.data?.[0]?.id
  return (
    <div className="journey max-w-3xl">
      <h1>Interview practice</h1>
      {!jobs.data ? (
        <State error={jobs.error} retry={() => jobs.refetch()} />
      ) : !jobs.data.length ? (
        <Link className="link" to="/discover">
          Save a job to start practising →
        </Link>
      ) : (
        <>
          <label>
            Target job
            <select
              value={selected}
              onChange={(e) => go('/practice/' + e.target.value)}
            >
              {jobs.data.map((j) => (
                <option key={j.id} value={j.id}>
                  {j.title} · {j.company}
                </option>
              ))}
            </select>
          </label>
          {selected && jobs.data.some((j) => j.id === selected) ? (
            <Sessions key={selected} job={selected} />
          ) : (
            <Link to="/practice" className="link">
              Job unavailable · Choose another job
            </Link>
          )}
        </>
      )}
    </div>
  )
}
