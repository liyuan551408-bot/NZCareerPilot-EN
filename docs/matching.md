# Phase 5 - Job matching

Open a saved job and choose Analyze Match. Select an indexed CV version and optionally enter Work eligibility. Review the data to share and confirm. Return through Match history. Cancellation stops future processing but cannot recall submitted requests.

## Reading a report

- The saved job supplies the title, company and location. The model extracts technical, experience, project, education, job type and work eligibility requirements with supporting quotes. Unspecified fields stay Unknown.
- Each category uses a query of up to 500 characters. Retrieval is scoped to the current user and CV version. Up to 12 distinct passages remain after merging. Select a skill or expand Evidence to check sections, lines and text. No Evidence means retrieval found no support. A relevant skill may still be present.
- Default JobMatching weights are technical skills 40, experience 25, projects 20 and education 15. Categories without requirements drop out of the denominator. Required and other criteria receive 80% and 20% when both exist. Matched earns 100%, Partial 60%, Transferable 30% and other states zero. No scorable categories means no numeric score. Reports retain evidence, a rules snapshot and model details. Reprocessing may change classifications.
- The server compares self-reported work eligibility separately. Personal information in the CV may still be shared. Conflicts or unresolved checks exclude the job from Dashboard recommendations. Confirm actual conditions with the employer.
- The model selects evidence and interview topics. The API builds recommendations and learning steps. Generate Cover Letter needs separate approval. The model selects supported fact IDs and the server uses English templates and citations. Check facts and the signature before use. The system never emails or applies automatically.

## API and storage

All endpoints require a JWT and use /api/v1. Submit versionId to jobs/{id}/matches/preview, check authorization and send consentGiven=true to jobs/{id}/matches. GET on that path returns history. Background jobs use leases and allow three attempts for transient failures.

| Path | Purpose |
|---|---|
| jobs/{id}/analysis | GET cached analysis or POST approval to analyse |
| matches/{id} | GET or DELETE a report |
| matches/{id}/cancel | POST cancellation |
| matches/{id}/evidence, skill-gaps, recommendations, interview-questions | GET individual report sections |
| matches/recommended-jobs | GET ranked completed reports, optionally by versionId |
| matches/{id}/cover-letters | GET drafts or POST separate approval to generate one. letterFor must equal the report ID. |
| cover-letters/{id} | PUT edits or DELETE a draft |
| profile/work-eligibility | GET or PUT eligibility. Set all three fields to null to clear them. |

JobMatching adds five private tables with RLS. The scheduler claims metadata using the original connection. Business queries use a restricted role inside transactions. Changes to jobs, reviewed fields or eligibility leave outdated reports available for reference. Deleting a job, CV or associated index removes related reports, evidence and drafts.

## Tests

Run `dotnet test`. In development, set CAREERPILOT_MATCH_TEST=1 and run `dotnet test --filter LiveMatchingFromSyntheticCv` for live Zhipu and database checks using a synthetic DOCX, a test job and a rolled-back transaction. Charges may apply. In frontend run `npm.cmd run lint`, `npm.cmd run build`, `npm.cmd run test:unit` and `npm.cmd test`. Browser fixtures run only in tests.
