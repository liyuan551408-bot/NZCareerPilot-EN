import { Notice, useNotice } from './utils'
import { useState, useEffect, lazy, Suspense } from 'react'
import {
  BrowserRouter,
  Routes,
  Route,
  NavLink,
  Link,
  Navigate,
  Outlet,
  useLocation,
  useNavigate,
} from 'react-router-dom'
import { QueryClientProvider, useMutation } from '@tanstack/react-query'
import {
  Compass,
  CalendarCheck,
  MessagesSquare,
  LayoutDashboard,
  Sparkles,
  FileText,
  BriefcaseBusiness,
  LogOut,
  CircleUserRound,
  Settings2,
} from 'lucide-react'
import { client, useSignedIn, useProfile, api, signOut } from './api'
import { Auth } from './Auth'
import './career.css'
import './portal.css'
const Portal = lazy(() => import('./Portal'))
const Discover = lazy(() => import('./Discover'))
const Planner = lazy(() => import('./Planner'))
const Practice = lazy(() => import('./Practice'))
const Dashboard = lazy(() => import('./Dashboard'))
const Jobs = lazy(() => import('./Jobs'))
const Agent = lazy(() => import('./Agent'))
const Matches = lazy(() => import('./Matches'))
const Resumes = lazy(() => import('./Resumes'))
import { Brand, Button, State, Theme, ErrorText } from './ui'

