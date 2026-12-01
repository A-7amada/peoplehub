# Batch A6b: experience and analytics free slices (stories written first)

Epic: E9 Employee experience, reporting and delivery quality; E12 Analytics. Sprint: S7 (Experience and analytics).
Scope rule: free slices only. No schema change, no new settings keys, no paid services, no owner decisions. Engineer defaults are recorded here and labelled. Anything payroll or money keeps the "illustrative, not legally validated" label. Story-first rule followed: this document is written before any implementation.

## Story US-PH2-017 part 2: mobile layout audit beyond the sidebar
As an employee on a phone, I want every page I can open, not only the sidebar links, to fit a 390px screen without horizontal scrolling, so that I can use the system on mobile.

Current state: responsive CSS and tests/browser/mobile-viewport.cjs check the sidebar-linked pages of four roles at 390px in English and Arabic. Pages reachable only by drilling in (employee profile tabs, /Reports/Builder, /HeadcountPlan, /Platform, admin pages) are not covered, and about 200 inline styles remain from the design passes.

Acceptance criteria
1. AC1: The viewport audit also covers the main drill-in pages: employee profile tabs, /Reports/Builder, /HeadcountPlan, /Platform (platform admin role), and the /Admin pages linked from the admin area, at 390px in English and Arabic.
2. AC2: No covered page has page-level horizontal scroll (scrollWidth <= clientWidth + 1), in both languages.
3. AC3: Any overflow found is fixed by CSS, preferring classes over inline styles; layout-breaking inline styles on the covered pages are moved to classes.
4. AC4: Presentation only: no behaviour, permission, or data change. The 246 role/language renders stay green.

Test cases
- TC-PH2-017-2-1: the extended viewport audit passes with NO OVERFLOW across the extended route set in EN and AR (AC1, AC2).
- TC-PH2-017-2-2: the full 246 role/language render check stays green (AC4).
- TC-PH2-017-2-3: the full suite stays green (gate).

Status: script extended (tests/browser/mobile-viewport.cjs covers profile tabs, /Reports/Builder, /Reports?key=executive, /HeadcountPlan, /Platform, /Admin pages for hr, drill-ins for employee/manager/payroll). Extended audit executed against the local fixture Dec 1: found horizontal overflow on /Admin/Workflows at 390px (EN 639px, AR 551px); fixed in 3c7d764 by wrapping the overdue-requests and SLA-statistics tables in .tbl-wrap and capping the escalation selects, re-audit NO OVERFLOW on all routes EN+AR. TC-PH2-017-2-3 covered by the full gate on 3c7d764 (160 classes, 977 tests = 972 passed, 5 skipped, 0 failed).

## Story US-PH2-019 part 2: more custom report builder datasets
As an HR user, I want the custom report builder to cover attendance and overtime as well, so that I can export the operational data I need without asking for a new fixed report.

Current state: /Reports has 15 fixed report types, each with CSV and XLSX export, and /Reports/Builder has 4 datasets (employees, leave, reviews, training) with column choice, department filter and export. New fixed report types wait for owner requirements, so this slice extends only the builder.

Acceptance criteria
1. AC1: The builder gains an "attendance" dataset (code, name, department, date, status, late minutes, early leave minutes, overtime hours) and an "overtime" dataset (code, name, department, date, hours, multiplier, status), for a chosen year and month.
2. AC2: The same rules as the existing datasets apply: Reports permission required, AccessScope limits visible employees, and the department filter works.
3. AC3: Both new datasets export to CSV and XLSX like the existing ones.
4. AC4: No schema change. No new fixed report type is added (owner decision, unchanged).

Test cases
- TC-PH2-019-2-1: the attendance dataset returns the month rows for visible employees only, with the chosen columns (AC1, AC2).
- TC-PH2-019-2-2: the overtime dataset returns the month rows for visible employees only (AC1, AC2).
- TC-PH2-019-2-3: a user without Reports permission gets forbidden on both datasets (AC2).
- TC-PH2-019-2-4: a manager sees only their scope's employees (AC2).
- TC-PH2-019-2-5: CSV and XLSX export produce the same rows as the on-screen table (AC3).
- TC-PH2-019-2-6: the full suite stays green (gate).

