# D2 follow-up stories: LedgerHub contract v1.2 + outbound pull consumer (queued 2026-12-05)

Source: LedgerHub builder note relayed 2026-12-05 00:26 - contract v1.2 is live at docs/contracts/v1/events.json in the ledgerhub repo (PeopleHub copy refreshed byte-identical in commit 18daf5a) and their outbound pull endpoint is live: GET /api/v1/outbox?after=<cursor> with X-LedgerHub-Key-Id and X-LedgerHub-Key, returning costcentre.upsert and period.closed with per-link signatures. D2 in production is on v1.1; these stories bring PeopleHub to v1.2 and add the pull side. Small stories, no schema changes expected beyond cursor state.

## Story D2-F1 Contract v1.2 event types
As PeopleHub, receive and handle the three new event types added in contract v1.2: advance.approved, loan.approved, expense.approved.
AC: the signed-webhook receiver accepts the three new types per the v1.2 schema; each maps to the matching PeopleHub record (advance, loan, expense already approved on the LedgerHub side) and is stored/handled idempotently like v1.1 events; unknown-type behaviour stays a safe no-op with a log; v1.1 events unchanged; IntegrationContractTests extended to the v1.2 file.
TC: each new type accepted with valid signature; bad signature refused; duplicate delivery is Duplicate; v1.1 regression.

## Story D2-F2 Outbound pull consumer (LedgerHub outbox)
As PeopleHub, poll LedgerHub's outbox so events we missed (downtime, failed webhook) still arrive.
AC: a worker job calls GET /api/v1/outbox?after=<cursor> per enabled link with X-LedgerHub-Key-Id / X-LedgerHub-Key from the encrypted credential store; verifies each event's per-link signature exactly like the push receiver; applies costcentre.upsert and period.closed through the same handlers as push (idempotent by event id); persists the cursor per link (new small table or settings row); backoff on failure; no event is applied twice across push and pull; audited.
TC: cursor advances; replayed event is Duplicate; bad signature refused; two links poll independently; worker survives a 5xx and retries.

## Out of scope
LedgerHub read-back totals API (does not exist yet); production rollout rides on the normal owner-migration + GRANT + RLS re-apply runbook if a cursor table is added.
