# PeopleHub differentiators: gap analysis, stories, test cases (2026-12-04)

Status: DRAFT for Ahmed's review. Docs only. Nothing implemented, nothing pushed to main (the missions builder is working there). Based on a clone of A-7amada/peoplehub at the 2026-12-04 18:31 commit.
Order Ahmed set: D1 explainable payroll, D2 PeopleHub + LedgerHub, D3 Telegram bot. Free infra only. Staging free, production needs his go.

## Gap analysis (what exists vs what is missing)

| Area | Exists today | Missing |
|---|---|---|
| Payroll maths | PayrollCalculator.Apply (basic, allowances, overtime, bonus, absence, late, insurance, martyrs, tax, advance, other). Effective-dated country packs (EgyptPack 2026). PayrollLine snapshot, run lock, versions, corrections, anomalies, adjustments | The calculator returns only totals. No per-step trace (inputs, formula, rate, bracket slices). No payslip "why" view. No simulator. Missions builder adds MissionAllowance, which needs a trace line too |
| Payslip | Payroll/Run view, exports | No employee-facing explained payslip, no stored trace per line, no "compared with last month" diff |
| Cost-centre journal | PayrollJournals: balanced internal projection per cost centre, CSV | No account-level journal (debit/credit per account), no posting |
| Integration plumbing | IntegrationOutbox (idempotent enqueue, retry, dead letter, reconciliation), IntegrationRegistry (metadata, credential ref only, audited) | No worker that runs ProcessDueAsync, no IIntegrationHandler implementation ("no concrete adapters ship yet"), no HMAC signing, no REST API for external callers, no account mapping, no inbound webhook |
| Notifications | In-app Notification entity and service; MailWorker (email off in demo) | No external channel, no employee-to-chat identity link |
| Background jobs | BackupWorker, MailWorker, PerfWorker | No bot or outbox worker. Render free tier sleeps, so any worker is not continuous |
| LedgerHub side | Per Ahmed's builder: contract tests (LH-135), Integration admin, Sales invoice, payroll posting fix | Need the real contract (endpoint, signature, account codes) read from the LedgerHub repo before D2 is final |

## D1 Explainable payroll

Epic E7 Payroll and compensation. Features: F-D1.1 Calculation trace, F-D1.2 Explained payslip, F-D1.3 What-if simulator.

- US-D1-001 Calculation trace. As HR I want each payroll line to store the steps that produced it. AC: every component (basic, allowances, overtime, bonus, mission allowance, absence, late, insurance, martyrs, tax, advance, other) has a trace entry with inputs, formula text, rate or bracket slices, result; trace sums equal the line totals; trace is stored at run time in the snapshot, so a locked run never recomputes; the calculator output is unchanged (regression on existing 800+ tests); packs used (country, effective date) recorded.
- US-D1-002 Explained payslip. As an employee I want to open my payslip and see each line with "why". AC: AR/EN, RTL; tap a line to see steps; tax shows bracket by bracket; insurance shows wage, min, cap hit; compares with previous month with reasons for changes (absence days, bonus); employee sees only own payslip; field privacy rules respected; PDF export includes the explanation.
- US-D1-003 HR run review view. HR sees the same trace per employee and a list of lines whose change vs last month exceeds a threshold (reuse PayrollAnomalies). AC: threshold configurable with default; requires PayView.
- US-D1-004 What-if simulator. HR enters a hypothetical (raise, bonus, unpaid leave days, new allowance) for one employee or a department and sees net change before any run. AC: never writes to a run or snapshot; uses the same calculator and pack (one code path); output shows before/after with the trace; audited as a read action with the inputs; permission PayView plus a new simulator flag (default off, configurable); labelled "estimate, not legal advice".
- US-D1-005 Legal label. Experimental label stays visible (as Ahmed set for the 4 legal-review stories). AC: payslip and simulator show it until legal review is recorded.
Test cases (examples): TC-D1-001 trace totals equal line totals for 20 seeded employees; TC-D1-002 locked run trace unchanged after pack change; TC-D1-003 tax trace slices match AnnualTax for each bracket edge (40k, 55k, 70k, 200k, 400k, 600k); TC-D1-004 insurance below min and above cap; TC-D1-005 employee A cannot open employee B's payslip; TC-D1-006 simulator leaves run tables unchanged (row counts); TC-D1-007 simulator result equals a real run on the same inputs; TC-D1-008 mission days and allowance appear in the trace with no absence deduction; TC-D1-009 Arabic rendering and RTL; TC-D1-010 tenant isolation.
Decision-free: uses existing calculator. Sprint plan: S-D1a trace model + calculator (no behaviour change), S-D1b payslip view + PDF, S-D1c simulator.

## D2 PeopleHub + LedgerHub

Epic E11 Integrations. Features: F-D2.1 Integration runtime, F-D2.2 Payroll posting, F-D2.3 Advances and expense claims, F-D2.4 Employee master sync.

