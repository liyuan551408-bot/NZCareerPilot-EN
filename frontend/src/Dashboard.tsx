import { career, day, useToday } from './career'
import { matches } from './matches-api'
import { date } from './utils'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import {
  ArrowUpRight,
  Sparkles,
  ScanSearch,
  Bookmark,
  Send,
  MessagesSquare,
  Trophy,
} from 'lucide-react'
import { api, stages, useWorkspace, reload } from './api'
import { AddJob, State, Empty, Badge } from './ui'

const metrics = [Bookmark, Send, MessagesSquare, Trophy]
export default function Dashboard() {
  const { items, pending, error } = useWorkspace()
  const recommended = useQuery({
    queryKey: ['match', 'recommended'],
    queryFn: matches.recommended,
  })
  const activities = useQuery({ queryKey: ['activities'], queryFn: api.recent })
  const today = useToday()
  const plans = useQuery({
    queryKey: ['plans'],
    queryFn: career.plans,
    enabled: items.length > 0,
    refetchInterval: 300000,
  })
  const due =
    plans.data?.flatMap((p) =>
      p.steps.filter((s) => !s.done && day(s.due) <= today),
    ).length ?? 0
  const counts = stages.map(
    (stage) => items.filter((item) => item.status === stage).length,
  )
  if (error || pending) return <State error={error} retry={reload} />
  return (
    <>
      <div className="row pageHead">
        <h1>Dashboard</h1>
        {items.length > 0 && <AddJob />}
      </div>
      {due > 0 && items.length > 0 && (
        <Link className="link jrow mb-4" to="/planner">
          {due} tasks due or overdue · Open planner →
        </Link>
      )}
      <div className="metrics">
        {metrics.map((Icon, i) => (
          <Link className="card" key={i} to={'/jobs?status=' + stages[i]}>
            <span>
              <Icon size={18} />
              {stages[i]}
            </span>
            <strong>{counts[i]}</strong>
          </Link>
        ))}
      </div>
      <div className="dashGrid">
        <div className="stack">
          <section className="card">
            <div className="row">
              <h2>Recent jobs</h2>
              <Link className="link" to="/jobs">
                View all
              </Link>
            </div>
            {items.length ? (
              items.slice(0, 5).map((job) => (
                <Link
                  key={job.id}
                  to={'/jobs/' + job.id}
                  className="jobRow row"
                >
                  <span>
                    <b>{job.title}</b>
                    <small>
                      {job.company} · {job.location}
                    </small>
                  </span>
                  <Badge stage={job.status} />
                </Link>
              ))
            ) : (
              <Empty />
            )}
          </section>
          <section className="card">
            <h2>Application progress</h2>
            <p>
              {items.length} tracked {items.length === 1 ? 'job' : 'jobs'} ·
              Current stage
            </p>
            {stages.map((stage, i) => (
              <div key={stage} className="bar">
                <span>{stage}</span>
                <div>
                  <div
                    data-stage={stage}
                    style={{
                      width:
                        (items.length ? (100 * counts[i]) / items.length : 0) +
                        '%',
                    }}
                  />
                </div>
                <b>{counts[i]}</b>
              </div>
            ))}
          </section>
        </div>
        <div className="stack">
          <Link className="card agent" to="/agent">
            <Sparkles />
            <strong>Career Agent</strong>
            <ArrowUpRight />
            <span>Plan your next application</span>
          </Link>
          <section className="card">
            <h2>Latest activity</h2>
            {activities.isPending || activities.error ? (
              <State
                error={activities.error}
                retry={() => activities.refetch()}
              />
            ) : activities.data?.length ? (
              activities.data.slice(0, 5).map((event) => {
                const job = items.find((j) => j.id === event.jobId)
                return job ? (
                  <Link key={event.id} to={'/jobs/' + job.id} className="event">
                    <b>{job.title}</b>
                    <small>
                      {event.status} · {date(event.occurredAt)}
                    </small>
                  </Link>
                ) : null
              })
            ) : (
              <p>Status changes will appear here.</p>
            )}
          </section>
          <section className="card">
            <ScanSearch className="text-brand mb-3" />
            <h2>Job matching</h2>
            {recommended.isPending || recommended.error ? (
              <State
                error={recommended.error}
                retry={() => recommended.refetch()}
              />
            ) : recommended.data.length ? (
              recommended.data.slice(0, 3).map((r) => (
                <Link
                  key={r.id}
                  className="row py-3 link"
                  to={'/jobs/' + r.jobId + '/matches/' + r.id}
                >
                  <span>
                    {r.title}
                    <small>
                      CV v{r.version} · {r.recommendation}
                    </small>
                  </span>
                  <b>{r.score}/100</b>
                </Link>
              ))
            ) : (
              <p>
                Open a saved job and select Analyze Match to compare your CV.
                Recommendations appear here after analysis and eligibility
                checks.
              </p>
            )}
            <Link to="/jobs" className="link mt-3 inline-block">
              Browse saved jobs
            </Link>
          </section>
        </div>
      </div>
    </>
  )
}
