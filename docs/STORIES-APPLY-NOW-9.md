# User stories, acceptance criteria and test cases: the 9 "apply now" items (2026-11-30)

Written BEFORE implementation, as Ahmed instructed (WhatsApp 2026-11-30 00:12): every new item gets user stories, acceptance criteria and test cases first, organised Epics > Features > Sprints. Structure of the whole backlog: `docs/BACKLOG-EPICS-FEATURES-SPRINTS.md`.

Status of every story here: **Not started** (except where a gap analysis says part exists). Nothing here changes a story status until it is implemented, tested and live. Payroll and legal items carry the label "illustrative, not legally validated". Fictional data only. Free infrastructure only.

Test-case ID format: `TC-NEW-nn-m`. Level: U = unit, I = integration (SQLite test host), PG = Postgres in CI, L = live check on the deployed app.

---

## NEW-01 Live two-tenant acceptance test
- Epic E1 Multi-tenancy and platform. Feature E1.F2 Isolation proof. Sprint S3.
- Overlaps: US-PH1-002 (Tenant data isolation), US-PH1-003 (tenant-aware identity), US-SUB-010 (billing isolation).
- Gap analysis: tenant isolation is proven by unit and integration tests (TenantIsolationTests, TenantAuditTests, MaintenanceIsolationTests) and a Postgres test in CI. There is no test that runs against the deployed app with two real tenants. Missing: file, job, export and ID-tampering checks on the live site.
- Story: As the platform owner, I want an automated acceptance test that runs against the live site with two throw-away tenants, so that I can show isolation holds in production and not only in test hosts.
- Acceptance criteria:
  1. A script creates tenants T1 and T2 (fictional) through the platform console, each with one admin and one employee.
  2. T1 data is not readable by T2 on lists, detail pages, search, reports and exports (and the reverse).
  3. T2 cannot write, approve, upload or download T1 records by guessing IDs (employee, leave, file, payroll run, report, job).
  4. Scheduled jobs for one tenant do not touch the other tenant's rows.
  5. Every cross-tenant attempt returns 404 or 403 and leaves no change; the attempts are listed in the report.
  6. The test cleans up: both tenants archived at the end; the output states what was done. Never run against real customer data.
- Test cases: TC-NEW-01-1 L create T1/T2 and seed (AC1). TC-NEW-01-2 L T2 session GET on 10 T1 URLs returns 404/403 (AC2). TC-NEW-01-3 L T2 POST edit, approve, upload on T1 IDs rejected, T1 unchanged (AC3). TC-NEW-01-4 L export of T2 contains zero T1 rows (AC2). TC-NEW-01-5 L file download by T1 file ID from T2 session rejected (AC3). TC-NEW-01-6 I run a job for T1 and check T2 counts unchanged (AC4). TC-NEW-01-7 L report lists every attempt and its result (AC5). TC-NEW-01-8 L cleanup archives both tenants (AC6).

## NEW-02 Per-connection tenant context (app.tenant_id) and row-level security on production
- Epic E1. Feature E1.F2. Sprint S3.
- Overlaps: US-PH1-002.
- Gap analysis: RLS policies exist in `docs/architecture/rls` and are tested in CI on Postgres (batch 2). Applied only on a TEST Neon branch. The application does not yet set `app.tenant_id` on each connection. Ahmed's earlier approval covered the test branch only ("never production data").
- **Authority gap:** applying RLS to the PRODUCTION database needs Ahmed's explicit approval. App-side wiring (behind a flag, default off) can be built and tested first. Production step is on hold until that approval is confirmed.
- Story: As the platform owner, I want the database itself to refuse cross-tenant rows, so that a coding mistake cannot leak data.
- Acceptance criteria:
  1. Each DB connection sets `app.tenant_id` from the trusted tenant context before any query, and clears it on return to the pool.
  2. Platform-staff operations use an explicit, audited bypass role, never an empty tenant.
  3. With RLS on, a query without a tenant context returns zero rows (fail closed).
  4. A flag turns the wiring on and off; default off until approved; turning it on needs no schema change.
  5. Applied to the TEST branch first and the full live acceptance test (NEW-01) passes with it on.
  6. Production: applied only after Ahmed's explicit approval, with rollback script and a pre-change backup note.
- Test cases: TC-NEW-02-1 PG tenant set per connection (AC1). TC-NEW-02-2 PG pooled connection reuse does not leak the previous tenant (AC1). TC-NEW-02-3 PG no context returns 0 rows (AC3). TC-NEW-02-4 I bypass role use writes an audit row (AC2). TC-NEW-02-5 I flag off keeps current behaviour, whole suite passes (AC4). TC-NEW-02-6 L NEW-01 with RLS on at the test branch (AC5). TC-NEW-02-7 manual: approval evidence recorded before production step (AC6).

