import { ListingResult } from './Discover'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery, useMutation } from '@tanstack/react-query'
import { ArrowUpRight, ChevronRight, Clock3, CheckCircle2 } from 'lucide-react'
import { Button, ErrorText, State } from './ui'
import { Panel } from './Panel'
import { knowledge } from './knowledge-api'
import { Letters } from './Matches'
import { matches } from './matches-api'
import { library } from './resumes-api'
import { api, client } from './api'
import type { Action, Target } from './agent-api'

const labels = {
  CareerAdvice: 'Career guidance',
  SearchJobs: 'Search results',
  DiscoverJobs: 'Open roles',
  FilterJobs: 'Filtered vacancies',
  RecommendNewJobs: 'Recommended vacancies',
  GetJobDetails: 'Vacancy details',
  SaveJob: 'Confirm save',
  GetSavedJobs: 'Saved jobs',
  RecommendJobs: 'Recommended matches',
  AnalyzeJob: 'Job requirements',
  MatchResume: 'Match your CV',
  SearchResumeKnowledge: 'Search CV evidence',
  AnalyzeSkillGap: 'Skill gaps',
  GenerateCoverLetter: 'Cover letter',
}
function JobReview({ id }: { id: string }) {
  const [open, set] = useState(false)
  const preview = useQuery({
    queryKey: ['agent-preview', id],
    queryFn: () => matches.analysisPreview(id),
    gcTime: 0,
    enabled: open,
  })
  const existing = useQuery({
    queryKey: ['analysis', id],
    queryFn: () => matches.analysis(id),
    retry: false,
    gcTime: 0,
  })
  const run = useMutation({
    mutationFn: () => matches.analysis(id, preview.data!.authorization),
    onSuccess: (data) => {
      client.setQueryData(['analysis', id], data)
      set(false)
    },
    retry: false,
    gcTime: 0,
  })
  const value = run.data ?? existing.data
  return value ? (
    <div className="stack">
      <b>
        {value.title} · {value.company}
      </b>
      {value.requirements.length === 0 && (
        <p>No explicit requirements found.</p>
      )}
      {value.requirements.map((r) => (
        <details key={r.id} className="aiSource">
          <summary>
            {r.term} ·{' '}
            {r.kind === 'Job Type'
              ? r.kind
              : r.required
                ? 'Required'
                : 'Preferred or mentioned'}
          </summary>
          <p>{r.quote}</p>
        </details>
      ))}
    </div>
  ) : (
    <>
      <Button className="secondary" onClick={() => set(true)}>
        Review job description
      </Button>
      {open && (
        <Panel title="Analyze job" close={() => set(false)}>
          {preview.error || !preview.data ? (
            <State error={preview.error} retry={() => preview.refetch()} />
          ) : (
            <>
              <h3>
                {preview.data.job.title} · {preview.data.job.company}
              </h3>
              <p>
                Share this description with{' '}
                {preview.data.authorization.provider} (
                {preview.data.authorization.generationModel})? The analysis will
                be saved. Invalid evidence may trigger one retry. Charges may
                apply.
              </p>
              <details className="aiSource">
                <summary>Job description</summary>
                <p className="whitespace-pre-wrap">
                  {preview.data.job.description}
                </p>
              </details>
              <ErrorText error={run.error} />
              <Button busy={run.isPending} onClick={() => run.mutate()}>
                Send to {preview.data.authorization.provider}
              </Button>
            </>
          )}
        </Panel>
      )}
    </>
  )
}

function CVSearch({
  version,
  question,
}: {
  version: string
  question: string
}) {
  const [open, set] = useState(false),
    [query, edit] = useState(question.slice(0, 500))
  const kb = knowledge(version)
  const preview = useQuery({
    queryKey: ['agent-cv', version],
    queryFn: async () => {
      const [data, status] = await Promise.all([kb.load(), kb.status()])
      return { ...data, status }
    },
    gcTime: 0,
    enabled: open,
  })
  const run = useMutation({
    mutationFn: () => {
      const d = preview.data!
      return kb.perform(
        'search',
        d.settings,
        d.content.sourceHash,
        d.status,
        query.trim(),
      )
    },
    gcTime: 0,
    onSuccess: () => set(false),
    retry: false,
  })
  return (
    <>
      <Button className="secondary" onClick={() => set(true)}>
        Review search
      </Button>
      {run.data?.sources.map((s) => (
        <blockquote key={s.chunk.sequence}>
          {s.chunk.text}
          <small>
            {s.chunk.section} · {s.chunk.source} · Line {s.chunk.line}
          </small>
        </blockquote>
      ))}
      {run.data?.sources.length === 0 && <p>No passages found.</p>}
      {open && (
        <Panel title="Search this CV" close={() => set(false)}>
          {!preview.data || preview.error ? (
            <State error={preview.error} retry={() => preview.refetch()} />
          ) : (
            <>
              <p>
                Only this query goes to {preview.data.settings.provider} (
                {preview.data.settings.model}). Search results stay in your
                browser and the database. Charges may apply.
              </p>
              <label>
                Search query
                <textarea
                  value={query}
                  maxLength={500}
                  onChange={(e) => edit(e.target.value)}
                />
              </label>
              <ErrorText error={run.error} />
              <Button
                disabled={!query.trim() || !preview.data.status.activeId}
                busy={run.isPending}
                onClick={() => run.mutate()}
              >
                Send to {preview.data.settings.provider}
              </Button>
            </>
          )}
        </Panel>
      )}
    </>
  )
}

