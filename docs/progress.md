# Development log

## 2026-12-22 - Manual job management

The .NET 10 solution supports creating, reading, updating, deleting and filtering jobs and checking service health. Five unit tests and two HTTP integration tests passed.

## Trace an update request

1. Set a breakpoint in JobsController.Update in the API project. ASP.NET Core binds JSON to JobRequest. The DTO excludes creation time from client edits.
2. Step into JobService.Update in Application. Dependency injection supplies IJobRepository to retrieve the existing job.
3. Inspect the JobPosting constructor in Domain. A nullable decimal represents an undisclosed salary with null. Zero remains valid. Validation exceptions stop the save.
4. Revise uses a C# record with expression to copy validated values while retaining the ID and creation time. Private init accessors restrict assignments to those properties.
5. JobRepository in Infrastructure writes to PostgreSQL through SaveChangesAsync. The repository and CareerDbContext are request-scoped. AsNoTracking prevents the original and revised objects from competing for tracking in one context.

## Exercise

In JobsApiTests.cs, create a job with a salary range. Send a PUT request without salary fields, then GET the job. Verify both values are null and the creation time is unchanged. Run `dotnet test --filter JobsApiTests`.

## 2026-12-22 - PostgreSQL persistence

Supabase SQL applied InitialJobs to the careerpilot schema. __EFMigrationsHistory records the version. Both tables use RLS and block anonymous access. The migration uses the Supabase anon and authenticated roles. At this stage SourceType was fixed to Manual.

Restore the EF CLI with `dotnet tool restore`. Check for model drift with `dotnet ef migrations has-pending-model-changes --project backend/src/NZCareerPilot.Infrastructure --startup-project backend/src/NZCareerPilot.Api`.

Cloud SQL checks covered reads, writes and salary constraints. The local API used temporary fictional jobs in Supabase PostgreSQL for these checks.

1. Check database health, POST a job, restart the API and retrieve the same title and salary minimum by ID.
2. Combine a lowercase keyword with an uppercase location fragment and verify the result.
3. Update the maximum and confirm the creation time is unchanged. A minimum above the maximum returned 400 and preserved the previous value.
4. Deletion returned 204. Fetching the deleted job returned 404. Database health remained good.

These checks preceded authentication.

## 2026-12-22 - Supabase Auth and job ownership

JobOwnership ran on an empty jobs table. The required owner_id references auth.users. Account deletion cascades to jobs. Display names live in Supabase user metadata and grant no permissions.

Follow sub from OnTokenValidated in Authentication.cs through request-scoped ICurrentUser to JobService and CareerDbContext. HasQueryFilter scopes reads. IsConcurrencyToken includes the original owner_id in updates and deletes. The development postgres connection can bypass RLS, so application filters remain necessary. Configure a restricted role, user context and HTTPS before launch.

Five unit tests and five integration tests passed. Temporary ES256 signatures and two identities covered cross-account requests and forged ownerId values. Cloud checks verified foreign keys, RLS and policies. The live API returned 401 without credentials. Email confirmation, sign-in, profile changes and authenticated cloud job operations were pending at this milestone. See the README.

Exercise - Add an all-zero GUID sub to RejectsUntrustedIdentities in AuthenticationTests.cs. Run `dotnet test --filter RejectsUntrustedIdentities` and locate the rejection.

## Phase 2, task 2.2 - React setup

The frontend uses Vite, React, strict TypeScript and Tailwind CSS. The development server proxies /api and /health to port 5144. A temporary connection page called real health endpoints. Browser tests simulated database failure and recovery. Task 2.3 covered theming and design tokens.

Exercise - On the original connection page, select Check again in the browser Network panel and inspect both requests. Read vite.config.ts to explain why the browser uses 5173 while the API listens on 5144.

## Phase 2, tasks 2.3-2.14 - Job search workspace

Registration and sign-in replaced the temporary page. This phase added email confirmation guidance, token refresh, profile editing, Dashboard, job lists and the board. Matching and Career Agent followed later. See [frontend setup](../frontend/README.md).

### Follow a drag operation

1. The Motion handle and status menu in Jobs.tsx call one mutation. TanStack Query preserves the old value, displays an optimistic update, restores it on failure and refreshes statistics and activity.
2. api.ts attaches tokens, combines concurrent refreshes and validates JSON. Signing out clears the in-memory session and query cache.
3. ApplicationsController validates the enum. ApplicationTracker uses the CareerDbContext user filter. One SaveChangesAsync writes the status and activity. updated_at detects concurrent changes.
4. ApplicationTracking creates one application per job and keeps its status history. Dashboard counts current stages separately from cumulative applications.

### Verification scope

