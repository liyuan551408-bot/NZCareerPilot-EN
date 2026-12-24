# NZ CareerPilot

NZ CareerPilot helps international students in New Zealand manage their job search. Supabase Auth handles email accounts, ASP.NET Core validates JWTs, and EF Core scopes access to jobs in Supabase PostgreSQL by user. Use the HTTP examples below only for local development.

## Run locally

Start the API first. In a second terminal, open the frontend directory and run `npm.cmd ci` followed by `npm.cmd run dev`. See the [frontend guide](frontend/README.md).

Install the .NET 10 SDK and work from the repository root. For the first connection, run `./scripts/Connect-Supabase.ps1` and enter the raw database password at the hidden prompt. The default role is postgres. Use `-Role` for a dedicated role with appropriate permissions. The script validates the CA file and enables VerifyFull. It saves the connection string in unencrypted .NET User Secrets for development. Alternatively, supply an Npgsql connection string through `ConnectionStrings__CareerPilot`.

The development database has migrations through HiringPortals. See [Accounts, administrator setup and hiring](docs/portals.md).

The default tests use EF InMemory, temporary signing keys and a mock authentication service. To include PostgreSQL read and rollback tests, configure the connection and set `CAREERPILOT_POSTGRES_TEST=1` before running the tests.

```powershell
dotnet build
dotnet test --no-build
dotnet run --project backend/src/NZCareerPilot.Api
```

## Registration and sign-in

Open another PowerShell window at the repository root. For a new account, run `$registration = .\scripts\Account.ps1 register` and confirm your email before signing in. Existing users can sign in directly. Use your account password and keep the database password separate. Assign the result to a variable to keep tokens out of the terminal.

| Method | Endpoint | Request and response |
| --- | --- | --- |
| POST | /api/v1/auth/register | Submit email and password. Returns 202 if email confirmation is required. |
| POST | /api/v1/auth/login | Submit email and password to receive accessToken, refreshToken and expiresIn. |
| POST | /api/v1/auth/refresh | Send refreshToken and replace both tokens with the returned values. |
| GET | /api/v1/auth/me | Returns id, email, displayName, workspace, isAdmin and employerRegistration. |
| PUT | /api/v1/auth/me | Update displayName, up to 80 characters. |

Profile and job requests require `Authorization: Bearer <accessToken>`. Missing or expired credentials return 401. Jobs that do not exist or belong to another user return 404. Run this example with a job seeker account and fictional data.

```powershell
$base = 'http://localhost:5144'
Invoke-RestMethod "$base/health"
Invoke-RestMethod "$base/health/database"
$headers = .\scripts\Account.ps1 login
Invoke-RestMethod "$base/api/v1/auth/me" -Headers $headers
$body = @{
    title = 'Graduate Developer'
    company = 'Example Test Ltd'
    location = 'Auckland'
    description = 'C# and ASP.NET Core'
} | ConvertTo-Json
$job = Invoke-RestMethod "$base/api/v1/jobs" -Headers $headers -Method Post -ContentType 'application/json' -Body $body
Invoke-RestMethod "$base/api/v1/jobs?keyword=graduate&location=auckland" -Headers $headers
Invoke-RestMethod "$base/api/v1/jobs/$($job.id)" -Headers $headers
Invoke-RestMethod "$base/api/v1/jobs/$($job.id)" -Headers $headers -Method Delete
```

## Jobs and application tracking

Creating a job also saves an application with the same ID and an initial status of Saved. Deleting the job removes its application and activity history.

| Method | Endpoint | Purpose |
| --- | --- | --- |
| GET | /api/v1/applications | List jobId, status and updatedAt for the current user. |
| PATCH | /api/v1/applications/{jobId}/status | Send `{"status":"Applied"}`. Allowed values are Saved, Applied, Interview, Offer, Rejected and Withdrawn. |
| GET | /api/v1/activities | Return the latest 20 events with id, jobId, status and occurredAt. |

All three endpoints require authentication. Repeating a status creates no event. Invalid statuses return 400, missing or inaccessible records return 404, and concurrent updates return 409.

| Method | Endpoint | Success response |
| --- | --- | --- |
| POST | /api/v1/jobs | 201 with the job and a Location header |
| GET | /api/v1/jobs | 200 with the newest jobs first |
| GET | /api/v1/jobs/{id} | 200 with the job |
| PUT | /api/v1/jobs/{id} | 200 after replacing all editable fields |
| DELETE | /api/v1/jobs/{id} | 204 with an empty body |

Use keyword to search the title, company or description and location to filter by place. Both filters support case-insensitive partial matches and apply together.

POST and PUT require nonblank title, company, location and description. Both salaryMin and salaryMax are optional and must be nonnegative when supplied. The minimum cannot exceed the maximum. PUT clears omitted salary fields. The server generates id, createdAt and sourceType. Invalid input returns 400 and missing jobs return 404.

