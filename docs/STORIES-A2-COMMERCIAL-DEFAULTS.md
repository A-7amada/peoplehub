# Sprint S2 (batch A2): commercial defaults. Stories, criteria, test cases (written 2026-11-30, BEFORE implementation)

Source of the values: Ahmed's approval relayed by Main 2026-11-30 00:07 (his "١" at 00:07:34 verified in phone_messages). **All pricing and limits are "not final"** and shown with that label. Everything is configuration plus seed plus documentation. No billing, no invoices (SUB-005 stays specialist), no payment provider (SUB-006 stays paid). Fictional data only. Payroll and legal items are labelled "illustrative, not legally validated". Structure: `BACKLOG-EPICS-FEATURES-SPRINTS.md` (Sprint S2). Level key: U unit, I integration (SQLite host), PG Postgres in CI, L live.

Approved defaults
- Plans per month, billed annually: Starter up to 25 employees 900 EGP (about 18 USD); Growth up to 100, 2,900 EGP (about 58 USD); Business up to 300, 7,500 EGP (about 150 USD). Above 300, or Gulf pricing: quote only.
- Trial 14 days, no card, then read-only (never deleted).
- Caps (25/100/300) block adding NEW employees only, never existing ones. Over-cap grace: 10% or 30 days.
- Non-payment: 14 days full access with reminders on day 0, 7, 13; then 30 days read-only with export; then suspended.
- Retention: after suspension keep 90 days with full export, then delete or anonymise unless a legal hold. Backups expire after 35 days. Exited-employee records kept 5 years, configurable, labelled not legally certified.
- RPO up to 24 h (6 h only with Neon instant restore), RTO 4 h by manual restore; no SLA promised on free infrastructure; optional dump every 6 h at no cost.
- Plan change: upgrade immediate and prorated on 30-day months; downgrade at next renewal if headcount fits; no refunds on annual plans, credit only.
- Payroll.DistinctApprovers default ON for new companies, with an audited override for tiny companies; the demo company is unchanged.

## US-SUB-001 Plan catalogue (E3.F1)
- Gap analysis: Plan has Code, Name, MaxActiveEmployees, MonthlyPrice, Active. No currency, billing period, version, "not final" flag, and no seeded plans.
- Criteria: 1. Starter, Growth, Business exist as seed rows with the approved caps and prices, currency EGP, billing period Annual, flagged not final. 2. Above-300 is a "quote" entry with no price. 3. A price or cap change creates a new version; companies keep the version they were assigned. 4. The label "not final" shows wherever a price shows. 5. Seeding is idempotent.
- Test cases: TC-SUB001-1 I seed gives 3 plans with approved values. TC-SUB001-2 I seed twice gives no duplicates. TC-SUB001-3 I new version leaves an existing assignment on the old row. TC-SUB001-4 I /CompanyPlan and /Platform show "not final". TC-SUB001-5 I quote entry has no price.

## US-SUB-002 Entitlement enforcement (E3.F1)
- Gap analysis: adding an employee is blocked at the cap (err.planLimit). Existing employees are never touched. No grace.
- RESOLVED by Main 02:00:40 as reading (a); percent and days configurable per plan (asked of Ahmed via Main 2026-11-30 02:00, grace rule NOT built until answered; reading (a) below is my assumption, reading (b) is: cap blocks adds at the cap as today and the grace only applies to a company already over its cap, with a warning). Criteria: 1. At the cap, adding a NEW employee is blocked with a clear message. 2. Over-cap grace (reading a): a new employee may be added up to 10% above the cap, for at most 30 days from the first over-cap day; after that adding is blocked. 3. Existing employees, payroll and every other action keep working. 4. No plan, or inactive plan, means unlimited (unchanged). 5. The page shows grace state and the date it ends.
- Test cases: TC-SUB002-1 I block at cap without grace left. TC-SUB002-2 I allow up to cap+10% inside 30 days. TC-SUB002-3 U grace window arithmetic (rounding up of 10%, day 30 boundary). TC-SUB002-4 I existing people and payroll unaffected. TC-SUB002-5 I unlimited with no plan.

