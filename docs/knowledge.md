# Phase 4 - CV knowledge

Open a CV version and select Knowledge Base. Check Passage preview, then choose Build Knowledge Base. The dialog shows the provider, model and content. Review each real CV before confirming. Phone, URL and email detection can miss private details.

## Data flow

```mermaid
flowchart LR
  CV[Saved CV version] --> P[Local preview and hash]
  P --> C[User confirmation]
  C --> J[Postgres job]
  J --> W[Leased worker]
  W --> E[Embedding service]
  E --> V[User cache and pgvector]
  Q[Confirmed question] --> X[Query embedding]
  X --> K[Scoped cosine Top K]
  V --> K
  K --> S[Search passages]
  K --> L[Ask AI - select evidence IDs]
  L --> A[Validated quotes and citations]
```

Before review, the parser splits the extracted text into passages. After review, it uses the four saved fields plus recognised profile and certification sections from the source. Unclassified text stays out of reviewed fields. Locations refer to each source field. Lines start at 1. UTF-16 offsets include start and exclude end. Long lines split at character boundaries with about 100 characters of overlap. The system stores no page numbers and performs no OCR.

Batches contain up to eight passages, subject to a UTF-8 byte limit. Vectors are shared only when user, provider, model, dimensions and content hash match. Review changes invalidate the index. Removing the last reference clears the cache. Each version requires consent. During a rebuild, the existing index remains available until replacement. Cancellation blocks later batches and late results. Sent requests cannot be recalled. Network errors and HTTP 408, 429 and 5xx allow up to three attempts per batch. Worker leases expire after about two minutes.

Search passages sends only the question for embedding. Ask AI also sends the question and retrieved passages for evidence selection. The client requests five results by default. The API accepts one to ten. Similarity ranks relevance and does not measure factual accuracy. The model selects up to three passages. The server validates IDs and assembles verbatim quotes. Missing evidence produces an explicit message. Check citations because the model can select irrelevant text.

## API

All routes require authentication and start with `/api/v1`. Replace VERSION with `resume-versions/{versionId}`.

| Method | Path | Purpose |
|---|---|---|
| GET | knowledge/providers | Provider, embedding model, dimensions, answer model and availability |
| GET | VERSION/chunks/preview | Local preview and sourceHash |
| GET | VERSION/knowledge | Current job, progress and active index ID |
| POST | VERSION/indexing | Approve indexing and receive a queued job ID |
| GET | indexing-jobs/{id} | Job details |
| POST | indexing-jobs/{id}/cancel or retry | Cancel or renew consent and retry |
| GET | VERSION/chunks | Active passages |
| POST | VERSION/search or ask | Semantic search or answers with citations |
| DELETE | VERSION/knowledge | Remove the version's index and jobs |

Supply consent, provider, model, dimensions and sourceHash. Include rebuild for rebuilds, indexId, question and topK for queries, and generationModel for answers. Keep keys out of the browser. Other services use IResumeKnowledgeSearch.

## Operations and tests

EF migrations install extensions.vector and the careerpilot_rag role without login. The migration account needs extension and role creation privileges. Scheduling uses the original connection role to claim job metadata. Knowledge queries switch to a restricted RLS role inside a transaction. Keep the privileged connection on the trusted server and the private schema inaccessible to browsers.

AI:Provider selects Zhipu embedding-3 with 1,024 dimensions and glm-4-flash, or OpenAI text-embedding-3-small with 1,536 dimensions and the configured answer model. Switching requires fresh consent. There is no automatic fallback.

Run `dotnet test`. Set CAREERPILOT_RAG_TEST=1 only in development to test live Zhipu and PostgreSQL. Charges may apply. A single transaction creates synthetic users, PDFs and DOCX files and rolls back. Use a test connection with appropriate permissions. Browser tests use isolated API fixtures.