- US-D2-001 Outbox worker and signed delivery. AC: a worker runs ProcessDueAsync on a schedule; HTTP handler signs the body with HMAC-SHA256 and a timestamp; the secret is referenced from the registry (no secret in DB or logs); retry with backoff exists, dead letter visible to admin; one tenant's events never go to another tenant's endpoint.
- US-D2-002 Account mapping. Admin maps payroll components (gross, insurance, tax, martyrs, advances, net payable, per cost centre) to LedgerHub account codes. AC: run cannot be posted while a mapping is missing; mapping changes audited.
- US-D2-003 Post approved payroll. When a run is locked and approved, enqueue payroll.posted v1 with a balanced journal. AC: idempotency key = tenant + run + calculation version; debits equal credits; a correction creates a reversal plus a new entry, never a silent overwrite; LedgerHub acknowledgement stored; status shown on the run.
- US-D2-004 Advances, loans and expense claims flow to the ledger on approval (separate event types, versioned).
- US-D2-005 Employee and cost-centre sync (read side) so cost centres match; conflict rule: PeopleHub is the master for employees.
- US-D2-006 Reconciliation screen: PeopleHub totals vs LedgerHub acknowledged totals per run.
- US-D2-007 Failure behaviour: LedgerHub down or asleep does not block payroll; events wait in the outbox.
Test cases: TC-D2-001 signature verifies and a tampered body fails; TC-D2-002 replayed event is ignored (idempotency); TC-D2-003 unbalanced journal is refused before enqueue; TC-D2-004 missing mapping blocks posting with a clear error; TC-D2-005 correction produces reversal; TC-D2-006 five failures dead-letter; TC-D2-007 tenant A event never reaches tenant B config; TC-D2-008 contract test against the LedgerHub staging contract (LH-135 side already exists); TC-D2-009 totals reconcile for a sample run.
Dependency: read the LedgerHub contract before finalising payload fields.

## D3 Telegram bot

Epic E9 Employee experience. Features: F-D3.1 Identity linking, F-D3.2 Employee self-service, F-D3.3 Manager approvals, F-D3.4 Alerts.

- US-D3-001 Link account. Employee generates a one-time code in PeopleHub (expires in 10 min, single use) and sends it to the bot; chat id is stored against the employee. AC: unlink anytime; admin can revoke; chat id is per tenant; no data is sent before linking.
- US-D3-002 Self-service: leave balance, request leave, attendance today, payslip summary (net only by default, no full payslip in chat unless admin enables). AC: all actions use the same services and permissions as the web; every action audited with channel "Telegram".
- US-D3-003 Manager approvals with inline buttons (approve, reject with reason). AC: same segregation of duties, delegation and SLA as web; a stale button on an already-decided item is refused.
- US-D3-004 Alerts: approval waiting, leave decided, payslip ready. AC: per-user opt-out; quiet hours default.
- US-D3-005 Safety: rate limit per chat, webhook secret token check, no PII in logs, bot token stored as a secret (registry credential ref).
- US-D3-006 Arabic first, English second; command help.
Test cases: TC-D3-001 code single use and expiry; TC-D3-002 unlinked chat gets nothing; TC-D3-003 employee cannot see another's data by guessing ids; TC-D3-004 approve button twice only acts once; TC-D3-005 wrong webhook secret rejected; TC-D3-006 rate limit; TC-D3-007 audit row per action; TC-D3-008 tenant isolation; TC-D3-009 opt-out stops alerts.

## Architecture decisions for Ahmed (numbered, my recommendation first, defaults if he does not answer)

1. Payroll trace storage: (a) JSON column on PayrollLine written at run time [recommended]; (b) separate trace table; (c) recompute on view (rejected: breaks locked-run guarantee).
2. Telegram delivery mode on Render free tier (sleeps outside 08:00-18:00 Cairo Sun-Thu): (a) webhook mode, Telegram retries while the app wakes [recommended, free]; (b) long polling, only works while awake. Bot needs a bot token created by Ahmed in Telegram BotFather (free, needs his Telegram account and a vault link).
3. One shared bot for all tenants (recommended for now) vs one bot per tenant (later, paid-customer feature).
4. PeopleHub to LedgerHub transport: signed webhooks over HTTPS with outbox (already built) [recommended] vs shared database (rejected, breaks separation).
5. Payslip in Telegram: net summary only [recommended] vs full payslip.
6. Simulator access: HR and payroll roles only, off by default per tenant [recommended].
7. Sequence: D1 first (no external dependency), D2 needs LedgerHub contract and a staging pair, D3 needs the bot token. Confirm he is OK with D3 waiting for the token.

## Sprint placement (proposed, not time boxed)
S9 D1 trace + payslip; S10 D1 simulator; S11 D2 runtime + mapping + payroll posting; S12 D2 advances/claims/reconciliation; S13 D3 link + self-service; S14 D3 approvals + alerts. Each ends with tests, staging deploy, docs update; production only on his go.

## Honest notes
- All three are new, so none is "done" yet under his definition of done.
- Differentiator claims about competitors (they show a number without the why) come from the earlier research round and are not re-verified here.
- Payroll values remain experimental, not legally certified.
