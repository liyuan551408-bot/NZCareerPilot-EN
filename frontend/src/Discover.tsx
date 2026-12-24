import { useState } from 'react'
import { Link } from 'react-router-dom'
import { SlidersHorizontal, ArrowUpRight, Bookmark, Search } from 'lucide-react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { career, type Ranked, type Preferences } from './career'
import { client, reload } from './api'
import { Button, ErrorText, State } from './ui'
import { Panel } from './Panel'
import { date } from './utils'

function Settings({ p, close }: { p: Preferences; close: () => void }) {
  const save = useMutation({
    mutationFn: career.configure,
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: ['discover'] })
      close()
    },
  })
  return (
    <Panel title="Job preferences" close={close}>
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault()
          const f = new FormData(e.currentTarget)
          const v = (name: string) => String(f.get(name) || '').trim()
          save.mutate({
            role: v('role'),
            skills: v('skills'),
            city: v('city'),
            type: v('type'),
            mode: v('mode'),
            minimum: v('minimum') ? +v('minimum') : null,
            maximum: v('maximum') ? +v('maximum') : null,
            days: +v('days'),
            sponsorship: f.has('sponsor'),
            confirmedOnly: f.has('strict'),
          })
        }}
      >
        <h3>Rank first</h3>
        <small>
          Separate titles and skills with commas. Each match adds one signal.
        </small>
        <label>
          Target titles
          <input
            name="role"
            maxLength={80}
            defaultValue={p.role}
            placeholder="Engineer, Developer"
          />
        </label>
        <label>
          Skills
          <input
            name="skills"
            maxLength={180}
            defaultValue={p.skills}
            placeholder="C#, React, SQL"
          />
        </label>
        <h3>Filter results</h3>
        <label>
          Location
          <input
            name="city"
            defaultValue={p.city}
            maxLength={80}
            placeholder="Anywhere in New Zealand"
          />
        </label>
        <label>
          Workplace
          <select name="mode" defaultValue={p.mode}>
            <option value="">Any</option>
            <option>Hybrid</option>
            <option>Remote</option>
            <option>OnSite</option>
          </select>
        </label>
        <label>
          Role type
          <select name="type" defaultValue={p.type}>
            <option value="">Any</option>
            {[
              'Graduate',
              'Intern',
              'FullTime',
              'PartTime',
              'Contract',
              'Temporary',
            ].map((v) => (
              <option key={v}>{v}</option>
            ))}
          </select>
        </label>
        <label>
          Published
          <select name="days" defaultValue={p.days}>
            {[0, 7, 14, 30].map((n) => (
              <option key={n} value={n}>
                {n ? 'Last ' + n + ' days' : 'Any time'}
              </option>
            ))}
          </select>
        </label>
        {(['minimum', 'maximum'] as const).map((k) => (
          <label key={k}>
            Annual {k} · NZD
            <input
              type="number"
              name={k}
              min="0"
              max="9999999"
              defaultValue={p[k] ?? ''}
            />
          </label>
        ))}
        <div className="jstrip">
          <label>
            <input
              type="checkbox"
              name="sponsor"
              defaultChecked={p.sponsorship}
            />
            I need visa sponsorship
          </label>
          <label>
            <input
              type="checkbox"
              name="strict"
              defaultChecked={p.confirmedOnly}
            />
            Exclude unknown salary or sponsorship when filtered
          </label>
        </div>
        <ErrorText error={save.error} />
        <Button busy={save.isPending}>Save preferences</Button>
        <Button
          type="reset"
          className="secondary"
          onClick={(e) => {
            e.preventDefault()
            save.mutate({
              role: '',
              city: '',
              mode: '',
              skills: '',
              type: '',
              minimum: null,
              maximum: null,
              sponsorship: false,
              confirmedOnly: false,
              days: 0,
            })
          }}
          disabled={save.isPending}
        >
          Clear preferences
        </Button>
      </form>
    </Panel>
  )
}
function Vacancy({ item }: { item: Ranked }) {
  const [open, set] = useState(false)
  const save = useMutation({
    mutationFn: career.save,
    onSuccess: () => reload(),
  })
  const { job: j, signals } = item,
    id = item.savedId || save.data
  const internal = j.url.startsWith('/opportunities/')
  const actions = (
    <div className="jrow">
      {id ? (
        <>
          <Link className="link" to={'/jobs/' + id}>
            Saved job
          </Link>
          <Link className="btn" to={'/jobs/' + id + '/matches'}>
            Analyze Match
          </Link>
        </>
      ) : (
        <>
          <Button
            className="secondary"
            busy={save.isPending}
            onClick={() => save.mutate(j.key)}
          >
            <Bookmark size={16} />
            Save job
          </Button>
          {!internal && (
            <a className="link" href={j.url} target="_blank" rel="noreferrer">
              Posting <ArrowUpRight className="inline" size={15} />
            </a>
          )}
        </>
      )}
      {internal && (
        <Link to={j.url} className="link">
          Review & apply →
        </Link>
      )}
      <ErrorText error={save.error} />
    </div>
  )
  return (
    <article className="card">
      <div className="jrow">
        <b>{j.company}</b>
        <small>{date(j.published)}</small>
      </div>
      <div>
        <h3>{j.title}</h3>
        <p>{j.location}</p>
      </div>
      <div className="jstrip">
        {[j.mode, j.type, ...signals].filter(Boolean).map((tag, i) => (
          <span key={i} className="jtag">
            {tag === 'FullTime'
              ? 'Full-time'
              : tag === 'PartTime'
                ? 'Part-time'
                : tag === 'OnSite'
                  ? 'On-site'
                  : tag}
          </span>
        ))}
      </div>
      <small>
        Visa · {j.visa}　Pay · {j.salary || 'Unknown'}
      </small>
      {item.similarity != null && (
        <small>Semantic similarity · {item.similarity}</small>
      )}
      <button className="link text-left" onClick={() => set(true)}>
        Read description →
      </button>
      {actions}
      {open && (
        <Panel title={j.title} close={() => set(false)}>
          <div className="stack">
            <b>
              {j.company} · {j.location}
            </b>
            {actions}
            <p className="whitespace-pre-wrap">{j.description}</p>
            {!internal && (
              <a className="link" href={j.url} target="_blank" rel="noreferrer">
                Employer posting ↗
              </a>
            )}
          </div>
        </Panel>
      )}
    </article>
  )
}
const feed = {
  refetchInterval: 1800000,
  queryKey: ['discover'],
  queryFn: career.discover,
}
export function ListingResult({ id }: { id: string }) {
  const board = useQuery(feed)
  const row = board.data?.results.find((r) => r.job.key === id)
  return !board.data ? (
    <State error={board.error} retry={() => board.refetch()} />
  ) : row ? (
    <Vacancy item={row} />
  ) : (
    <Link className="link" to="/discover">
      Listing expired or filtered · Discover jobs
    </Link>
  )
}
export default function Discover() {
  const board = useQuery(feed),
    d = board.data
  const [q, search] = useState(''),
    [panel, show] = useState(''),
    [size, more] = useState(8),
    [prompt, edit] = useState('')
  const rank = useMutation({
    mutationFn: () =>
      career.rank(
        { provider: d!.provider, model: d!.model, consent: true },
        prompt.trim(),
        found.slice(0, 8).map((r) => r.job.key),
      ),
    onSuccess: () => show(''),
    retry: false,
  })
  if (!d) return <State error={board.error} retry={() => board.refetch()} />
  const found = d.results.filter(({ job: j }) =>
    q
      .toLowerCase()
      .trim()
      .split(/\s+/)
      .every((term) =>
        [j.title, j.company, j.location, j.description].some((s) =>
          s.toLowerCase().includes(term),
        ),
      ),
  )
  const rows =
    rank.data?.flatMap((result) => {
      const active = d.results.find((row) => row.job.key === result.job.key)
      return active ? [{ ...active, similarity: result.similarity }] : []
    }) ?? found
  return (
    <div className="journey">
      <div className="jrow">
        <h1>Discover</h1>
        <Link className="link" to="/applications">
          My applications
        </Link>
        <Button className="secondary" onClick={() => show('prefs')}>
          <SlidersHorizontal size={17} />
          Preferences
        </Button>
      </div>
      <div className="stack">
        <div className="jstrip">
          <Search size={20} />
          <input
            className="min-w-0 flex-1"
            aria-label="Search vacancies"
            type="search"
            placeholder="Title, company or skill"
            value={q}
            onChange={(e) => {
              search(e.target.value)
              rank.reset()
              more(8)
            }}
          />
        </div>
        <small>
          New Zealand · CareerPilot employers and Ashby · Checked{' '}
          {new Date(d.updated).toLocaleString()}
        </small>
        {d.failed.length > 0 && (
          <p role="status">
            Feed unavailable · {d.failed.join(', ')}. Results may be incomplete
            or outdated.
          </p>
        )}
        <ErrorText error={board.error} />
      </div>
      <div className="jrow">
        <div>
          <h2>
            {rows.length}{' '}
            {rank.data
              ? 'shortlisted'
              : rows.length === 1
                ? 'open role'
                : 'open roles'}
          </h2>
          <small>
            {rank.data
              ? 'Sorted by query similarity'
              : 'Sorted by preference signals, then newest'}{' '}
            · Verify eligibility with the employer.
          </small>
        </div>
        {rank.data ? (
          <Button className="secondary" onClick={() => rank.reset()}>
            Show all
          </Button>
        ) : (
          found.length > 0 &&
          d.available && (
            <Button
              className="secondary"
              onClick={() => {
                edit(
                  q ||
                    [d.preferences.role, d.preferences.skills].join(' ').trim(),
                )
                show('rank')
              }}
            >
              Semantic sort
            </Button>
          )
        )}
      </div>
      {!rows.length && (
        <div className="card">
          No results. Try broader terms or clear your preferences.
        </div>
      )}
      <div className="jgrid">
        {rows.slice(0, size).map((r) => (
          <Vacancy key={r.job.key} item={r} />
        ))}
      </div>
      {rows.length > size && (
        <Button className="secondary" onClick={() => more(size + 8)}>
          Show more roles
        </Button>
      )}
      {panel === 'prefs' && (
        <Settings
          p={d.preferences}
          close={() => {
            rank.reset()
            show('')
          }}
        />
      )}
      {panel === 'rank' && (
        <Panel title="Semantic shortlist" close={() => show('')}>
          <div className="stack">
            <label>
              What are you looking for?
              <textarea
                maxLength={300}
                value={prompt}
                onChange={(e) => edit(e.target.value)}
              />
            </label>
            <p>
              Send this query, the titles and first 1,200 characters of these
              descriptions to {d.provider} · {d.model}. Charges may apply.
            </p>
            {found.slice(0, 8).map(({ job: j }) => (
              <details key={j.key}>
                <summary>{j.title}</summary>
                <p>{j.description.slice(0, 1200)}</p>
              </details>
            ))}
            <ErrorText error={rank.error} />
            <Button
              disabled={!prompt.trim()}
              busy={rank.isPending}
              onClick={() => rank.mutate()}
            >
              Send to {d.provider}
            </Button>
          </div>
        </Panel>
      )}
    </div>
  )
}
