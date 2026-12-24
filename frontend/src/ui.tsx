import { useEffect, useState, type ButtonHTMLAttributes } from 'react'
import { Link } from 'react-router-dom'
import {
  Monitor,
  Sun,
  Moon,
  Plus,
  RefreshCw,
  BriefcaseBusiness,
  LoaderCircle,
} from 'lucide-react'
import { stages, type Item, type Stage } from './api'

export function Brand() {
  return (
    <div className="brand">
      <img width="36" height="36" src="/favicon.svg" alt="" />
      NZ CareerPilot
    </div>
  )
}
export function Theme() {
  const modes = ['System', 'Light', 'Dark']
  const [mode, set] = useState(
    () => localStorage.getItem('appearance') || 'System',
  )
  useEffect(() => {
    const media = window.matchMedia('(prefers-color-scheme: dark)')
    const apply = () => {
      document.documentElement.dataset.theme =
        mode === 'System' ? (media.matches ? 'Dark' : 'Light') : mode
    }
    apply()
    media.addEventListener('change', apply)
    localStorage.setItem('appearance', mode)
    return () => media.removeEventListener('change', apply)
  }, [mode])
  const Icon = mode === 'System' ? Monitor : mode === 'Dark' ? Moon : Sun
  return (
    <label className="theme">
      <Icon size={17} />
      <span>{mode}</span>
      <select
        aria-label="Appearance"
        value={mode}
        onChange={(e) => set(e.target.value)}
      >
        {modes.map((m) => (
          <option key={m}>{m}</option>
        ))}
      </select>
    </label>
  )
}
export function Button({
  busy,
  children,
  className = '',
  disabled,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { busy?: boolean }) {
  return (
    <button
      className={'btn ' + className}
      disabled={busy || disabled}
      aria-busy={busy}
      {...props}
    >
      {busy && <LoaderCircle className="spin" size={16} />}
      {children}
    </button>
  )
}
export function ErrorText({ error }: { error?: { message?: string } | null }) {
  return error ? (
    <p role="alert" className="error">
      {error.message}
    </p>
  ) : null
}
export function State({
  error,
  retry,
}: {
  error?: { message?: string } | null
  retry?: () => void
}) {
  return (
    <div className="state">
      {error ? (
        <>
          <ErrorText error={error} />
          {retry && (
            <Button className="secondary" onClick={retry}>
              <RefreshCw size={16} />
              Try again
            </Button>
          )}
        </>
      ) : (
        <p role="status">Loading…</p>
      )}
    </div>
  )
}
export function AddJob() {
  return (
    <Link to="/jobs/new" className="btn">
      <Plus size={18} />
      Add job
    </Link>
  )
}
export function Empty() {
  return (
    <div className="state empty">
      <BriefcaseBusiness size={30} />
      <h3>Save your first opportunity</h3>
      <p>Add a job to start tracking your search.</p>
      <AddJob />
    </div>
  )
}
export function Badge({ stage }: { stage?: Stage }) {
  return (
    <span className="badge" data-stage={stage}>
      {stage ?? 'Untracked'}
    </span>
  )
}
export function Status({
  item,
  change,
  busy,
}: {
  item: Item
  change: (status: Stage) => void
  busy: boolean
}) {
  return (
    <label className="stage">
      <Badge stage={item.status} />
      <select
        disabled={busy || !item.status}
        aria-label={'Status for ' + item.title}
        value={item.status ?? ''}
        onChange={(e) => change(e.target.value as Stage)}
      >
        {stages.map((s) => (
          <option key={s}>{s}</option>
        ))}
      </select>
    </label>
  )
}