## US-SUB-003 Subscription lifecycle (E3.F1)
- Gap analysis: tenant Status is Active/Suspended/Archived with audited reason. No trial, no past-due or read-only states, no reminders.
- Criteria: 1. A new company starts a 14-day trial with no card; after it, state is ReadOnly (no deletion). 2. Non-payment: day 0 start of past due, reminders on day 0, 7, 13 as in-app notices; days 0 to 14 full access; days 15 to 44 read-only with export allowed; day 45 on, suspended. 3. Each transition is audited with actor ("system" for automatic) and reason. 4. Read-only blocks every write for company users but allows reading and export. 5. A payment record by platform staff returns the company to Active. 6. Evaluated by the internal scheduler, idempotent.
- Test cases: TC-SUB003-1 U state from dates (trial end, day 14, 15, 44, 45). TC-SUB003-2 I read-only blocks a write and allows export. TC-SUB003-3 I reminders only on day 0, 7, 13, once each. TC-SUB003-4 I transition audited with system actor. TC-SUB003-5 I payment record restores Active. TC-SUB003-6 I rerun adds nothing.

## US-SUB-007 Plan change (E3.F1)
- Gap analysis: assignment works with a reason; no proration rule or downgrade rule.
- Criteria: 1. Upgrade takes effect immediately; the preview shows a prorated credit or charge on 30-day months. 2. Downgrade is scheduled for the next renewal and refused if current active headcount exceeds the lower cap. 3. No refund on annual plans: unused value is shown as a credit note amount only (no money moves). 4. Preview before confirm; every change audited with reason.
- Test cases: TC-SUB007-1 U proration on 30-day months (day 10 of 30). TC-SUB007-2 I upgrade immediate. TC-SUB007-3 I downgrade refused when headcount does not fit. TC-SUB007-4 I downgrade scheduled for renewal. TC-SUB007-5 I preview matches applied result.

## US-SUB-008 Platform admin console (E1.F1)
- Gap analysis: plans, assignment, usage, bank-transfer records on /Platform. No trial or lifecycle view; no discounts or overrides.
- Criteria: 1. Console lists each company's state (trial, active, past due, read-only, suspended) and the next date. 2. Platform staff can record a payment and a legal hold (audited, reason). 3. A manual cap override needs a reason and is audited. 4. Platform role is separate from company roles (unchanged).
- Test cases: TC-SUB008-1 I console lists states. TC-SUB008-2 I payment and legal hold need a reason. TC-SUB008-3 I cap override audited. TC-SUB008-4 I company user cannot reach the console.

## US-SUB-009 Suspension and exit (E3.F1)
- Gap analysis: suspension exists; no export window or retention rule; nothing is deleted.
- Criteria: 1. A suspended company keeps data 90 days with full export for company admins. 2. After 90 days the company becomes "due for deletion or anonymisation" unless a legal hold is set; the job lists, never deletes automatically (dry run default; real deletion stays a separate, approved action). 3. Backups expire after 35 days (documented; retention workflow setting). 4. Exited-employee retention 5 years, configurable, labelled not legally certified.
- Test cases: TC-SUB009-1 I export allowed while suspended. TC-SUB009-2 U day-90 boundary. TC-SUB009-3 I legal hold excludes the company from the list. TC-SUB009-4 I dry run deletes nothing. TC-SUB009-5 I retention setting round-trip and label.

## US-PH1-001 Tenant lifecycle (E1.F1)
- Remaining gap: retention and legal-hold policy for deletion. Criteria and tests are the ones above (SUB-009) plus: TC-PH1001-1 I legal hold set and cleared with reason, audited; TC-PH1001-2 I archived company data is not deleted.

## US-PH1-005 Sensitive-data protection (E2.F1)
- Remaining config part in this sprint: retention schedule per data class (exited employees 5 years, backups 35 days), stored as settings, shown on an admin page, labelled not legally certified. Malware scanning stays in Sprint SB. Tests: TC-PH1005-1 I schedule defaults. TC-PH1005-2 I change audited.

## US-PH1-009 Payroll control and approval integrity (E7.F1)
- Criteria: 1. For companies created after this change, Payroll.DistinctApprovers is ON by default. 2. Turning it off needs a reason and is audited ("tiny company override"). 3. The demo company and existing companies keep their current value. 
- Test cases: TC-PH1009-1 I new tenant provisioned with the setting ON. TC-PH1009-2 I existing/demo unchanged. TC-PH1009-3 I turning off without reason refused; with reason audited.

## US-PH1-012 Backup and recovery (E4.F2)
- Criteria: 1. RPO and RTO targets written in the docs exactly as approved (RPO up to 24 h, 6 h only with Neon instant restore; RTO 4 h manual restore; no SLA on free infrastructure). 2. Optional 6-hourly dump documented as an option that costs nothing, off by default. 3. Doc states what was actually tested (the weekly restore drill) and what was not.
- Test cases: TC-PH1012-1 docs review: values equal the approved list. TC-PH1012-2 I backup workflow file still schedules the daily dump (no silent change).