## NEW-03 Tenant-keyed settings cache and per-tenant holiday and shift defaults
- Epic E1. Feature E1.F3 Tenant configuration. Sprint S3.
- Overlaps: US-PH1-004 (tenant-specific configuration), US-PH2-005 (shift calendars).
- Gap analysis: settings, workflows and leave types are tenant rows. A shared in-process cache exists (`InProcessCache`); to be verified in the first implementation step that every settings key includes the tenant. Holiday and shift defaults: confirm that a new tenant gets its own copy and not a shared one.
- Story: As a company admin, I want my settings, holidays and shifts to belong only to my company and never be served from another company's cache entry.
- Acceptance criteria:
  1. Cache keys for settings include the tenant ID; a value saved in T1 is never returned for T2.
  2. Saving a setting invalidates only that tenant's entry.
  3. A new tenant gets its own holiday calendar and default shift (copies, editable independently).
  4. Editing T1 holidays or shifts does not change T2.
  5. Same key with different values in two tenants resolves correctly under concurrent requests.
- Test cases: TC-NEW-03-1 U cache key contains tenant (AC1). TC-NEW-03-2 I same key, two tenants, different values (AC1, AC5). TC-NEW-03-3 I save in T1 leaves T2 entry (AC2). TC-NEW-03-4 I provision T3 and check its holidays and shift rows exist and have T3 ID (AC3). TC-NEW-03-5 I edit T1 shift, T2 unchanged (AC4). TC-NEW-03-6 I parallel reads (AC5).

## NEW-04 Part-day payroll proration
- Epic E7 Payroll and compensation. Feature E7.F2 Proration. Sprint S1 (already in progress) .
- Overlaps: US-PH2-002 (partial-day leave), US-PH2-009 (payroll proration).
- Gap analysis: PART BUILT, local commit b08fa88, not yet gated or live: `AbsentDays` is decimal end to end (entities, attendance summary, payroll line, migration both providers), 5 tests (PartDayPayrollTests). Missing: joining-month and leaving-month interplay with part days, display on payslip, live verification.
- Story: As payroll staff, I want half-day and hourly unpaid leave to reduce pay by the exact fraction, so that employees are not over- or under-deducted.
- Acceptance criteria: 1. Half-day unpaid leave deducts 0.5 of a day's pay (30-day basis, approved default). 2. Hourly leave converts through the shift length. 3. Rounding is to 2 decimals, once, at the end. 4. Payslip and payroll line show the decimal days. 5. Whole-day behaviour is unchanged. 6. Labelled illustrative, not legally validated.
- Test cases: TC-NEW-04-1 U 0.5 day (AC1). TC-NEW-04-2 U 2 hours on 8 hour shift (AC2). TC-NEW-04-3 U rounding once (AC3). TC-NEW-04-4 I payslip shows 0.5 (AC4). TC-NEW-04-5 I whole-day regression (AC5). TC-NEW-04-6 I label present on the page (AC6). Existing: PartDayPayrollTests.

## NEW-05 Carry-forward and expiry at year rollover
- Epic E5 Leave and time off. Feature E5.F3 Rollover. Sprint S4.
- Overlaps: US-PH2-003 (carry-forward and expiry), US-PH2-001.
- Gap analysis: carry-forward expiry is built, ledgered and idempotent (LeaveAccrualExpiryTests, LeaveAccrualServiceTests). Missing: an automatic year-rollover run per tenant (scheduler), a preview before it runs, a rollover report, and live verification.
- Story: As HR, I want year-end balances carried forward and expired by policy automatically, with a preview, so that nobody edits balances by hand.
- Acceptance criteria: 1. On the rollover date each tenant's balances are carried up to MaxCarryOver and the excess expires with a ledger line. 2. Re-running does not double apply. 3. A preview lists per-employee effect before the run. 4. Tenant timezone and year start are used. 5. Rollover result report is downloadable. 6. One tenant failing does not stop others.
- Test cases: TC-NEW-05-1 I cap applied (AC1). TC-NEW-05-2 I idempotent rerun (AC2). TC-NEW-05-3 I preview equals result (AC3). TC-NEW-05-4 U date in tenant timezone (AC4). TC-NEW-05-5 I report rows (AC5). TC-NEW-05-6 I failing tenant isolated (AC6).

