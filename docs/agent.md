# Phase 6 - Career Agent

Sign in and open [Agent](http://localhost:5173/agent). Ask "List my recently saved jobs", then "Analyse the requirements for the first job". To request a match, select a job and CV version. Recommendations require at least one completed report.

## Tool calls and consent

Sending a message saves the conversation and shares the message, up to six previous turns, selections and tool summaries with the provider shown on screen. This includes pasted text. Keep passwords and private details out of chat. The default model is Zhipu glm-4-flash. Start a new thread after changing providers or models. Failures never trigger a provider switch.

The model proposes actions through function calls. The server checks tool names and positional arguments before Semantic Kernel invokes services scoped to the current user. A turn permits four calls with no repeated tool. Empty results, missing selections and confirmation requests stop execution. Tools return status and counts to the model. The browser retrieves records through authenticated endpoints. General guidance appears separately and cannot substantiate personal experience.

| Tool | Result or next step |
| --- | --- |
| GetSavedJobs | Ten most recently saved jobs |
| RecommendJobs | Up to three eligible completed matches |
| AnalyzeJob | Read existing analysis or review the description and approve parsing |
| MatchResume | Check the index and open the match consent page |
| SearchResumeKnowledge | Review or edit the query before approving the search |
| AnalyzeSkillGap | Read gaps from an existing report |
| GenerateCoverLetter | Approve a draft based on match evidence |

Jobs, CVs, searches and letters each need separate consent. Tools cannot submit applications, send email, delete jobs or edit CVs. Action cards retain references to the original targets. Deleting records may break those links.

## Storage and endpoints

The CareerAgent migration enables row-level security (RLS) on agent_threads and agent_turns in the private schema. The database stores prompts, general replies, tool states and record references. Deleting a thread removes its turns while keeping jobs, CVs and reports. Data already sent to a provider cannot be recalled.

All endpoints require authentication and disable response caching.

- GET /api/v1/agent/threads lists your conversations.
- GET /api/v1/agent/threads/{id} reads a conversation.
- DELETE /api/v1/agent/threads/{id} deletes your conversation.
- POST /api/v1/agent/turns accepts message, consent, provider, model, threadId, revision and optional jobId and versionId. Start with a null threadId and revision 0. Use the returned revision thereafter. Refresh and review conflicts. Limits are 1,200 characters per turn, 50 turns per thread and a 100-second server timeout.
- GET /api/v1/jobs/{id}/analysis/preview shows the data requiring consent.

## Tests

Run `dotnet test --filter FullyQualifiedName~Agent` from the root. Set `$env:CAREERPILOT_AGENT_TEST='1'` to include live Zhipu and PostgreSQL calls. Charges may apply. The test creates synthetic users and jobs in a transaction and rolls it back. Use a development database with test permissions. In frontend, run `npm.cmd test -- -g "agent history"` with isolated API fixtures.

Phase 7 adds six [discovery tools](career.md). Saving a job requires confirmation.

See [Tasks and memory](agent-studio.md) for planning, review, semantic memory and background execution.
