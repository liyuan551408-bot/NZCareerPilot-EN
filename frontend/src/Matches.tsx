import { useState } from 'react'
import { Link, useNavigate, useParams, useLocation } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import {
  ArrowLeft,
  FilePenLine,
  ScanSearch,
  ChevronRight,
  ShieldCheck,
  History,
  CheckCircle2,
} from 'lucide-react'
import {
  matches,
  running,
  type Report,
  type Result,
  type Rights,
  type Letter,
} from './matches-api'
import { api, client } from './api'
import { library } from './resumes-api'
import { Panel } from './Panel'
import { Button, ErrorText, State } from './ui'
import { date, useNotice } from './utils'
import './matching.css'

function WorkRights({ value, close }: { value: Rights; close: () => void }) {
  const [draft, set] = useState(value)
  const save = useMutation({
    mutationFn: () => matches.save(draft),
    onSuccess: (data) => {
      client.setQueryData(['rights'], data)
      void client.invalidateQueries({ queryKey: ['match'] })
      close()
    },
  })
  return (
    <Panel title="Work eligibility" close={close}>
      <p>
        Optional, self-reported details. Checked locally, never sent to the
        model. A change marks previous reports as outdated.
      </p>
      {(
        [
          ['rightsToWork', 'Can you work in New Zealand?'],
          ['sponsorship', 'Do you need employer sponsorship?'],
          ['limitedHours', 'Are your working hours limited?'],
        ] as const
      ).map(([field, label]) => (
        <label key={field}>
          {label}
          <select
            value={String(draft[field])}
            onChange={(e) =>
              set({
                ...draft,
                [field]:
                  e.target.value === 'null' ? null : e.target.value === 'true',
              })
            }
          >
            <option value="null">Unknown</option>
            <option value="true">Yes</option>
            <option value="false">No</option>
          </select>
        </label>
      ))}
      <ErrorText error={save.error} />
      <Button busy={save.isPending} onClick={() => save.mutate()}>
        Save details
      </Button>
    </Panel>
  )
}