## NEW-06 Business-hours SLA calendar, escalation default and analytics
- Epic E10 Workflow and approvals. Feature E10.F1 Service levels. Sprint S5 (the SLA calendar core is in S1 under US-PH3-007).
- Overlaps: US-PH3-007 (service levels and escalation), US-PH3-009 (workflow analytics), US-PH2-005 (shift/holiday calendar).
- Gap analysis: ApprovalReminders sends reminders (WFL-001). No business-hours clock, no escalation step, no SLA analytics.
- Story: As HR, I want approval deadlines counted in working hours with an automatic escalation, so that weekends and holidays do not trigger false alarms.
- Acceptance criteria: 1. Elapsed time counts only working hours of the tenant calendar (weekends, holidays excluded). 2. Reminder at 24 working hours, escalation at 48 (approved defaults, configurable). 3. Escalation target default is the next approver, else HR. 4. Each reminder and escalation is audited once. 5. Analytics: average and 90th percentile time per workflow, count breaching SLA, by month. 6. No data from other tenants.
- Test cases: TC-NEW-06-1 U working-hours clock over a weekend (AC1). TC-NEW-06-2 U holiday skipped (AC1). TC-NEW-06-3 I reminder at 24h, escalation at 48h (AC2). TC-NEW-06-4 I target fallback to HR (AC3). TC-NEW-06-5 I no duplicate escalation (AC4). TC-NEW-06-6 I analytics numbers on a seeded set (AC5). TC-NEW-06-7 I tenant isolation (AC6).

## NEW-07 Automatic monthly usage metering and company billing view
- Epic E3 Subscriptions and billing. Feature E3.F2 Usage and billing view. Sprint S5.
- Overlaps: US-SUB-004 (usage metering, Done), US-SUB-010 (billing isolation, company-facing read-only view), US-SUB-001 (plans).
- Gap analysis: UsageRecord exists and the monthly count is stored as an immutable record. Missing: an automatic monthly run (internal scheduler), and a company-facing read-only page showing plan, cap, current usage, trial or grace state. No invoices (US-SUB-005 is specialist).
- Story: As a company admin, I want to see my plan, headcount against my cap and usage history, so that I know where I stand before any invoice.
- Acceptance criteria: 1. On the first day of each month every tenant gets one usage record for the previous month (idempotent). 2. The page shows plan name, cap, active employees, trial end, grace state; read-only. 3. Pricing shown is labelled "not final". 4. Only the company's own data; platform staff view stays separate. 5. Over-cap warning uses the approved rule (cap blocks only new employees; grace 10% or 30 days).
- Test cases: TC-NEW-07-1 I monthly run creates one row per tenant (AC1). TC-NEW-07-2 I rerun adds none (AC1). TC-NEW-07-3 I page content (AC2). TC-NEW-07-4 I "not final" label (AC3). TC-NEW-07-5 I T1 cannot see T2 usage (AC4). TC-NEW-07-6 I over-cap message and grace (AC5).

## NEW-08 Per-story test-case document
- Epic E9 Employee experience, reporting and delivery quality. Feature E9.F4 Traceability (delivery quality). Sprint S6.
- Overlaps: US-PH1-013 (release governance), docs/TRACEABILITY.md.
- Gap analysis: `docs/TEST-CASES-PER-STORY.md` exists (generated). Mapping is story to test class, not criterion to test. Not yet in Epics > Features > Sprints order.
- Story: As Ahmed, I want each criterion of each story to point to a named test and a last-run result, so that "tested" can be checked.
- Acceptance criteria: 1. Every story has its criteria listed with a test name or "no test yet". 2. Document grouped by Epic > Feature > Sprint. 3. Regenerated from the repo by a script; stale entries fail CI. 4. Last full-gate counts stated with date and commit.
- Test cases: TC-NEW-08-1 I generator output lists all 60 + new stories. TC-NEW-08-2 I a test name that does not exist fails the check. TC-NEW-08-3 I ordering matches the structure file.

## NEW-09 Onboarding smoke runbook
- Epic E4 Operations and reliability. Feature E4.F3 Release and onboarding. Sprint S6.
- Overlaps: US-PH1-001 (tenant lifecycle), US-PH1-013 (release governance).
- Gap analysis: no written runbook. Smoke render scripts exist in tests/browser.
- Story: As an operator, I want a short runbook and a script that proves a new tenant works end to end, so that onboarding is repeatable.
- Acceptance criteria: 1. Runbook lists steps from tenant creation to first leave request, in order, with expected results. 2. A script performs them on a fictional tenant and prints pass or fail per step. 3. Covers login, language switch, employee add, leave request, approval, attendance, payroll preview, export. 4. Cleanup step. 5. No secrets in the runbook.
- Test cases: TC-NEW-09-1 L script run on a fresh fictional tenant passes all steps. TC-NEW-09-2 L a broken step is reported with its name. TC-NEW-09-3 manual: runbook reviewed for secrets.
