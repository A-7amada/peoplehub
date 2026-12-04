# PeopleHub: Employee Missions (المأموريات)

Epic: Attendance. Feature: Missions. Sprint: M1 (single sprint, 6 stories).
Problem: an employee on an official mission has no clock-in/out, so attendance marks the day Absent and payroll deducts it.
Defaults below are configurable settings and can change after Ahmed's answers (marked [Q1-Q4]).

## Settings (AppSetting, per company)
- Mission.ApprovalChain = Manager > HR [Q1]
- Mission.AllowancePerDay = 0 (off) [Q2]
- Mission.AllowRetroactiveByHr = true, audited, blocked in a locked period [Q3]
- Mission.AllowHalfDay = true [Q4]
- Mission.CountsAsOvertime = false

## Stories

### MIS-001 Request a mission
As an employee I request a mission (from/to dates, destination, purpose, optional half-day, optional attachment) so my absence from the office is official.
Acceptance:
1. Fields required: dates, destination, purpose. End >= start. Hire date <= start.
2. Request goes through the configured approval chain (WorkflowService), status Pending.
3. Cannot overlap an approved or pending mission, or approved leave, for the same employee.
4. Manager and HR see it in their approval inbox; the employee gets notifications.
5. AR and EN labels, RTL correct.

### MIS-002 Approve / reject / cancel
As a manager/HR I approve or reject; the employee can cancel a pending one; HR can cancel an approved one with a reason.
Acceptance: segregation (cannot approve own mission); missing approver step is skipped as "auto approved by system" per existing product rule; every step audited; cancelling an approved mission restores normal absent logic for those days.

### MIS-003 Attendance treats mission days as present
Acceptance:
1. SummariesAsync and MonthAsync count an approved mission working day as present, not absent, not late; new status label "On mission" (في مأمورية).
2. Weekends and holidays inside the range are not counted as working days.
3. If the employee also has real clock-in/out on that day, the real times are kept and no lateness is applied.
4. Daily list, monthly view, dashboard "present" count and attendance report show the mission; report gets a "Mission days" column.
5. Auto-absent job (Platform.cs) skips mission days.
6. Half-day mission: the other half follows the normal rules.

### MIS-004 Payroll: no absence deduction
Acceptance:
1. Mission days never enter AbsentDays, so AbsenceDeduction is 0 for them.
2. Payroll line shows MissionDays (snapshot stored with the run, so old runs do not change).
3. If Mission.AllowancePerDay > 0, an allowance line = days x amount appears, taxable per existing pack; default 0 means no line.
4. Mission days do not generate overtime unless CountsAsOvertime is on.
5. Payroll anomaly "AbsentDays" no longer fires for mission days.

### MIS-005 HR retroactive entry
As HR I enter or approve a mission after the fact for an employee (reason required).
Acceptance: allowed only if the setting is on; blocked when AttendancePeriodLock exists for the month or payroll for it is Published; audit entry with actor and reason; permission required (AttManage).

### MIS-006 Reporting, audit, permissions
Acceptance: mission list/export (Excel/CSV/PDF) with filters (employee, department, date, status); new permission keys (Mission.Request, Mission.Approve, Mission.Manage) seeded for existing roles; tenant isolation and RLS apply (new table gets company id and policy); data migration is additive only (needs the owner migration step on production).

## Test cases
TC-MIS-001-1 Employee requests a 3-day mission: Pending, manager notified.
TC-MIS-001-2 End before start: rejected with err.required.
TC-MIS-001-3 Overlap with approved leave: rejected. Overlap with another mission: rejected.
TC-MIS-001-4 Start before hire date: rejected.
TC-MIS-002-1 Manager then HR approve: status Approved. Reject at step 1: Rejected.
TC-MIS-002-2 Employee cannot approve own mission.
TC-MIS-002-3 No manager exists: step auto approved by system, goes to HR.
TC-MIS-002-4 Cancel approved mission by HR: days become Absent again in summary.
TC-MIS-003-1 Approved mission Mon-Wed, no punches: AbsentDays 0, PresentDays 3.
TC-MIS-003-2 Mission spanning Fri/Sat weekend: only working days counted.
TC-MIS-003-3 Mission over a public holiday: holiday not counted as working.
TC-MIS-003-4 Mission day with real late check-in: no lateness penalty, times kept.
TC-MIS-003-5 Half-day mission with no punch for the other half: other half follows normal rule (documented expected result).
TC-MIS-003-6 Pending or rejected mission: day still Absent.
TC-MIS-003-7 Auto-absent job does not create an Absent record on a mission day.
TC-MIS-003-8 MonthAsync shows "On mission", IsAbsent false.
TC-MIS-004-1 Payroll for month with 3 mission days: AbsenceDeduction 0, net equals no-absence net.
TC-MIS-004-2 Without mission the same employee: deduction 3 x daily (regression of existing behavior).
TC-MIS-004-3 Allowance 100/day, 3 days: allowance line 300, snapshot stored; with 0 no line.
TC-MIS-004-4 Mission cancelled after payroll draft: recalculation restores deduction; a Published run is unchanged (snapshot).
TC-MIS-004-5 Anomaly AbsentDays not raised for mission days.
TC-MIS-005-1 HR retro entry in open month: works, audited. In locked period or published payroll: blocked.
TC-MIS-005-2 Setting off: retro entry refused.
TC-MIS-005-3 Non-HR user: forbidden.
TC-MIS-006-1 Company A user cannot see company B missions (two-company test, plus RLS as non-owner role).
TC-MIS-006-2 Export contains filtered rows only; AR/EN headers.
TC-MIS-006-3 Migration applies on a Neon scratch branch as owner; app starts as non-owner role with no pending migration error (TC-NEW-10-8 guard).
TC-MIS-006-4 Role regression: employee/manager/HR/payroll/finance/CEO menus and permissions unchanged except new mission entries.

## Definition of done
Code + tests green in full gate, CI on exact SHA, staging deploy + smoke including a mission scenario, docs/TRACEABILITY updated, then production only on Ahmed's go (owner migration with fresh backup first).
