import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { BookOpen, Layers, Search, Sparkles } from 'lucide-react'
import { knowledge, type Action, type Passage } from './knowledge-api'
import type { Version } from './resumes-api'
import { Button, ErrorText, State } from './ui'
import { Panel } from './Panel'

function Source({
  chunk,
  cited = false,
  score,
}: {
  chunk: Passage
  cited?: boolean
  score?: number
}) {
  return (
    <details className="kbSource">
      <summary>
        [{chunk.sequence}] {chunk.section}
        {cited && <strong> · Cited</strong>}
      </summary>
      <small>
        {chunk.source} · Line {chunk.line} · Characters {chunk.start + 1}–
        {chunk.end}
        {score !== undefined && ' · Cosine ' + score.toFixed(3)}
      </small>
      <p className="whitespace-pre-wrap">{chunk.text}</p>
    </details>
  )
}
const labels = {
  build: 'Build Knowledge Base',
  retry: 'Retry indexing',
  cancel: 'Cancel indexing',
  remove: 'Remove index',
  search: 'Search passages',
  ask: 'Ask AI',
}

export function Knowledge({ version }: { version: Version }) {
  const api = knowledge(version.id)
  const [question, setQuestion] = useState('')
  const [dialog, setDialog] = useState<Action>()
  const info = useQuery({
    queryKey: ['kb-preview', version.id],
    queryFn: api.load,
    gcTime: 0,
    refetchOnWindowFocus: false,
  })
  const state = useQuery({
    queryKey: ['kb-status', version.id],
    queryFn: api.status,
    gcTime: 0,
    refetchInterval: (q) =>
      ['Queued', 'Building'].includes(q.state.data?.latest?.status ?? '')
        ? 3000
        : false,
  })
  const action = useMutation({
    mutationFn: async (mode: Action) => {
      const index = state.data!.activeId
      const result = await api.perform(
        mode,
        info.data!.settings,
        info.data!.content.sourceHash,
        state.data!,
        question.trim(),
      )
      return result ? { ...result, index } : null
    },
    gcTime: 0,
    retry: false,
    onSuccess: async (result) => {
      if (!result) await state.refetch()
    },
  })
  const refresh = () => {
    action.reset()
    void state.refetch()
    void info.refetch()
  }
  if (!info.data || !state.data || info.error || state.error)
    return <State error={info.error || state.error} retry={refresh} />
  const { settings, content } = info.data
  const { latest, activeId } = state.data
  const busy = latest?.status === 'Queued' || latest?.status === 'Building'
  const retry =
    latest?.compatible && ['Failed', 'Cancelled'].includes(latest.status)
  const usable = !!activeId && settings.available && !action.isPending
  const result = action.data?.index === activeId ? action.data : null
  const preview = (
    <div className="kbList">
      {content.chunks.map((c) => (
        <Source key={c.sequence} chunk={c} />
      ))}
    </div>
  )
  return (
    <div className="reviewGrid">
      <section className="card stack">
        <div className="row flex-wrap">
          <h2 className="flex items-center gap-2">
            <Layers size={19} />
            Vector index
          </h2>
          <strong role="status" className="kbStatus">
            {latest?.status ?? 'Not built'}
          </strong>
        </div>
        <div>
          <p>
            {settings.provider} · {settings.model}
          </p>
          <small>
            {settings.dimensions} dimensions · Version {version.number}
          </small>
        </div>
        {busy && (
          <div>
            <progress
              aria-label="Indexing progress"
              max={latest.total}
              value={latest.completed}
            />
            <small>
              {latest.completed} of {latest.total} passages embedded
            </small>
          </div>
        )}
        {latest && !latest.compatible && (
          <p>
            This index uses different AI settings. Rebuild to use the current
            model.
          </p>
        )}
        {!settings.available && (
          <p>AI is unavailable. Check the server configuration.</p>
        )}
        {latest?.status === 'Failed' && (
          <p role="alert">
            Indexing failed. Check your AI settings and try again.
          </p>
        )}
        {busy ? (
          <Button
            className="secondary"
            busy={action.isPending}
            onClick={() => action.mutate('cancel')}
          >
            Cancel indexing
          </Button>
        ) : (
          <Button
            disabled={
              !settings.available || !content.chunks.length || action.isPending
            }
            onClick={() => setDialog(retry ? 'retry' : 'build')}
          >
            {retry ? labels.retry : latest ? 'Rebuild index' : labels.build}
          </Button>
        )}
        {latest && (
          <Button
            className="secondary"
            disabled={action.isPending}
            onClick={() => setDialog('remove')}
          >
            Remove index
          </Button>
        )}
        <div>
          <h3>Passage preview · {content.chunks.length}</h3>
          <p>
            From the saved version only. Review these passages for personal
            details before sharing.
          </p>
        </div>
        {content.chunks.length ? (
          preview
        ) : (
          <p>No passages yet. Save your details under CV review.</p>
        )}
      </section>
      <section className="card stack">
        <h2 className="flex items-center gap-2">
          <BookOpen size={20} />
          Ask this CV
        </h2>
        <p>
          {activeId
            ? 'Search for related passages or ask AI to select exact quotes with citations.'
            : 'Build the index to search and ask questions about this version.'}
        </p>
        <label>
          Question
          <textarea
            rows={3}
            placeholder="Which projects show my SQL experience?"
            maxLength={500}
            value={question}
            disabled={!usable}
            onChange={(e) => {
              setQuestion(e.target.value)
              action.reset()
            }}
          />
        </label>
        <div className="flex flex-wrap gap-2">
          <Button
            disabled={!usable || !question.trim()}
            onClick={() => setDialog('ask')}
          >
            <Sparkles size={17} />
            Ask AI
          </Button>
          <Button
            className="secondary"
            disabled={!usable || !question.trim()}
            onClick={() => setDialog('search')}
          >
            <Search size={17} />
            Search passages
          </Button>
        </div>
        {action.isPending && <p role="status">{labels[action.variables]}…</p>}
        {action.error && (
          <>
            <ErrorText error={action.error} />
            <Button className="secondary" onClick={refresh}>
              Refresh knowledge base
            </Button>
          </>
        )}
        {result && (
          <div className="stack" aria-live="polite">
            {result.text && (
              <div className="kbAnswer whitespace-pre-wrap">{result.text}</div>
            )}
            <h3>Retrieved passages · {result.sources.length}</h3>
            <small>
              {version.fileName} · Version {version.number}
            </small>
            {result.sources.map((h) => (
              <Source
                key={h.chunk.sequence}
                chunk={h.chunk}
                score={h.score}
                cited={result.citations.includes(h.chunk.sequence)}
              />
            ))}
          </div>
        )}
      </section>
      {dialog && (
        <Panel title={labels[dialog]} close={() => setDialog(undefined)}>
          {dialog === 'remove' ? (
            <p>
              Delete this version’s index, match reports and cover letters, and stop pending work? Your saved CV
              stays here.
            </p>
          ) : (
            <>
              <h3>Share with {settings.provider}?</h3>
              <small>
                Version {version.number} · {settings.model} ·{' '}
                {settings.dimensions} dimensions
              </small>
              {dialog === 'ask' || dialog === 'search' ? (
                <>
                  <p>
                    {dialog === 'ask'
                      ? 'Your question and up to five CV passages will be sent for evidence selection using ' +
                        settings.generationModel +
                        '.'
                      : 'Only your question will be sent for embedding. Search runs in the database.'}
                  </p>
                  <blockquote>{question}</blockquote>
                </>
              ) : (
                <>
                  <p>
                    These saved passages may contain personal details. Indexing
                    runs in the background and may retry failed requests.
                  </p>
                  {preview}
                </>
              )}
              <small>
                API charges may apply. Your original file stays here.
              </small>
            </>
          )}
          <Button
            onClick={() => {
              action.mutate(dialog)
              setDialog(undefined)
            }}
          >
            {dialog === 'remove'
              ? 'Delete index'
              : 'Send to ' + settings.provider}
          </Button>
          <Button className="secondary" onClick={() => setDialog(undefined)}>
            Cancel
          </Button>
        </Panel>
      )}
    </div>
  )
}