function ReportCard({
  target,
  tool,
}: {
  target: Target
  tool: Action['tool']
}) {
  const report = useQuery({
    queryKey: ['match', 'report', target.reportId],
    queryFn: () => matches.get(target.reportId!),
    gcTime: 0,
    retry: false,
  })
  if (!report.data || report.error)
    return <State error={report.error} retry={() => report.refetch()} />
  const r = report.data
  return (
    <div className="stack">
      <Link
        className="agentLine link"
        to={'/jobs/' + r.jobId + '/matches/' + r.id}
      >
        <span>
          {r.title}
          <small>
            {r.result?.job.company} · CV v{r.version} · {r.status}
          </small>
        </span>
        <b>{r.result?.score != null ? r.result.score + '/100' : '—'}</b>
        <ArrowUpRight size={17} />
      </Link>
      {r.status === 'Completed' && r.result && (
        <>
          {tool === 'AnalyzeSkillGap' && (
            <>
              {r.result.gaps.length === 0 && (
                <p>No skill gaps identified for these requirements.</p>
              )}
              {r.result.gaps.map((g) => (
                <details className="aiSource" key={g.requirement}>
                  <summary>
                    {
                      r.result!.job.requirements.find(
                        (item) => item.id === g.requirement,
                      )?.term
                    }{' '}
                    · {g.priority} priority
                  </summary>
                  <p>{g.action}</p>
                  <ol>
                    {g.steps.map((s) => (
                      <li key={s}>{s}</li>
                    ))}
                  </ol>
                </details>
              ))}
            </>
          )}
          {tool === 'GenerateCoverLetter' && <Letters report={r} />}
        </>
      )}
    </div>
  )
}

function ActionResult({
  target,
  step,
  message,
}: {
  target: Target
  step: Action
  message: string
}) {
  const { jobId, versionId } = target
  const job = useQuery({
    queryKey: ['job', jobId],
    queryFn: () => api.get(jobId!),
    enabled: !!jobId && !target.reportId,
    retry: false,
  })
  const cv = useQuery({
    queryKey: ['agent-version', versionId],
    queryFn: () => library.version(versionId!),
    enabled:
      !!versionId &&
      (step.state === 'NeedMatch' ||
        step.state === 'Build' ||
        step.tool === 'MatchResume'),
    gcTime: 0,
    retry: false,
  })
  if (target.listingKey) return <ListingResult id={target.listingKey} />
  if (cv.isLoading || cv.error)
    return <State error={cv.error} retry={() => cv.refetch()} />
  if (step.state === 'Build')
    return (
      <Link
        className="link"
        to={
          cv.data
            ? '/resumes/' +
              cv.data.resumeId +
              '?tab=knowledge&version=' +
              versionId
            : '/resumes'
        }
      >
        Build a compatible knowledge base first →
      </Link>
    )
  if (step.tool === 'SearchResumeKnowledge' && versionId)
    return <CVSearch version={versionId} question={message} />
  if (!jobId) return null
  if (step.tool === 'MatchResume' && step.state === 'Ready' && target.reportId)
    return <ReportCard target={target} tool={step.tool} />
  if (step.state === 'NeedMatch' || step.tool === 'MatchResume')
    return (
      <Link
        className="agentLine link"
        to={'/jobs/' + jobId + '/matches'}
        state={{ cv: cv.data?.resumeId, version: versionId ?? '' }}
      >
        {job.data?.title ?? 'Job'} · Review and authorize a match{' '}
        <ChevronRight size={17} />
      </Link>
    )
  if (step.tool === 'AnalyzeJob') return <JobReview id={jobId} />
  if (target.reportId) return <ReportCard target={target} tool={step.tool} />
  return job.error ? (
    <small>Job no longer available.</small>
  ) : (
    <Link className="agentLine link" to={'/jobs/' + jobId}>
      <span>
        {job.data?.title ?? 'Opening job…'}
        <small>
          {job.data?.company} · {job.data?.location}
        </small>
      </span>
      <ChevronRight size={17} />
    </Link>
  )
}
export function AgentActions({
  actions,
  message,
}: {
  actions: Action[]
  message: string
}) {
  return (
    <>
      {actions.map((a) => (
        <section className="agentStep" key={a.tool}>
          <h3>
            {a.state === 'Ready' ? (
              <CheckCircle2 size={17} />
            ) : (
              <Clock3 size={17} />
            )}{' '}
            {labels[a.tool]}
          </h3>
          {a.state === 'Empty' && (
            <p>
              {a.tool === 'RecommendJobs'
                ? 'No eligible completed matches yet. Analyze a saved job first.'
                : a.tool === 'GetSavedJobs'
                  ? 'No saved jobs yet.'
                  : 'No vacancies here. Check Discover and your preferences.'}{' '}
              <Link
                className="link"
                to={
                  a.tool === 'GetSavedJobs' || a.tool === 'RecommendJobs'
                    ? '/jobs'
                    : '/discover'
                }
              >
                Browse jobs
              </Link>
            </p>
          )}
          {a.state === 'SelectCV' && (
            <p>Choose a CV version above and ask again.</p>
          )}
          {a.state === 'SelectJob' && (
            <p>Choose a job above or ask me to list saved jobs.</p>
          )}
          {a.state === 'NoEvidence' && (
            <p>No direct evidence for a draft yet.</p>
          )}
          {a.state === 'NeedMatch' && <p>A completed match is needed first.</p>}
          {a.state === 'Review' && (
            <small>Review required before sharing</small>
          )}
          {a.state !== 'SelectCV' &&
            a.state !== 'NoEvidence' &&
            a.targets.map((t, i) => (
              <ActionResult key={i} target={t} step={a} message={message} />
            ))}
        </section>
      ))}
    </>
  )
}
