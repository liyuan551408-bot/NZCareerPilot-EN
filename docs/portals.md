# Accounts and hiring workflows

All workspaces use Supabase Auth. The API checks the verified user ID against the administrator list first, then checks company ownership. Other users default to job seeker access. Choosing the wrong sign-in tab or opening another role's URL redirects you to your home page. The API rejects unauthorised workspace requests with 403. Everyone can edit their profile.

- Job seekers sign in at `/login`. Discover lists published jobs and Applications tracks submissions. Saving a job in Jobs keeps a personal record. Applying requires a separate submission.
- Employers register or sign in at `/login?workspace=employer`. Each account can manage one company. The registration preference only opens the form. Submitting company details moves a non-admin account to the employer workspace and removes access to job seeker tools. Pending, declined and suspended companies retain this role. Once approved, employers can submit postings for review, close jobs, view their own applicants and record interviews, offers or rejections.
- Administrators sign in at `/login?workspace=admin`. They review companies and jobs, suspend or restore companies and inspect the latest 100 moderation events. They cannot review their own company or jobs. Verify company ownership and contacts independently. A website and email alone do not establish ownership.

## Set up the first administrator

Register, sign in and copy the Account ID from Profile. From the repository root, replace the placeholder with the trusted account UUID.

```powershell
dotnet user-secrets set "Portal:AdminIds" "<UUID>" --project backend/src/NZCareerPilot.Api
```

Restart the development API and reload the page. In deployment, use the server environment variable `Portal__AdminIds`. Supply all UUIDs separated by commas. Setting the value replaces the entire list. An empty list grants no administrator access. Restart the API after revoking access too.

## Applicant privacy

After submission, the employer sees the applicant's name, email, message and selected CV text snapshot. Later CV edits or deletion leave the snapshot intact. Each account can apply once per job. Withdrawal clears personal fields from the submission. It cannot recall copies already made. Suspension hides the company's jobs and blocks access to submissions. Moderation endpoints exclude applicant details.

## Storage and verification

HiringPortals creates companies, openings, submissions and moderation_log with RLS and blocks direct client access. Routes under `/api/v1/portal` check identity, ownership, state and revision. Concurrent changes return 409.

Run `dotnet test -c Release --filter FullyQualifiedName~JobsApiTests.Portal`. Configure a development database and set `CAREERPILOT_POSTGRES_TEST=1` for PostgreSQL rollback tests. In frontend, run `npm.cmd test -- -g "hiring portals"` for browser tests with a mock API.