function Workspace() {
  const profile = useProfile()
  const { pathname } = useLocation()
  const role =
    profile.data?.workspace ?? (profile.data?.isAdmin ? 'Admin' : 'Seeker')
  const employer = role === 'Employer'
  const admin = role === 'Admin'
  const enrolling = role === 'Seeker' && profile.data?.employerRegistration
  const area = employer
    ? '/employer'
    : admin
      ? '/admin'
      : enrolling
        ? '/company-registration'
        : '/dashboard'
  const navigate = useNavigate()
  const [message, setMessage] = useState('')
  useEffect(() => {
    if (message) {
      const timer = setTimeout(() => setMessage(''), 3500)
      return () => clearTimeout(timer)
    }
  }, [message])
  const logout = () => {
    signOut()
    navigate('/login', { replace: true })
  }
  if (!profile.data)
    return <State error={profile.error} retry={() => profile.refetch()} />
  const path = pathname.toLowerCase().replace(/\/+$/, '')
  const allowed =
    admin || employer || enrolling
      ? path === area || (!enrolling && path.startsWith(area + '/'))
      : !/^\/(admin|employer|company-registration)(\/|$)/.test(path)
  if (!allowed && path !== '/settings/profile')
    return <Navigate to={area} replace />
  return (
    <Notice.Provider value={setMessage}>
      <div className="workspace">
        <aside>
          <Brand />
          <nav aria-label="Workspace">
            {enrolling ? (
              <NavLink to={area}>
                <BriefcaseBusiness />
                Company registration
              </NavLink>
            ) : employer || admin ? (
              <>
                <NavLink end to={area}>
                  <LayoutDashboard />
                  {employer ? 'Company' : 'Companies'}
                </NavLink>
                <NavLink to={area + '/jobs'}>
                  <BriefcaseBusiness />
                  Postings
                </NavLink>
                <NavLink to={area + (admin ? '/audit' : '/applicants')}>
                  <FileText />
                  {admin ? 'Audit log' : 'Applicants'}
                </NavLink>
              </>
            ) : (
              <>
                <NavLink to="/dashboard">
                  <LayoutDashboard />
                  Dashboard
                </NavLink>
                <NavLink to="/discover">
                  <Compass />
                  Discover
                </NavLink>
                <NavLink to="/jobs">
                  <BriefcaseBusiness />
                  Jobs
                </NavLink>
                <NavLink to="/resumes">
                  <FileText />
                  CVs
                </NavLink>
                <NavLink to="/practice">
                  <MessagesSquare />
                  Practice
                </NavLink>
                <NavLink to="/planner">
                  <CalendarCheck />
                  Planner
                </NavLink>
                <NavLink to="/agent">
                  <Sparkles />
                  Agent
                </NavLink>
                <NavLink to="/settings/profile">
                  <CircleUserRound />
                  Profile
                </NavLink>
              </>
            )}
          </nav>
          <div className="account">
            <Theme />
            <button className="signout" onClick={logout} aria-label="Sign out">
              <LogOut />
              <span>Sign out</span>
            </button>
          </div>
        </aside>
        <main className="content">
          <div className="topline">
            <span className="workspacePicker">
              {admin
                ? 'Admin'
                : employer || enrolling
                  ? 'Employer'
                  : 'Job seeker'}
            </span>
            <Link to="/settings/profile">
              <Settings2 size={17} />
              {profile.data?.displayName || profile.data?.email || 'Account'}
            </Link>
          </div>
          <Suspense fallback={<State />}>
            <Outlet />
          </Suspense>
        </main>
        {message && (
          <div className="toast" role="status">
            {message}
          </div>
        )}
      </div>
    </Notice.Provider>
  )
}
function Protected() {
  const signed = useSignedIn(),
    location = useLocation()
  return signed ? (
    <Workspace />
  ) : (
    <Navigate
      to="/login"
      replace
      state={{ from: location.pathname + location.search }}
    />
  )
}
function Profile() {
  const { data } = useProfile(),
    notify = useNotice()
  const update = useMutation({
    mutationFn: api.rename,
    onSuccess: (value) => {
      client.setQueryData(['me'], value)
      notify('Profile saved')
    },
  })
  return (
    <>
      <h1>Profile</h1>
      <div className="jstrip mt-4">
        {!data?.isAdmin &&
          data?.workspace !== 'Employer' &&
          !data?.employerRegistration && (
            <Link className="link" to="/applications">
              My applications
            </Link>
          )}
      </div>
      <form
        className="card stack max-w-xl mt-7"
        onSubmit={(e) => {
          e.preventDefault()
          update.mutate(
            String(new FormData(e.currentTarget).get('name')).trim(),
          )
        }}
      >
        <label>
          Email address
          <input value={data?.email || ''} readOnly />
        </label>
        <label>
          Display name
          <input
            name="name"
            maxLength={80}
            defaultValue={data?.displayName ?? ''}
            required
            pattern=".*\S.*"
          />
        </label>
        <label>
          Account ID
          <input readOnly value={data?.id || ''} />
        </label>
        <ErrorText error={update.error} />
        <Button busy={update.isPending}>Save changes</Button>
      </form>
    </>
  )
}
export default function App() {
  return (
    <QueryClientProvider client={client}>
      <BrowserRouter>
        <Routes>
          {(['login', 'register', 'check-email'] as const).map((mode) => (
            <Route
              key={mode}
              path={'/' + mode}
              element={<Auth key={mode} mode={mode} />}
            />
          ))}
          <Route element={<Protected />}>
            {[
              '/company-registration',
              '/employer',
              '/employer/jobs',
              '/employer/applicants',
              '/admin',
              '/admin/jobs',
              '/admin/audit',
              '/applications',
              '/opportunities/:id',
            ].map((path) => (
              <Route key={path} path={path} element={<Portal />} />
            ))}
            <Route path="/discover" element={<Discover />} />
            <Route path="/practice/:job?" element={<Practice />} />
            <Route path="/planner" element={<Planner />} />
            <Route path="/dashboard" element={<Dashboard />} />
            <Route path="/jobs" element={<Jobs />} />
            <Route path="/jobs/new" element={<Jobs mode="new" />} />
            <Route path="/jobs/:id" element={<Jobs mode="detail" />} />
            <Route path="/jobs/:id/matches/:reportId?" element={<Matches />} />
            <Route path="/jobs/:id/edit" element={<Jobs mode="edit" />} />
            <Route path="/resumes/:id?" element={<Resumes />} />
            <Route path="/agent/:threadId?" element={<Agent />} />
            <Route path="/settings/profile" element={<Profile />} />
          </Route>
          <Route path="/" element={<Navigate to="/dashboard" replace />} />
          <Route
            path="*"
            element={
              <main className="state">
                <h1>Page not found</h1>
                <Link to="/" className="btn">
                  Back to CareerPilot
                </Link>
              </main>
            }
          />
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  )
}
