# Phases 7-9 - Job discovery, interview practice and planning

## From discovery to interview

1. Sign in and open [Discover](http://localhost:5173/discover). Enter comma-separated job titles and skills in Preferences. Each distinct title or skill match counts once. Newer postings win ties.
2. Filter by location, work arrangement, job type, posting date, overlapping salary range and visa needs. Graduate matches the title. Salary comparisons require a recognised annual NZD range. Visa filters recognise only certain explicit statements. Strict filters exclude unknown values. Confirm eligibility with the employer.
3. For Semantic sort, review your query, the first eight titles and the first 1,200 characters of each description. After confirmation, the provider generates embeddings. The server sorts these candidates by cosine similarity. This score measures query relevance, not CV fit. Vectors last for one request and the CV stays private.
4. Save job checks the original URL for duplicates. Analyze Match opens CV selection, evidence retrieval, eligibility checks and cover letter consent.
5. In [Practice](http://localhost:5173/practice), select a job. Select a completed report to prioritise one of its questions or use job-specific prompts. Sessions cover motivation, technical skills and behaviour. Self-review provides general tips. For AI feedback, check the question, answer and provider each time. Choosing AI on question three adds a follow-up. Verify the feedback. Your account stores questions, answers and comments. You can delete a session. Save your answer before switching jobs.
6. Open [Planner](http://localhost:5173/planner). Stage changes replace previous tasks and manual adjustments. Completing practice started during the current interview stage marks the practice task complete. Dashboard flags due and overdue tasks. Dates use browser local time and save when the field loses focus. Edit and copy follow-up and thank-you drafts locally. Sending email and applying remain manual.

| Stage | Suggested tasks | Days after entering stage |
|---|---|---|
| Saved | Check requirements, review letter, verify application link | 0, 1, 2 |
| Applied | Check replies, prepare follow-up | 5, 7 |
| Interview | Practise, confirm time, draft thank-you note | 0, 1, 2 |
| Offer | Review terms, plan response | 0, 2 |
| Rejected / Withdrawn | Stop reminders | None |

Adjust suggested dates to real deadlines. Download calendar exports unfinished tasks for the selected jobs as an .ics file with task names, job references and all-day reminders. It excludes CVs, contact details and interview answers. Your calendar handles reminders after import. The file does not sync.

## Sources and operation

The [Ashby Job Postings API](https://developers.ashbyhq.com/docs/public-job-posting-api) supplies public Xero, Halter and Tracksuit listings. Jobs must be listed, meet New Zealand location rules and have a verifiable Ashby domain and job ID. SEEK, LinkedIn and Trade Me are outside this integration. Coverage and availability can change. Check usage rights before commercial release.

An ASP.NET Core BackgroundService checks the cache every ten minutes. Lists load on demand and normally remain cached for 30 minutes. Partial failures identify unavailable sources. If all sources fail, the app warns users and may show cached records up to three hours old. Each instance rebuilds its cache after restart. Saved snapshots remain when original listings expire.

The agent adds SearchJobs, DiscoverJobs, FilterJobs, RecommendNewJobs, GetJobDetails and SaveJob. Searches combine saved filters with English keywords from the model and return up to ten unsaved jobs. The model receives counts and status only. Click the card to save. See the [agent guide](agent.md) for other tools.

## API

All routes require sign-in and use the /api/v1/career prefix.

| Method and path | Purpose |
|---|---|
| GET discover | Preferences, candidates, refresh time, source status and embedding model |
| PUT preferences | Save preferences |
| POST discover/{key} | Save a job from server listings |
| POST semantic | Rank by embeddings with separate consent |
| GET practice/{job} | Read session history |
| POST practice/{job}?report={id} | Start practice with an optional report |
| POST practice/{id}/answer | Submit an answer with revision. A null approval selects self-review. |
| DELETE practice/{id} | Delete a session |
| GET plans | Read current stage plans |
| PATCH plans/{job} | Edit tasks using the stage timestamp and revision |

Apply CareerWorkspace before deployment. It adds jobs.source_url, applications.plan, search_profiles and practice_sessions. EF scopes personal records by user and practice by job ownership. RLS denies direct access by default and blocks anon and authenticated. The server connection needs access to the private schema.

## Tests

Run `dotnet test`. Set CAREERPILOT_CAREER_TEST=1 for live job feeds, PostgreSQL and Zhipu. The test uses synthetic jobs and answers and rolls back the transaction. Configure a development database and Zhipu key. Charges may apply. Browser tests use isolated fixtures. In frontend run `npm.cmd run lint`, `npm.cmd run build`, `npm.cmd run test:unit` and `npm.cmd test`.


Requirement extraction and matching validate source text and quotes. If a structured response fails content checks, the server retries once with the same model. This can increase costs. A second failure stops analysis without saving an unverified report as successful.
