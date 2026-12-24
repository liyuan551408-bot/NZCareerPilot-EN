# Career Agent tasks and long-term memory

Open [Agent](http://localhost:5173/agent). Chat handles immediate questions with up to four tool calls per turn. Tasks plans, executes and reviews longer goals. Memory stores reusable preferences. Each has separate history, so deleting a chat leaves tasks and notes intact.

## Example workflow

1. In Memory, enter "I prefer hybrid software development jobs in Auckland". Save it directly or choose Extract preferences, review the excerpts and select Save note. Only exact excerpts qualify.
2. In a new conversation, search Memory for "my preferred work location" using Semantic search. pgvector returns the three closest notes by cosine distance for the same account, provider, embedding model and dimensions. Check relevance. Use Attach note for up to three notes, then Use in chat or Use in task.
3. In Tasks, enter "List my saved jobs and show skill gaps for the first one". Select a job and CV version if needed. Check the model, goal, notes and run count before choosing Start with Zhipu. Plans start without recent chat history.
4. Return to Tasks later to check progress. Waiting means you need to select records, build an index, complete a match or confirm an action. Choose Continue after review when ready. CV and job sharing still require consent. The server checks results against current account records and flags unverifiable actions.
5. Cancel queued, active or waiting tasks. Retry failed steps or delete finished task history. Forget removes a note and its vector. Past replies remain unchanged and submitted requests cannot be recalled.

## Execution and scheduling

- Five roles share a model and use separate request contexts in sequence. The planner proposes one to six steps. Recruiting, evidence analysis and coaching roles handle their respective steps. Semantic Kernel invokes the tools. CareerAdvice gives general guidance only. The reviewer considers the goal, plan, tool states, counts and confirmations before adding a different corrective step if needed.
- Each run permits two corrective steps and eight steps overall. Review checks coverage and execution status. It cannot verify CV claims. Task records keep references and states. The client retrieves original records through authenticated endpoints. Deletions or changed filters can affect past cards.
- Choose one run by default or schedule three or seven. The first queues immediately and each subsequent run queues 24 hours after the previous review. Calls and retries may incur charges. Each account can have five unfinished tasks. Work requires the API, database and model to be available. Overdue tasks resume after restart.
- Workers claim one step at a time using PostgreSQL FOR UPDATE SKIP LOCKED, a three-minute lease, a revision and a lease token. These prevent stale writes. Each step has 100 seconds and up to three attempts for transient errors. A crash may cause a request to repeat. Workers cannot apply, email or bypass consent.
- The private agent_runs and agent_memories tables use owner-scoped RLS and block direct anon and authenticated access. Workers claim the task ID and owner before creating a separate service context for that account. Provider or model changes, deleted notes and invalid selections stop processing. There is no automatic model switch.

## API

Sign in and use the /api/v1/agent prefix.

| Endpoint | Purpose |
| --- | --- |
| GET studio | Read model settings without keys |
| GET / POST memory | List or save notes |
| POST memory/extract | Extract candidate preferences verbatim |
| POST memory/search | Search by meaning |
| DELETE memory/{id} | Delete a note and vector |
| GET / POST runs | List tasks or submit a goal |
| POST runs/{id} | Continue or retry with a revision |
| POST runs/{id}/cancel | Stop further work |
| DELETE runs/{id} | Delete a finished task |

Apply AgentStudio before deployment. Run `dotnet test` locally. Set CAREERPILOT_STUDIO_TEST=1 to run LiveStudioMemoryAndPlans with Zhipu, PostgreSQL and synthetic data in a rolled-back transaction. Controlled responses and database timestamps test recovery, cancellation, lease expiry and scheduling without waiting several days. In frontend, run `npm.cmd test -- -g "agent studio"`.