function Setup({ id }: { id: string }) {
  const navigate = useNavigate(),
    location = useLocation()
  const [cv, setCv] = useState<string>(location.state?.cv ?? ''),
    [selected, select] = useState<string>(location.state?.version ?? ''),
    [rightsOpen, editRights] = useState(false),
    [confirm, setConfirm] = useState(false)
  const job = useQuery({ queryKey: ['job', id], queryFn: () => api.get(id) })
  const cvs = useQuery({ queryKey: ['cvs'], queryFn: library.list })
  const rights = useQuery({ queryKey: ['rights'], queryFn: matches.rights })
  const resume = cv || cvs.data?.[0]?.id
  const versions = useQuery({
    queryKey: ['cv', resume],
    queryFn: () => library.history(resume!),
    enabled: !!resume,
  })
  const version = selected || versions.data?.[0]?.id
  const history = useQuery({
    queryKey: ['match', 'history', id],
    queryFn: () => matches.history(id),
    refetchInterval: (q) =>
      q.state.data?.some((r) => running(r.status)) ? 5000 : false,
  })
  const preview = useMutation({
    mutationFn: () => matches.preview(id, version!),
    onSuccess: () => setConfirm(true),
    gcTime: 0,
    retry: false,
  })
  const create = useMutation({
    mutationFn: () => matches.start(id, preview.data!.authorization),
    onSuccess: (key) => {
      void client.invalidateQueries({ queryKey: ['match', 'history', id] })
      navigate('/jobs/' + id + '/matches/' + key)
    },
    retry: false,
  })
  const base = '/jobs/' + id + '/matches/'
  const list = (
    <section className="card stack" id="history">
      <h2 className="matchTitle">
        <History size={19} />
        Match history
      </h2>
      {history.isPending || history.error ? (
        <State error={history.error} retry={() => history.refetch()} />
      ) : history.data.length === 0 ? (
        <p>No previous analyses for this job.</p>
      ) : (
        history.data.map((r) => (
          <Link key={r.id} to={base + r.id} className="matchRow">
            <span>
              <b>{r.recommendation ?? r.status}</b>
              <small>
                {date(r.createdAt)} · CV v{r.version} · {r.status}
              </small>
            </span>
            <strong>{r.score != null ? r.score + '/100' : '—'}</strong>
            <ChevronRight size={17} />
          </Link>
        ))
      )}
    </section>
  )
  return (
    <>
      <Link className="matchTitle link" to={'/jobs/' + id}>
        <ArrowLeft size={17} />
        Job details
      </Link>
      <header className="matchHead">
        <h1>{job.data?.title ?? 'Analyze Match'}</h1>
        <p>
          {job.data?.company} · {job.data?.location}
        </p>
        <ErrorText error={job.error} />
      </header>
      <div className="reviewGrid">
        {location.hash === '#history' && list}
        <section className="card stack">
          <h2 className="matchTitle">
            <ScanSearch size={20} />
            Analyze Match
          </h2>
          <p>Compare the saved job description with one version of your CV.</p>
          {cvs.error || cvs.isPending ? (
            <State error={cvs.error} retry={() => cvs.refetch()} />
          ) : !resume ? (
            <Link className="btn" to="/resumes">
              Upload a CV
            </Link>
          ) : (
            <>
              <label>
                CV
                <select
                  disabled={preview.isPending}
                  value={resume}
                  onChange={(e) => {
                    setCv(e.target.value)
                    select('')
                    preview.reset()
                  }}
                >
                  {cvs.data.map((v) => (
                    <option value={v.id} key={v.id}>
                      {v.name}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                CV version
                <select
                  disabled={preview.isPending}
                  value={version ?? ''}
                  onChange={(e) => {
                    select(e.target.value)
                    preview.reset()
                  }}
                >
                  {versions.data?.map((v) => (
                    <option value={v.id} key={v.id}>
                      Version {v.number} · {v.fileName}
                    </option>
                  ))}
                </select>
              </label>
              <ErrorText error={versions.error} />
              {version && (
                <Link
                  className="link"
                  to={
                    '/resumes/' +
                    resume +
                    '?version=' +
                    version +
                    '&tab=knowledge'
                  }
                  state={{ matchJob: id }}
                >
                  Build or review Knowledge Base →
                </Link>
              )}
              <button
                className="matchRow text-left"
                disabled={!rights.data}
                onClick={() => editRights(true)}
              >
                <ShieldCheck size={19} />
                <span>
                  Work eligibility
                  <small>
                    {rights.data?.updatedAt
                      ? 'Updated ' + date(rights.data.updatedAt)
                      : 'Optional · Not provided'}
                  </small>
                </span>
                <ChevronRight size={18} />
              </button>
              <ErrorText error={rights.error || preview.error} />
              <Button
                disabled={!version || !job.data}
                busy={preview.isPending}
                onClick={() => {
                  create.reset()
                  preview.mutate()
                }}
              >
                Preview analysis
              </Button>
            </>
          )}
        </section>
        {location.hash !== '#history' && list}
      </div>
      {rightsOpen && rights.data && (
        <WorkRights value={rights.data} close={() => editRights(false)} />
      )}
      {confirm && preview.data && (
        <Panel title="Review before sharing" close={() => setConfirm(false)}>
          <h3>
            {preview.data.job.title} · CV v{preview.data.version}
          </h3>
          <p>
            {preview.data.authorization.provider} will receive the job
            description, search queries and up to 12 retrieved CV passages. Your
            work eligibility form stays on this server. Check the text below for
            personal details.
          </p>
          <small>
            {preview.data.authorization.generationModel} ·{' '}
            {preview.data.authorization.model} · API charges may apply,
            including retries.
          </small>
          <details className="aiSource">
            <summary>Job description</summary>
            <p className="whitespace-pre-wrap">
              {preview.data.job.description}
            </p>
          </details>
          <details className="aiSource">
            <summary>
              Possible CV passages ({preview.data.passages.length})
            </summary>
            <p className="whitespace-pre-wrap">
              {preview.data.passages
                .map((c) => '[' + c.sequence + '] ' + c.text)
                .join('\n\n')}
            </p>
          </details>
          <p>
            The report and supporting quotes will be saved to match history.
          </p>
          <ErrorText error={create.error} />
          <Button busy={create.isPending} onClick={() => create.mutate()}>
            Continue with {preview.data.authorization.provider}
          </Button>
          <Button className="secondary" onClick={() => setConfirm(false)}>
            Cancel
          </Button>
        </Panel>
      )}
    </>
  )
}

function Draft({ letter, refresh }: { letter: Letter; refresh: () => void }) {
  const [text, set] = useState(letter.content),
    [remove, ask] = useState(false)
  const notify = useNotice()
  const action = useMutation({
    mutationFn: async (mode: 'edit' | 'copy' | 'delete') => {
      if (mode === 'copy') return navigator.clipboard.writeText(text)
      if (mode === 'edit') await matches.edit(letter.id, text)
      else await matches.deleteLetter(letter.id)
    },
    onSuccess: (_, mode) => {
      notify(
        mode === 'copy'
          ? 'Copied'
          : mode === 'edit'
            ? 'Changes saved'
            : 'Draft deleted',
      )
      refresh()
    },
  })
  return (
    <details className="matchDetail">
      <summary>
        Draft · {new Date(letter.updatedAt).toLocaleString('en-NZ')}
      </summary>
      <div className="stack">
        <small>
          Original requirement references · {letter.citations.join(', ')}.
          Review all wording before use.
        </small>
        <label>
          Cover letter
          <textarea
            value={text}
            rows={14}
            maxLength={6000}
            onChange={(e) => set(e.target.value)}
          />
        </label>
        <div className="flex gap-2 flex-wrap">
          <Button
            disabled={action.isPending || !text.trim()}
            onClick={() => action.mutate('edit')}
          >
            Save changes
          </Button>
          <Button className="secondary" onClick={() => action.mutate('copy')}>
            Copy
          </Button>
          <Button
            className="plain red"
            onClick={() => (remove ? action.mutate('delete') : ask(true))}
          >
            {remove ? 'Confirm deletion' : 'Delete draft'}
          </Button>
        </div>
        <ErrorText error={action.error} />
      </div>
    </details>
  )
}

export function Letters({ report }: { report: Report }) {
  const [confirm, set] = useState(false)
  const letters = useQuery({
    queryKey: ['match', 'letters', report.id],
    queryFn: () => matches.letters(report.id),
    gcTime: 0,
  })
  const generate = useMutation({
    mutationFn: () => matches.generate(report),
    retry: false,
    onSuccess: () => {
      set(false)
      void letters.refetch()
    },
  })
  const supported = report.result!.decisions.filter(
    (d) => d.evidence && d.status === 'Matched',
  )
  return (
    <section className="card stack">
      <h2 className="matchTitle">
        <FilePenLine size={20} />
        Cover letters
      </h2>
      {report.status === 'Completed' && (
        <>
          {supported.length ? (
            <Button busy={generate.isPending} onClick={() => set(true)}>
              Generate Cover Letter
            </Button>
          ) : (
            <p>A draft requires at least one directly supported match.</p>
          )}
        </>
      )}
      <ErrorText error={letters.error || (!confirm ? generate.error : null)} />
      {letters.data?.map((l) => (
        <Draft
          key={l.id + l.updatedAt}
          letter={l}
          refresh={() => void letters.refetch()}
        />
      ))}
      {confirm && (
        <Panel title="Generate Cover Letter" close={() => set(false)}>
          <p>
            Share the role, company and matched evidence with{' '}
            {report.authorization.provider} (
            {report.authorization.generationModel}) to select highlights. API
            charges may apply. Your editable draft will be saved here. Nothing
            will be sent to the employer.
          </p>
          {supported.map((d) => (
            <details className="aiSource" key={d.requirement}>
              <summary>
                {
                  report.result!.job.requirements.find(
                    (r) => r.id === d.requirement,
                  )?.term
                }
              </summary>
              <p>{d.evidence!.chunk.text}</p>
            </details>
          ))}
          <ErrorText error={generate.error} />
          <Button busy={generate.isPending} onClick={() => generate.mutate()}>
            Send to {report.authorization.provider}
          </Button>
        </Panel>
      )}
    </section>
  )
}

function Breakdown({ data }: { data: Result }) {
  const [tab, show] = useState('Evidence')
  const name = (id: number) =>
    data.job.requirements.find((r) => r.id === id)?.term
  const evidence = data.decisions
  const skillRows = data.job.requirements.filter(
    (r) => r.kind === 'Technical Skills',
  )
  const pending = data.job.requirements.filter(
    (r) =>
      r.required &&
      r.kind !== 'Work Eligibility' &&
      r.kind !== 'Job Type' &&
      evidence.find((d) => d.requirement === r.id)?.status !== 'Matched',
  )
  function reveal(id: number) {
    show('Evidence')
    requestAnimationFrame(() => {
      const details = document.getElementById('requirement-' + id)
      if (details instanceof HTMLDetailsElement) {
        details.open = true
        details.querySelector('summary')?.focus({ preventScroll: true })
        details.scrollIntoView({ block: 'start' })
      }
    })
  }
  const conditions = data.job.requirements.filter(
    (r) => r.kind === 'Work Eligibility',
  )
  return (
    <>
      <div className="reviewGrid">
        <section className="card stack">
          <h2>Overall Match Score</h2>
          <div className="matchScore">
            {data.score ?? '—'}
            <small>/ 100</small>
          </div>
          <h3>{data.advice.recommendation}</h3>
          <p>
            Coverage of job requirements by this CV. This score does not predict
            an offer.
          </p>
        </section>
        <section className="card stack">
          <h2>Match breakdown</h2>
          {data.dimensions.map((d) => (
            <div key={d.name}>
              <div className="row">
                <span>{d.name}</span>
                <b>{d.score ?? 'Not specified'}</b>
              </div>
              {d.score !== null && (
                <progress max={100} value={d.score} aria-label={d.name} />
              )}
            </div>
          ))}
          <details className="aiSource">
            <summary>Scoring rules · v{data.rules.scoringVersion}</summary>
            <p>
              {data.dimensions
                .map((d) => d.name + ' ' + d.weight + '%')
                .join(' · ')}
              . Unspecified dimensions are excluded and weights are normalised.
              With both groups present, required criteria account for{' '}
              {data.rules.requiredSkillWeight * 100}%. Full credit for matches,{' '}
              {data.rules.partial * 100}% for partial and{' '}
              {data.rules.transferable * 100}% for transferable evidence.
              Missing evidence scores zero.
            </p>
          </details>
        </section>
      </div>
      <section className="card stack">
        <div className="row flex-wrap">
          <h2 className="matchTitle">
            <ShieldCheck size={20} />
            Work eligibility
          </h2>
          <b>{data.eligibility}</b>
        </div>
        {conditions.map((r) => (
          <div key={r.id}>
            <b>{r.quote}</b>
            <p>{evidence.find((d) => d.requirement === r.id)?.reason}</p>
          </div>
        ))}
        <p>
          Checked separately from the score. Verify work conditions with the
          employer.
        </p>
      </section>
      <section className="card stack">
        {pending.length > 0 && (
          <div className="matchFlag">
            <h3>Required criteria to check</h3>
            {pending.map((r) => (
              <p key={r.id}>
                <button className="link text-left" onClick={() => reveal(r.id)}>
                  {r.term} ·{' '}
                  {evidence.find((d) => d.requirement === r.id)?.status}
                </button>
              </p>
            ))}
          </div>
        )}
        <h2>Technical skills</h2>
        {skillRows.length === 0 ? (
          <p>Unknown · No explicit skill requirements extracted.</p>
        ) : (
          <div className="flex gap-2 flex-wrap">
            {skillRows.map((r) => {
              const status = evidence.find(
                (d) => d.requirement === r.id,
              )?.status
              return (
                <button
                  onClick={() => reveal(r.id)}
                  className="matchPill"
                  key={r.id}
                  data-status={status}
                >
                  {status === 'Matched' && <CheckCircle2 size={15} />}
                  {r.term} · {status}
                </button>
              )
            })}
          </div>
        )}
        <div
          className="kbSwitch matchTabs"
          role="group"
          aria-label="Analysis sections"
        >
          {['Evidence', 'Skill gaps', 'Recommendations'].map((v) => (
            <button key={v} aria-pressed={tab === v} onClick={() => show(v)}>
              {v}
            </button>
          ))}
        </div>
        {tab === 'Evidence' && (
          <div>
            <h3>Requirements and sources</h3>
            <p>Expand any requirement to check the wording and CV citation.</p>
            {[
              'Technical Skills',
              'Work Experience',
              'Project Experience',
              'Education',
              'Work Eligibility',
              'Job Type',
            ].map((kind) => {
              const entries = data.job.requirements.filter(
                (r) => r.kind === kind,
              )
              return (
                <div className="matchGroup" key={kind}>
                  <small>
                    {kind}
                    {!entries.length && ' · Unknown'}
                  </small>
                  {entries.map((r) => {
                    const d = evidence.find((d) => d.requirement === r.id),
                      c = d?.evidence?.chunk
                    return (
                      <details
                        id={'requirement-' + r.id}
                        key={r.id}
                        className="matchDetail"
                      >
                        <summary>
                          #{r.id} {r.term}{' '}
                          {kind !== 'Job Type' && (
                            <small>
                              {r.required
                                ? 'Required'
                                : 'Preferred or mentioned'}{' '}
                              · {d?.status}
                            </small>
                          )}
                        </summary>
                        <div className="stack">
                          <blockquote>
                            {r.quote}
                            <small>
                              Job description · term starts at character{' '}
                              {r.offset + 1}
                            </small>
                          </blockquote>
                          {d && <p>{d.reason}</p>}
                          {c && (
                            <blockquote className="whitespace-pre-wrap">
                              {c.text}
                              <small>
                                [{c.sequence}] {c.section} · {c.source} · Line{' '}
                                {c.line} · Cosine{' '}
                                {d?.evidence?.score.toFixed(3)}
                              </small>
                            </blockquote>
                          )}
                        </div>
                      </details>
                    )
                  })}
                </div>
              )
            })}
          </div>
        )}
        {tab === 'Skill gaps' && (
          <>
            <h3>Skill Gap Analysis</h3>
            <p>
              Missing evidence doesn’t mean you lack a skill. Check your CV
              first.
            </p>
            {!data.gaps.length && (
              <p>No skill gaps identified in the available requirements.</p>
            )}
            {data.gaps.map((g) => (
              <div className="matchGroup" key={g.requirement}>
                <b>
                  {name(g.requirement)} · {g.priority} priority
                </b>
                <p>{g.action}</p>
                <ol>
                  {g.steps.map((s) => (
                    <li key={s}>{s}</li>
                  ))}
                </ol>
              </div>
            ))}
          </>
        )}
        {tab === 'Recommendations' && (
          <>
            <h3>AI Recommendations · {data.advice.recommendation}</h3>
            <p>Based on the selected evidence and scoring rules.</p>
            <h3>CV improvements</h3>
            {data.advice.improvements.length === 0 && (
              <p>Add concrete examples for the stated requirements.</p>
            )}
            {data.advice.improvements.map((s) => (
              <p key={s}>{s}</p>
            ))}
            {data.advice.projects.map((i) => (
              <blockquote key={i}>
                Project [{i}] ·{' '}
                {
                  evidence.find((d) => d.evidence?.chunk.sequence === i)
                    ?.evidence?.chunk.text
                }
              </blockquote>
            ))}
            <h3>Interview practice</h3>
            <ol>
              {data.advice.questions.map((s, i) => (
                <li key={i}>{s}</li>
              ))}
            </ol>
          </>
        )}
      </section>
    </>
  )
}

function View({ id, reportId }: { id: string; reportId: string }) {
  const navigate = useNavigate(),
    [remove, setRemove] = useState(false)
  const query = useQuery({
    queryKey: ['match', 'report', reportId],
    queryFn: () => matches.get(reportId),
    gcTime: 0,
    refetchInterval: (q) => (running(q.state.data?.status) ? 3500 : false),
  })
  const back = '/jobs/' + id + '/matches'
  const action = useMutation({
    mutationFn: (mode: 'delete' | 'cancel') =>
      mode === 'delete' ? matches.remove(reportId) : matches.cancel(reportId),
    onSuccess: (_, mode) => {
      void client.invalidateQueries({ queryKey: ['match'] })
      if (mode === 'delete') navigate(back, { replace: true })
      else void query.refetch()
    },
  })
  const report = query.data
  if (!report || query.error)
    return <State error={query.error} retry={() => query.refetch()} />
  if (report.jobId !== id)
    return (
      <Link className="link" to="/jobs">
        Return to jobs
      </Link>
    )
  const result = report.result
  return (
    <div className="stack matchReport">
      <div className="row flex-wrap">
        <Link className="matchTitle link" to={'/jobs/' + id}>
          <ArrowLeft size={16} />
          Job details
        </Link>
        <Link className="link" to={back + '#history'}>
          Match history
        </Link>
      </div>
      <header>
        <h1>{report.title}</h1>
        {result && (
          <p>
            {result.job.company} · {result.job.location} ·{' '}
            {result.job.jobType === 'Unknown'
              ? 'Job type not specified'
              : result.job.jobType}
          </p>
        )}
        <small>
          CV version {report.version} ·{' '}
          {new Date(report.finishedAt ?? report.createdAt).toLocaleString(
            'en-NZ',
          )}{' '}
          · {report.authorization.provider} /{' '}
          {report.authorization.generationModel}
        </small>
      </header>
      {running(report.status) ? (
        <section className="card stack" role="status">
          <h2>Analyzing match</h2>
          <p>
            {report.status} · You can leave and return through match history.
          </p>
          <progress aria-label="Analysis in progress" />
          <Button
            busy={action.isPending}
            className="secondary"
            onClick={() => action.mutate('cancel')}
          >
            Cancel analysis
          </Button>
        </section>
      ) : (
        report.status !== 'Completed' && (
          <section className="card stack">
            <h2>{report.status}</h2>
            <p>
              {report.status === 'Outdated'
                ? 'Your inputs have changed. This report is historical only.'
                : (report.error ?? 'This analysis stopped before completion.')}
            </p>
            <Link className="btn" to={back}>
              Review and retry
            </Link>
          </section>
        )
      )}
      {result && (
        <>
          <Breakdown data={result} />
          <Letters report={report} />
        </>
      )}
      <ErrorText error={action.error} />
      <div className="row flex-wrap">
        <Link className="link" to={back}>
          New analysis
        </Link>
        <Button className="plain red" onClick={() => setRemove(true)}>
          Delete report
        </Button>
      </div>
      {remove && (
        <Panel small title="Delete report?" close={() => setRemove(false)}>
          <p>This also deletes its evidence and cover letters.</p>
          <ErrorText error={action.error} />
          <Button
            className="danger"
            busy={action.isPending}
            onClick={() => action.mutate('delete')}
          >
            Delete permanently
          </Button>
        </Panel>
      )}
    </div>
  )
}
export default function Matches() {
  const { id, reportId } = useParams()
  return reportId ? (
    <View key={reportId} id={id!} reportId={reportId} />
  ) : (
    <Setup key={id} id={id!} />
  )
}