[Development notes and exercises](docs/progress.md)

## Phase 3 - CV management and text extraction

Sign in and open [My CVs](http://localhost:5173/resumes). Choose Upload CV for a separate CV or New version to append a revision. Compare the extracted text with Education, Work experience, Projects and Technical skills. Select Save review before leaving or switching versions. Deleting a CV removes all versions.

Upload a multipart/form-data field named file. Limits are 5 MiB per upload, 100,000 extracted characters, 30 PDF pages and 4 MB of main DOCX XML. PdfPig reads PDFs in content order. DOCX extraction reads the document body XML. The parser recognises common English and Chinese headings. Check unusual headings and multi-column layouts manually. Images receive no OCR. Storage includes the filename, text, reviewed fields and version metadata only. Upload and manual review run locally without AI.

| Method | Endpoint | Purpose |
| --- | --- | --- |
| GET | /api/v1/resumes | List CVs for the current account. |
| POST | /api/v1/resumes | Upload and parse the first version. |
| POST | /api/v1/resumes/{id}/versions | Append and parse a version. |
| GET | /api/v1/resumes/{id}/versions | List versions from newest to oldest. |
| GET | /api/v1/resume-versions/{id} | Read extracted and reviewed text. |
| PUT | /api/v1/resume-versions/{id}/review | Replace education, experience, projects and skills. |
| DELETE | /api/v1/resumes/{id} | Permanently delete the CV and all versions. |

These endpoints require a bearer token. Other users' records return 404 and parsing failures return 422. The ResumeLibrary migration created the tables in the careerpilot schema on Supabase. Before public deployment, isolate untrusted document parsing in a separate process, set CPU and memory limits and test with real accounts.


## Job matching and skill gaps

Open a job in Jobs, choose Analyze Match and select an indexed CV version. Match history contains previous reports and editable cover letter drafts. See [Scoring, permissions and tests](docs/matching.md).

## CV knowledge base

Open a CV version and select Knowledge Base. Preview the passages before sharing them with the named provider. Search passages sends the question only. Ask AI also shares relevant passages. See the [knowledge base guide](docs/knowledge.md).

## Optional AI review

The default provider is Zhipu with glm-4-flash. The API reads Zhipu:ApiKey or ZHIPU_API_KEY and uses Zhipu:Model. The frontend cannot configure credentials, endpoints or models. Local parsing and manual review work without a key. A provider failure never triggers an automatic switch.

To use OpenAI, set AI__Provider=OpenAI on the server and configure OPENAI_API_KEY or run ./scripts/Connect-OpenAI.ps1. The script uses unencrypted .NET User Secrets for development. Override the default gpt-5.4-mini with OpenAI__Model. Restart the API after changing environment variables. Keep keys out of the frontend and version control.

Open a version in CVs, select AI review and check the provider, model and text. Send text to Zhipu shares numbered lines of extracted text, which may include contact details. The original file, filename field and manual edits stay private. Charges may apply. Closing the preview cannot recall a request.

- GET /api/v1/resume-versions/parsing returns available, provider and model. Availability indicates only that a key is configured.
- POST /api/v1/resume-versions/{id}/parsing accepts `{"consent":true,"provider":"Zhipu","model":"glm-4-flash"}`. A configuration mismatch returns 409. Reopen the confirmation dialog. The caller must own the version. Each API instance allows five requests per user per minute and up to 30,000 characters per request.
- The model returns line numbers for education, experience, projects and skills. The server rejects malformed, empty, duplicate or out-of-range results and reconstructs suggestions from the source. Review the replacements and choose Apply selected to draft. Select Save review to persist changes.
- Default tests make no model calls. Set CAREERPILOT_ZHIPU_TEST=1 and run `dotnet test --filter LiveGlm4FlashReviewsSyntheticCv` for a live test with a synthetic bilingual document and an isolated database.

See [Zhipu JSON mode](https://docs.bigmodel.cn/cn/guide/capabilities/struct-output) and [OpenAI Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs).

## Phase 6 - Career Agent

Sign in and open [Agent](http://localhost:5173/agent). See the [agent guide](docs/agent.md) for tools, conversation storage, consent and tests.

## Phase 7-9

Use [Discover](http://localhost:5173/discover) to find jobs, [Practice](http://localhost:5173/practice) for interviews and [Planner](http://localhost:5173/planner) for tasks and reminders. See [Data sources, model consent and testing](docs/career.md).

## Career Agent extensions

Open [Agent](http://localhost:5173/agent). Use Tasks to run plans with multiple roles and Memory to save, search and select preferences across conversations. See [Consent, scheduling, costs and tests](docs/agent-studio.md).
