import { useState } from 'react'
import { Knowledge } from './Knowledge'
import {
  Link,
  useLocation,
  useParams,
  useNavigate,
  useSearchParams,
} from 'react-router-dom'
import {
  FileText,
  Upload,
  ChevronRight,
  ArrowLeft,
  Trash2,
  FileUp,
  CheckCircle2,
  Sparkles,
} from 'lucide-react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { client } from './api'
import { library, type Review, type Version } from './resumes-api'
import { State, Button, ErrorText } from './ui'
import { Panel } from './Panel'
import { date, useNotice } from './utils'

const labels = {
  education: 'Education',
  experience: 'Work experience',
  projects: 'Projects',
  skills: 'Technical skills',
}
const keys = Object.keys(labels) as (keyof Review)[]
function SuggestionPanel({
  version,
  draft,
  apply,
  close,
}: {
  version: Version
  draft: Review
  apply: (next: Review) => void
  close: () => void
}) {
  const [selected, setSelected] = useState<(keyof Review)[]>([])
  const availability = useQuery({
    queryKey: ['cv-ai'],
    queryFn: library.availability,
    gcTime: 0,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  })
  const preview = useMutation({
    mutationFn: (target: { provider: string; model: string }) =>
      library.preview(version.id, target),
    retry: false,
    gcTime: 0,
  })
  const suggestions = preview.data
  const changes = keys.filter(
    (k) => suggestions?.[k] && suggestions[k] !== draft[k],
  )
  return (
    <Panel title="AI review" close={close}>
      {availability.isPending || availability.error ? (
        <State
          error={availability.error}
          retry={() => availability.refetch()}
        />
      ) : !availability.data?.available ? (
        <>
          <p>
            AI review is not configured on this server. You can still edit all
            four sections manually.
          </p>
          <Button onClick={close}>Continue manually</Button>
        </>
      ) : suggestions ? (
        <>
          <p>
            Version {version.number} · Choose the suggestions to copy into your
            draft. Save the review separately.
          </p>
          {changes.length === 0 && <p>No new sections to suggest.</p>}
          {changes.map((k) => (
            <section className="card stack" key={k}>
              <label className="aiChoice">
                <input
                  type="checkbox"
                  checked={selected.includes(k)}
                  onChange={(e) =>
                    setSelected(
                      e.target.checked
                        ? [...selected, k]
                        : selected.filter((v) => v !== k),
                    )
                  }
                />
                Replace {labels[k]}
              </label>
              <div>
                <small>Current draft</small>
                <p className="whitespace-pre-wrap">{draft[k] || 'Empty'}</p>
              </div>
              <div>
                <small>Suggested from CV</small>
                <p className="whitespace-pre-wrap">{suggestions[k]}</p>
              </div>
            </section>
          ))}
          {changes.length > 0 && (
            <Button
              disabled={!selected.length}
              onClick={() => {
                const next = { ...draft }
                for (const k of selected) next[k] = suggestions[k]
                apply(next)
              }}
            >
              Apply selected to draft
            </Button>
          )}
          <Button className="secondary" onClick={close}>
            Keep current draft
          </Button>
        </>
      ) : (
        <>
          <h3>
            Share version {version.number} with {availability.data.provider}?
          </h3>
          <small>Model · {availability.data.model}</small>
          <p>
            {availability.data.provider} will receive all extracted text,
            including any contact details. Your original file and manual edits
            stay here. An API charge may apply.
          </p>
          <details className="aiSource">
            <summary>View text to be sent</summary>
            <p className="whitespace-pre-wrap">{version.originalText}</p>
          </details>
          <ErrorText error={preview.error} />
          <Button
            busy={preview.isPending}
            onClick={() => preview.mutate(availability.data)}
          >
            {preview.isPending
              ? 'Reviewing CV…'
              : 'Send text to ' + availability.data.provider}
          </Button>
          <Button className="secondary" onClick={close}>
            {preview.isPending ? 'Close preview' : 'Cancel'}
          </Button>
        </>
      )}
    </Panel>
  )
}
function Editor({ version }: { version: Version }) {
  const [showAI, setShowAI] = useState(false)
  const [draft, setDraft] = useState<Review>({
    education: version.education,
    experience: version.experience,
    projects: version.projects,
    skills: version.skills,
  })
  const [applied, setApplied] = useState(false)
  const save = useMutation({
    mutationFn: (fields: Review) => library.save(version.id, fields),
    onSuccess: (updated) => {
      setApplied(false)
      client.setQueryData(['cv', version.resumeId, version.id], updated)
      void client.invalidateQueries({
        queryKey: ['cv', version.resumeId],
        exact: true,
      })
    },
  })
  return (
    <div className="reviewGrid">
      {showAI && (
        <SuggestionPanel
          version={version}
          draft={draft}
          close={() => setShowAI(false)}
          apply={(next) => {
            setDraft(next)
            setApplied(true)
            save.reset()
            setShowAI(false)
          }}
        />
      )}
      <section className="card cvText">
        <h2>Extracted text</h2>
        <p>Original wording from this version.</p>
        <div
          tabIndex={0}
          role="region"
          aria-label="Extracted text"
          className="whitespace-pre-wrap"
        >
          {version.originalText}
        </div>
      </section>
      <form
        className="card stack"
        onChange={() => {
          if (save.isSuccess) save.reset()
        }}
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate(draft)
        }}
      >
        <div>
          <div className="row flex-wrap">
            <h2>Review sections</h2>
            <Button
              type="button"
              className="secondary"
              disabled={save.isPending}
              onClick={() => setShowAI(true)}
            >
              <Sparkles size={16} />
              AI review
            </Button>
          </div>
          <p>
            Check the headings we recognised. Fill in missing details or leave a
            section blank.
          </p>
        </div>
        {applied && (
          <p role="status">
            Suggestions applied to this draft. Save review to keep them.
          </p>
        )}
        {keys.map((key) => (
          <label key={key}>
            {labels[key]}
            <textarea
              maxLength={100000}
              rows={key === 'skills' ? 2 : 4}
              name={key}
              value={draft[key]}
              onChange={(e) => setDraft({ ...draft, [key]: e.target.value })}
              placeholder="No section detected"
              readOnly={save.isPending}
            />
          </label>
        ))}
        <ErrorText error={save.error} />
        {save.isSuccess && <p role="status">Review saved</p>}
        <Button busy={save.isPending}>
          <CheckCircle2 size={17} />
          Save review
        </Button>
      </form>
    </div>
  )
}
function History({ id }: { id: string }) {
  const [params, setParams] = useSearchParams()
  const history = useQuery({
    queryKey: ['cv', id],
    queryFn: () => library.history(id),
  })
  const selected = params.get('version') || history.data?.[0]?.id
  const detail = useQuery({
    queryKey: ['cv', id, selected],
    queryFn: () => library.version(selected!),
    enabled: !!selected && !!history.data?.some((i) => i.id === selected),
    gcTime: 0,
  })
  if (!history.data)
    return <State error={history.error} retry={() => history.refetch()} />
  const entry = history.data.find((i) => i.id === selected)
  return (
    <>
      <div className="versionBar">
        <select
          aria-label="CV version"
          value={entry?.id ?? ''}
          onChange={(e) =>
            setParams({
              ...Object.fromEntries(params),
              version: e.target.value,
            })
          }
        >
          {!entry && (
            <option value="" disabled>
              Select a version
            </option>
          )}
          {history.data.map((v) => (
            <option value={v.id} key={v.id}>
              Version {v.number} · {date(v.createdAt)}
            </option>
          ))}
        </select>
        <span>{entry?.fileName}</span>
        <small>
          {entry?.reviewedAt
            ? 'Reviewed ' + date(entry.reviewedAt)
            : 'Needs review'}
        </small>
      </div>
      {entry ? (
        detail.data ? (
          <>
            <div className="kbSwitch" role="group" aria-label="CV workspace">
              {['CV review', 'Knowledge Base'].map((name, index) => (
                <button
                  key={name}
                  aria-pressed={(params.get('tab') === 'knowledge') === !!index}
                  onClick={() =>
                    setParams(
                      index
                        ? { version: entry.id, tab: 'knowledge' }
                        : { version: entry.id },
                    )
                  }
                >
                  {name}
                </button>
              ))}
            </div>
            <div hidden={params.get('tab') === 'knowledge'}>
              <Editor key={entry.id} version={detail.data} />
            </div>
            {params.get('tab') === 'knowledge' && (
              <Knowledge key={entry.id} version={detail.data} />
            )}
          </>
        ) : (
          <State error={detail.error} retry={() => detail.refetch()} />
        )
      ) : (
        <p>Choose a saved version.</p>
      )}
    </>
  )
}
export default function Resumes() {
  const matchJob = useLocation().state?.matchJob
  const { id } = useParams(),
    navigate = useNavigate(),
    notice = useNotice()
  const list = useQuery({ queryKey: ['cvs'], queryFn: library.list })
  const current = list.data?.find((cv) => cv.id === id)
  const [dialog, setDialog] = useState<'upload' | 'delete' | null>(null)
  const [file, setFile] = useState<File>()
  const [warning, setWarning] = useState('')
  const upload = useMutation({
    mutationFn: (doc: File) => library.upload(doc, id),
    retry: false,
    onSuccess: async (result) => {
      client.setQueryData(['cv', result.resumeId, result.id], result)
      await Promise.all([
        client.invalidateQueries({ queryKey: ['cvs'] }),
        client.invalidateQueries({
          queryKey: ['cv', result.resumeId],
          exact: true,
        }),
      ])
      setDialog(null)
      setFile(undefined)
      navigate('/resumes/' + result.resumeId + '?version=' + result.id)
    },
  })
  const remove = useMutation({
    mutationFn: () => library.remove(id!),
    onSuccess: () => {
      setDialog(null)
      navigate('/resumes', { replace: true })
      client.removeQueries({ queryKey: ['cv', id] })
      void client.invalidateQueries({ queryKey: ['cvs'] })
      notice('CV deleted')
    },
  })
  function close() {
    if (upload.isPending || remove.isPending) return
    setDialog(null)
    setWarning('')
    setFile(undefined)
    upload.reset()
    remove.reset()
  }
  function select(file?: File) {
    setFile(undefined)
    setWarning('')
    upload.reset()
    if (!file) return
    if (!/\.(pdf|docx)$/i.test(file.name))
      return setWarning('Select a PDF or DOCX file.')
    if (!file.size || file.size > 5 * 1024 * 1024)
      return setWarning('Select a non-empty file up to 5 MB.')
    setFile(file)
  }
  if (!list.data)
    return <State error={list.error} retry={() => list.refetch()} />
  const add = (
    <Button onClick={() => setDialog('upload')}>
      <Upload size={17} />
      {id ? 'New version' : 'Upload CV'}
    </Button>
  )
  return (
    <>
      {id && (
        <Link
          className="link inline-flex gap-2 items-center mb-5"
          to="/resumes"
        >
          <ArrowLeft size={16} />
          All CVs
        </Link>
      )}
      {matchJob && (
        <Link
          className="link ml-4"
          to={'/jobs/' + encodeURIComponent(matchJob) + '/matches'}
          state={{ cv: id }}
        >
          Return to match
        </Link>
      )}
      <div className="pageHead row cvHead">
        <h1>{id ? (current?.name ?? 'CV unavailable') : 'My CVs'}</h1>
        {(current || (!id && list.data.length > 0)) && (
          <div className="row">
            {current && (
              <Button className="plain red" onClick={() => setDialog('delete')}>
                <Trash2 size={17} />
                Delete
              </Button>
            )}
            {add}
          </div>
        )}
      </div>
      {id ? (
        current ? (
          <History id={id} />
        ) : (
          <p>We couldn’t find this CV in your account.</p>
        )
      ) : list.data.length ? (
        <div className="card cvList">
          {list.data.map((cv) => (
            <Link key={cv.id} to={'/resumes/' + cv.id}>
              <FileText className="text-brand" size={24} />
              <div>
                <b>{cv.name}</b>
                <small>
                  Version {cv.latestVersion} · {date(cv.updatedAt)}
                </small>
              </div>
              <ChevronRight size={18} />
            </Link>
          ))}
        </div>
      ) : (
        <section className="card state cvEmpty">
          <FileUp size={38} />
          <h2>Upload your first CV</h2>
          <p>
            Turn a PDF or Word document into editable sections. Keep different
            versions for different applications.
          </p>
          {add}
          <small>PDF or DOCX · Up to 5 MB</small>
        </section>
      )}
      {dialog === 'upload' && (
        <Panel
          small
          title={id ? 'Upload a new version' : 'Upload CV'}
          close={close}
        >
          <label
            className="dropZone"
            onDragOver={(e) => e.preventDefault()}
            onDrop={(e) => {
              e.preventDefault()
              if (!upload.isPending) select(e.dataTransfer.files[0])
            }}
          >
            <Upload />
            <span>{file?.name || 'Choose a file or drop it here'}</span>
            <small>PDF or DOCX · Up to 5 MB</small>
            <input
              type="file"
              aria-label="Choose CV"
              accept=".pdf,.docx"
              disabled={upload.isPending}
              onChange={(e) => select(e.target.files?.[0])}
            />
          </label>
          <p>
            We save the file name, extracted text and your edits. Keep the
            original file on your device. Scanned images need OCR first.
          </p>
          {warning && (
            <p className="error" role="alert">
              {warning}
            </p>
          )}
          <ErrorText error={upload.error} />
          <Button
            disabled={!file}
            busy={upload.isPending}
            onClick={() => file && upload.mutate(file)}
          >
            {upload.isPending ? 'Reading CV…' : 'Upload and review'}
          </Button>
        </Panel>
      )}
      {dialog === 'delete' && (
        <Panel small title="Delete CV?" close={close}>
          <p>
            Delete {current?.name}, all versions, knowledge bases, match reports
            and cover letters? This cannot be undone.
          </p>
          <ErrorText error={remove.error} />
          <div className="row">
            <Button className="secondary" onClick={close}>
              Cancel
            </Button>
            <Button
              className="danger"
              busy={remove.isPending}
              onClick={() => remove.mutate()}
            >
              Delete CV
            </Button>
          </div>
        </Panel>
      )}
    </>
  )
}
