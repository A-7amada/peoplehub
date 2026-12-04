# PeopleHub remote work (العمل عن بعد): gap analysis, stories, test cases (2026-12-04)
DECISIONS APPROVED by Ahmed (voice, 2026-12-04 22:49). Docs only. Assumes PeopleHub (Ahmed's wording "خيار", next to missions). Based on main as of 2026-12-04 22:45.

## Gap analysis
| Area | Exists | Missing |
|---|---|---|
| Attendance | AttendanceRecord (check-in/out, Source Manual/Fingerprint/MobileApp), self CheckIn/CheckOut in web, Shift (flexible), late/overtime rules per employment type, period lock, corrections with approval | No work location on a record. A remote day is either a manual entry or looks like absence if no check-in |
| Missions (just shipped) | Approvable MissionRequest, manager then HR, counts as present, payroll-safe, settings, export | Missions are business travel with optional allowance. Remote work is a different thing: no allowance, no destination, normally recurring |
| Remote/WFH/hybrid | Nothing in code, BRD or backlog (searched remote, WFH, hybrid, work from home) | Whole feature |
| Payroll | Absence deduction derived from attendance | Remote days must never create deductions or allowances |
| Leave/holidays/weekends | Weekend Fri/Sat, holidays, leave overlap checks | Overlap rules remote vs leave/mission |

## Epic E6 Attendance and overtime: "Remote work"
### Feature F-RW.1 Remote work policy (per company, configurable)
- US-RW-001 Policy settings. Admin sets: remote enabled (default off), max remote days per month (default 4), allowed employment types, approval needed (default yes), notice days (default 1), same-day request allowed (default off), proof rule (check-in/out required, default yes), overtime on remote days (default on, same rules). AC: values validated, audited, per tenant; changing policy does not alter approved requests. TC: invalid values refused; audit row; tenant isolation.
- US-RW-002 Per-employee eligibility override by HR (e.g. a fully remote role) with reason. AC: audited; overrides cap.
### Feature F-RW.2 Remote work requests
- US-RW-003 Employee requests remote days (single, range, or weekly pattern e.g. Sun+Tue until a date), optional reason. AC: approval chain manager then HR configurable like missions (reuse Approvable and workflow kind "Remote"); cap per month enforced at request and at approval; no overlap with approved leave, mission or another remote request; not on holidays/weekends; cancel before the day by employee, after approval by manager/HR with reason; AR/EN. TC: cap exceeded refused; overlap with leave/mission refused; pattern expands to dates; cancel restores cap; SLA/escalation and delegation apply.
- US-RW-004 HR retroactive entry with mandatory reason and audit, blocked when attendance period locked or payroll Finalized/Paid (same guards as missions).
### Feature F-RW.3 Attendance behaviour
- US-RW-005 Remote check-in/out. On an approved remote day the employee checks in/out from the web app with Source = Remote (new enum value, additive). AC: late/early/overtime use the normal shift rules; record shows "Remote"; no check-in means Absent as usual (remote is a work place, not an excuse); on a non-approved day a check-in from outside is recorded as normal (policy decides, see decision 2).
- US-RW-006 Views and reports. Attendance month/daily board, dashboard "remote today", attendance report column "Remote days", manager team calendar. AC: counts match records; export CSV/Excel includes work mode; privacy: employees see only own, managers their team.
- US-RW-007 Payroll neutrality. AC: remote days create no deduction, no allowance, no change to net versus the same day on site (test with same inputs); trace/payslip unaffected.
### Feature F-RW.4 Optional controls (off by default)
- US-RW-008 Location proof mode per company: None (default) / IP allowlist / GPS. AC: admin picks one mode; mode changes audited; with None nothing is collected; in other modes the result is stored on the attendance record as Verified / Unverified / Not checked and shown to HR; unverified never blocks check-in (decision 2) and never creates a deduction.
- US-RW-008a IP allowlist: admin lists allowed IPs/CIDR ranges per company; check-in IP compared server-side behind the existing ProxyHeaders handling; only match/no-match is stored, not the raw IP (or raw IP kept for a configurable 30 days, default off). TC: match, no match, spoofed forwarded header ignored, IPv6, empty list.
- US-RW-008b GPS (opt-in, off by default). AC: company-level switch plus each employee's explicit consent screen (AR/EN) before first use, consent stored with date and revocable; location read only at the moment of check-in/out, never in background or continuously; stored as coarse result (within allowed radius yes/no, distance band) not raw coordinates by default; optional raw coordinates retained only if the company enables it, with retention default 30 days then purged by a job; HR sees result only, access to raw coordinates needs a separate permission and is audited; employee can see what was recorded about them; refusal of permission falls back to Unverified, not blocked; disclosed in privacy notice; excluded from exports unless permission. Needs HTTPS and browser geolocation permission. TC: no consent = no read; consent revoke stops collection; purge after retention; no background collection (no API call outside check-in); HR without permission cannot see raw coordinates; tenant isolation; accuracy too low gives Unverified.
  Privacy note: location of employees is personal data. Egypt's Personal Data Protection Law (Law 151 of 2020) expects a stated purpose, minimum data and consent. This is not legal advice; mark GPS "experimental, needs legal review" like the payroll items.
- US-RW-009 Notifications: request decided, reminder the evening before, manager digest of who is remote tomorrow.

## Test case summary (to write as TC-RW-001..)
Policy: default off hides menus; validation; audit. Requests: cap, overlap with leave/mission/remote, holiday/weekend, pattern, notice days, same-day rule, cancel. Approval: manager then HR, rejection frees cap, delegation, SLA. Attendance: remote check-in late/overtime, no check-in absent, locked period guard, source stored. Payroll: remote day equals on-site day net. Reports/exports counts. Isolation: tenant and employee privacy. Migration: Sqlite + Postgres additive, RLS policy on new table.

## Architecture decisions (APPROVED by Ahmed 2026-12-04 22:49)
1. New RemoteWorkRequest entity next to MissionRequest, shared Approvable.
2. Check-in with no approved request: allowed and flagged for HR.
3. Monthly quota default 4, configurable.
4. Both ways to request: individual days, or a recurring weekly pattern with an end date (expanded to dated rows, each cancellable).
5. Location proof configurable per company: none / IP allowlist / GPS, GPS opt-in and off by default with the privacy rules in US-RW-008b.
6. Approval chain manager then HR.
7. Product: PeopleHub.
Sprint proposal: S15 policy + requests (days and pattern) + approval; S16 attendance source + views + payroll neutrality tests; S17 location proof (IP allowlist, then GPS with consent and retention job) + notifications. Each: tests, staging, production on his go.