Backend tests covered isolation and status changes. A PostgreSQL read-only test exercised real queries. Isolated browser fixtures covered registration, sessions, job operations, dragging, conflict recovery and accessibility. This phase sent no registration emails and performed no authenticated end-to-end writes with real users. Remaining deployment checks included Supabase email redirects, real sign-in and a restricted database role.

## Phase 3 - CV versions and review

CVs added uploads, history, side-by-side review, saving and cascading deletion. DocumentReader handles formats, ResumeParser extracts four sections by heading and ResumeLibrary persists versions by owner. Each version retains its source text independently of edits. Vector search and matching came later.

Browser tests used isolated API data. ASP.NET Core tests used generated PDFs, DOCX files and an isolated database. PostgreSQL read-only tests covered lists and versions. No private CVs or cloud CV writes were involved.

Exercise - Add an English heading to ResumeParser and write a database-independent test. Check where its paragraphs go and verify the next heading ends the section.

## Phase 3 - Optional AI review

OpenAiResumeExtractor requests line numbers through a strict Responses API JSON Schema. ResumeExtractionController checks consent, ownership, configuration and length. Preview leaves the database unchanged. Users compare suggestions, apply selected fields to a draft and save separately. Manual review remains available without a key.

Isolated HTTP handlers tested access denial, consent, preview isolation and invalid output. Live OpenAI checks with a development key and synthetic text remained pending.

## Phase 3 - Zhipu GLM-4-Flash

Zhipu glm-4-flash became the default. Both providers share LineResumeExtractor validation. Confirmation must echo the configured provider and model to prevent stale consent. A live Zhipu test used a generated bilingual DOCX, test identity and isolated database. All four sections passed. OpenAI used mock responses.

## Phase 4 - CV knowledge and semantic search

ResumeKnowledge and KnowledgePolicyIndexes added Zhipu embedding-3 with 1,024 dimensions. glm-4-flash selects evidence and the server returns source quotes. Edits invalidate the index and rebuilding requires consent. See [Architecture and endpoints](knowledge.md).

Live Zhipu and PostgreSQL tests used synthetic PDFs, DOCX files and rolled-back transactions. Coverage included bilingual retrieval, missing evidence, isolation, cancellation, caching, renewed consent, reindexing after edits and deletion. Browser fixtures covered 375px dark and 1440px light views. OpenAI remained untested live. Further multilingual relevance testing was recommended. Matching and the agent followed later.

## Phase 5 - Job matching and skill gaps

JobMatching added five private RLS tables, Analyze Match and Match history. Background work retrieves evidence by CV version and scores it using configurable C# rules. Eligibility, minimum experience and licensing receive separate checks. Letters use independent consent, model-selected evidence and templates. Users can save, edit and copy drafts. This phase excluded scheduling and automatic applications.

Tests passed across 22 backend unit tests, 36 integration tests, three frontend unit tests and 11 Playwright scenarios. Live PostgreSQL and Zhipu used synthetic records and rollback. Browser fixtures were isolated. After adjusting minimum experience prompts, 22 unit and 33 integration tests without external AI passed again. OpenAI remained untested live. See [Matching](matching.md).

## Phase 6 - Career Agent

The CareerAgent migration introduced Semantic Kernel, seven restricted tools, thread history and separate action consent. Live Zhipu and PostgreSQL tests exercised multiple turns with synthetic data. Rollback left both thread tables clean. Results included 22 backend unit, 40 integration, three frontend unit and 14 browser tests. Three older external AI tests for CV parsing, retrieval and matching were skipped. OpenAI remained untested live. See the [agent guide](agent.md).

## Phases 7-9 - Discovery, practice and planning

CareerWorkspace added Ashby jobs from Xero, Halter and Tracksuit. Discover supports filtering and optional semantic sorting. The agent gained six tools. Practice uses report questions, feedback and self-review. Planner creates stage tasks with adjustable dates, follow-up drafts and calendar exports. Finishing practice updates the current interview task. See the [career guide](career.md).

The final run passed 22 backend unit, 49 integration, four frontend unit and 17 Playwright tests. The first live match rejected invalid evidence. One bounded retry and two regression tests were added before the full suite passed with external tests enabled. Live calls used Zhipu with synthetic personal data. Browser tests used isolated fixtures. OpenAI remained untested live.

## Career Agent extensions

AgentStudio added task decomposition, five roles, review and recovery, explicit memory and resumable background work. See [Tasks and memory](agent-studio.md). Regression results included 22 backend unit, 57 integration, four frontend unit and 20 Playwright tests. After adding record checks on resume, eight agent tests passed again with live Zhipu and PostgreSQL. After screenshot updates, the frontend build and three new browser scenarios passed. Scheduling tests covered queuing, due times and cancellation without a continuous multi-day run. OpenAI remained untested live.
