import { useState } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom'
import { useForm, useWatch } from 'react-hook-form'
import { useMutation } from '@tanstack/react-query'
import {
  ArrowRight,
  Eye,
  EyeOff,
  MailCheck,
  LockKeyhole,
  Mail,
} from 'lucide-react'
import { authenticate, useSignedIn } from './api'
import { Brand, Theme, Button, ErrorText } from './ui'

type Fields = { email: string; password: string; confirm: string }
export function Auth({ mode }: { mode: 'login' | 'register' | 'check-email' }) {
  const login = mode === 'login'
  const navigate = useNavigate(),
    location = useLocation(),
    signed = useSignedIn()
  const from = location.state?.from
  const area = new URLSearchParams(location.search).get('workspace')
  const next =
    area === 'employer'
      ? '/employer'
      : area === 'admin'
        ? '/admin'
        : (from ?? '/dashboard')
  const suffix =
    area === 'employer'
      ? '?workspace=employer'
      : area === 'admin'
        ? '?workspace=admin'
        : ''
  const [visible, setVisible] = useState(false)
  const {
    register,
    handleSubmit,
    control,
    getValues,
    formState: { errors },
  } = useForm<Fields>({ mode: 'onTouched' })
  const password = useWatch({ control, name: 'password', defaultValue: '' })
  const score =
    password.length < 8
      ? 0
      : 1 +
        Number(password.length >= 12) +
        Number(/[0-9]/.test(password)) +
        Number(/[^a-zA-Z0-9]/.test(password))
  const auth = useMutation({
    mutationFn: ({ email, password }: Fields) =>
      authenticate(
        login ? 'login' : 'register',
        email.trim(),
        password,
        !login && next.startsWith('/employer'),
      ),
    onSuccess: (ok) => {
      if (!ok)
        navigate('/check-email' + suffix, {
          replace: true,
          state: location.state,
        })
    },
  })
  if (signed) return <Navigate to={next} replace />
  return (
    <main className="auth">
      <section className="poster">
        <Brand />
        <div className="slogan">
          <h1>
            Your career journey,
            <br />
            <em>in focus.</em>
          </h1>
          <p>
            Organise opportunities, track applications
            <br className="hidden lg:block" /> and plan your next move.
          </p>
        </div>
        <div className="landscape" aria-hidden="true" />
      </section>
      <section className="authRight">
        <header>
          <Brand />
          <Theme />
        </header>
        {mode === 'check-email' ? (
          <div className="authBox stack">
            <MailCheck size={42} className="text-brand" />
            <h2>Check your email</h2>
            <p>
              Follow the link in your confirmation email, then return here to
              sign in.
            </p>
            <Link className="btn" to={'/login' + suffix} state={location.state}>
              Back to sign in
            </Link>
          </div>
        ) : (
          <div className="authBox">
            <h2>{login ? 'Welcome back' : 'Create your account'}</h2>
            <p>
              {login
                ? 'Your account determines which workspace opens.'
                : 'Start organising your job search.'}
            </p>
            <div
              className="portalTabs"
              role="group"
              aria-label="Sign-in workspace"
            >
              {[
                ['/dashboard', 'Job seeker'],
                ['/employer', 'Employer'],
                ...(login ? [['/admin', 'Admin']] : []),
              ].map(([path, name]) => (
                <Link
                  key={path}
                  aria-current={
                    (next.startsWith('/employer')
                      ? '/employer'
                      : next.startsWith('/admin')
                        ? '/admin'
                        : '/dashboard') === path
                      ? 'page'
                      : undefined
                  }
                  to={
                    '/' +
                    mode +
                    (path === '/dashboard' ? '' : '?workspace=' + path.slice(1))
                  }
                >
                  {name}
                </Link>
              ))}
            </div>
            {next.startsWith('/employer') && (
              <small>Company approval is required before posting jobs.</small>
            )}
            {next.startsWith('/admin') && (
              <small>Restricted to authorised administrators.</small>
            )}
            <form
              className="stack"
              noValidate
              onSubmit={handleSubmit((v) => auth.mutate(v))}
            >
              <div>
                <label htmlFor="email">Email address</label>
                <div className="inputIcon">
                  <Mail />
                  <input
                    id="email"
                    type="email"
                    autoComplete="email"
                    placeholder="you@example.com"
                    aria-invalid={!!errors.email}
                    {...register('email', {
                      required: 'Enter your email.',
                      pattern: {
                        value: /^[^\s@]+@[^\s@]+\.[^\s@]+$/,
                        message: 'Enter a valid email address.',
                      },
                    })}
                  />
                </div>
                <ErrorText error={errors.email} />
              </div>
              <div>
                <label htmlFor="password">Password</label>
                <div className="inputIcon">
                  <LockKeyhole />
                  <input
                    id="password"
                    type={visible ? 'text' : 'password'}
                    autoComplete={login ? 'current-password' : 'new-password'}
                    placeholder={
                      login ? 'Enter your password' : 'Create a password'
                    }
                    aria-invalid={!!errors.password}
                    {...register('password', {
                      required: 'Enter your password.',
                      validate: (v) =>
                        login || v.length >= 6 || 'Use at least 6 characters.',
                    })}
                  />
                  <button
                    className="icon"
                    type="button"
                    aria-label={visible ? 'Hide password' : 'Show password'}
                    onClick={() => setVisible(!visible)}
                  >
                    {visible ? <EyeOff /> : <Eye />}
                  </button>
                </div>
                <ErrorText error={errors.password} />
                {!login && (
                  <div className="strength">
                    <meter
                      min="0"
                      max="4"
                      value={score}
                      aria-label="Password strength"
                    />
                    <small>
                      {password
                        ? ['Weak', 'Weak', 'Fair', 'Good', 'Strong'][score]
                        : 'Use a long, unique password.'}
                    </small>
                  </div>
                )}
              </div>
              {!login && (
                <div>
                  <label htmlFor="confirm">Confirm password</label>
                  <input
                    id="confirm"
                    type={visible ? 'text' : 'password'}
                    autoComplete="new-password"
                    placeholder="Repeat your password"
                    {...register('confirm', {
                      validate: (v) =>
                        v === getValues('password') ||
                        'Passwords do not match.',
                    })}
                  />
                  <ErrorText error={errors.confirm} />
                </div>
              )}
              <ErrorText error={auth.error} />
              <Button busy={auth.isPending}>
                {login ? 'Sign in' : 'Create account'}
                <ArrowRight size={18} />
              </Button>
            </form>
            {!(login && next.startsWith('/admin')) && (
              <p className="switch">
                {login ? 'New to CareerPilot?' : 'Already have an account?'}{' '}
                <Link
                  to={(login ? '/register' : '/login') + suffix}
                  state={location.state}
                >
                  {login ? 'Create account' : 'Sign in'}
                </Link>
              </p>
            )}
          </div>
        )}
      </section>
    </main>
  )
}