Status: implemented (ReportBuilderService attendance and overtime datasets with year/month, controller and view wiring; tests ReportBuilderPeriodTests TC-PH2-019-2-1 to 5; TC-PH2-019-2-6 is the full gate). Live 2026-12-01.

## Story US-PH3-010 part 2: executive month-over-month summary
As an executive, I want a short month-over-month summary of the key HR numbers, so that I can see direction without reading every report.

Current state: the dashboard has KPIs and charts (headcount, attendance trend, payroll trend for finance), and fixed reports cover headcount, turnover and payroll trend. There is no single executive summary. Forecasting stays deferred (ENT-006).

Acceptance criteria
1. AC1: A read-only executive summary on /Reports shows, for the chosen month versus the previous month: headcount at month end, hires, exits, turnover %, absence rate, and (finance-gated) total gross payroll cost with % change.
2. AC2: Data comes from the existing services and reports (headcount, turnover, attendance, payroll trend); nothing new is stored and no schema changes.
3. AC3: The payroll figures are visible only with the finance report permission, as on the dashboard. Money figures carry the "illustrative, not legally validated" label.
4. AC4: AccessScope applies: a scoped user sees only their employees' figures.
5. AC5: No forecasting or projection is shown (deferred per ENT-006).

Test cases
- TC-PH3-010-2-1: the summary for a seeded month matches the headcount and turnover reports for the same month (AC1, AC2).
- TC-PH3-010-2-2: the % change against the previous month is computed and shown with sign; a missing previous month shows "-" (AC1).
- TC-PH3-010-2-3: a user without the finance permission sees no payroll figures (AC3).
- TC-PH3-010-2-4: a scoped manager sees only their scope's figures (AC4).
- TC-PH3-010-2-5: the full suite stays green (gate).

Status: implemented (report key executive on /Reports; tests ExecutiveSummaryTests TC-PH3-010-2-1 to 4; TC-PH3-010-2-5 is the full gate). Live 2026-12-01. The payroll row shows only with the finance report grant and keeps the illustrative label.

## Story US-PH3-011 part 2: headcount plan cost summary
As an HR planner, I want the headcount plan to also show the current monthly basic cost per department and the total gap cost, so that the plan has a money view, not only counts.

Current state: /HeadcountPlan is read-only: active and on-leave per department against TargetHeadcount, gap cost = gap x department average basic per month (basic only, illustrative). Full planning module and scenarios are not built; forecasting stays deferred (ENT-006).

Acceptance criteria
1. AC1: /HeadcountPlan additionally shows, per department, the current monthly basic salary cost of active employees, and a total row summing current cost and gap cost.
2. AC2: Read-only, basic salary only, labelled "illustrative, not legally validated". No schema change.
3. AC3: Same permission as today (OrgManage); no salary detail per employee is shown, only department totals.
4. AC4: No forecasting, scenarios or cost-centre projection engine (deferred / not built).

Test cases
- TC-PH3-011-2-1: the per-department current cost equals the sum of active employees' basic salaries in seed data (AC1).
- TC-PH3-011-2-2: the total row equals the sum of the department rows for current cost and gap cost (AC1).
- TC-PH3-011-2-3: a user without OrgManage gets forbidden (AC3).
- TC-PH3-011-2-4: the page renders the illustrative label in English and Arabic (AC2).
- TC-PH3-011-2-5: the full suite stays green (gate).

Status: implemented (PlanRow.CurrentCost, totals row on /HeadcountPlan; tests HeadcountPlanTests TC-PH3-011-2-1 and 2-2, TC-PH3-011-2-3 via NeedsOrgManage, TC-PH3-011-2-4 by page review EN/AR, TC-PH3-011-2-5 is the full gate). Live 2026-12-01.

## Explicitly out of this batch
- US-PH3-010 / US-PH3-011 forecasting and scenarios: deferred (ENT-006).
- US-PH2-019 new fixed report types: owner requirements needed.
- US-PH2-017 native mobile app: deferred/paid.
- PH1-010, PH1-011, PH1-013 (CI/staging items, Sprint S6): need a second free Render service and a Neon staging branch; flagged to Main before any work.
- NEW-10 (.NET 10 upgrade): last sprint S9, not started before the others.
