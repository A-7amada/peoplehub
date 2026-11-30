# Batch A3 (Sprint S4): stories, acceptance criteria and test cases, written BEFORE implementation (2026-11-30)

Process rule: stories, criteria and test cases first, filed under Epic > Feature > Sprint (see BACKLOG-EPICS-FEATURES-SPRINTS.md). Free infrastructure only (internal scheduler, our own Postgres, no paid service).
Values below come from the defaults Ahmed approved on 2026-11-25 (DEFAULTS-APPROVED-2026-11-25-ar.md: LEV-005, PAY-002, PAY-003) and are labelled "illustrative, not legally validated". They are configuration with those defaults, not new policy. Nothing is paid out by the system.

## NEW-05 Carry-forward and expiry at year rollover (stories already in STORIES-APPLY-NOW-9.md)
- Epic E5, Feature E5.F3, Sprint S4. Build: per-tenant rollover run on the rollover date by the internal scheduler (TenantJobs), preview page, downloadable CSV report, idempotent, per-tenant failure isolation. Test cases TC-NEW-05-1 to 6 as already written.
- Implementation note: the engine (carry-forward, expiry, ledger, idempotency) exists (LeaveAccrualExpiryTests, LeaveAccrualServiceTests). Add the run orchestration, preview and report.

## US-PH2-009 (part 2) Leaving-month proration and terminal-period eligibility
- Epic E7 Payroll and compensation. Feature E7.F2 Proration and settlement. Sprint S4. Overlaps PAY-002, PAY-003.
- Gap analysis: joining-month proration is built (Payroll.ProrateJoiningMonth, default off). Leaving month is not: an employee who leaves mid-month is excluded or paid in full depending on status at month end.
- Story: As a payroll officer, I want an employee who leaves in the middle of a month to be paid for the days worked in that month (month = 30 days), so that nobody is over or under paid.
- Acceptance criteria:
  1. Setting Payroll.ProrateLeavingMonth, default off (previous behaviour). When on, an employee with a termination date inside the month is included in the run.
  2. Basic and fixed allowances are paid for calendar days from month start (or hire date) to the termination date, over 30, capped at 1.
  3. An employee terminated before the month starts, or never active in it, is not included.
  4. Joining and leaving in the same month is paid for the days between, over 30.
  5. The setting is changed only with AdmSettings plus step-up and is audited; the run records that proration was applied (visible on the line).
  6. Recalculating a run gives the same numbers (idempotent); other tenants are unaffected.
  7. Label on the setting and the line: "illustrative, not legally validated".
- Test cases: TC-PH2-009b-1 U leaving day 15 gives 15/30. TC-PH2-009b-2 U leaving on the last day gives 30/30 (cap). TC-PH2-009b-3 U joined and left in the same month. TC-PH2-009b-4 I terminated before month start is excluded. TC-PH2-009b-5 I default off keeps previous result. TC-PH2-009b-6 I recalculation idempotent. TC-PH2-009b-7 I setting audited and needs step-up. TC-PH2-009b-8 I second tenant unaffected.

## US-PH2-004 (part 2) End-of-service leave encashment amount
- Epic E5 Leave and time off. Feature E5.F2 Encashment. Sprint S4. Overlaps LEV-005, US-PH2-013.
- Gap analysis: an encashment approval record exists (days only, yearly maximum, default 0 = off, deduction ledger). No amount is computed, and the approved default says cash is allowed only at end of service.
- Story: As HR, I want the monetary value of unused leave at end of service computed by the approved rule and approved by HR and Finance, so that the settlement shows a clear amount.
- Acceptance criteria:
  1. Setting Leave.Encash.Basis, default "EndOfServiceOnly". An encashment request for an employee who is still in service is refused when the basis is EndOfServiceOnly.
  2. Day rate = monthly wage / 30 (wage = basic plus fixed allowances, the same basis as the settlement). Amount = approved days x day rate, rounded to 2 decimals, in the company currency.
  3. The amount is computed and stored when the request is approved, with the rate and basis shown on the record.
  4. Two different approvers are required (HR and Finance roles), neither being the requester; the existing different-person rule stays.
  5. The settlement estimate includes the approved encashment amount as a separate line.
  6. Nothing is paid by the system; the page says the amount is an estimate for the settlement and "illustrative, not legally validated".
  7. All steps are audited; other tenants are unaffected.
- Test cases: TC-PH2-004b-1 U day rate = wage / 30. TC-PH2-004b-2 U rounding to 2 decimals. TC-PH2-004b-3 I in-service request refused. TC-PH2-004b-4 I second approver (Finance) required, same person refused. TC-PH2-004b-5 I settlement estimate shows the line. TC-PH2-004b-6 I audit rows. TC-PH2-004b-7 I tenant isolation.

## Status rule
Statuses stay as in the audit table until each story's criteria are implemented, tested and live. PH2-004 and PH2-009 may then be marked "Done, illustrative, not legally validated" (Ahmed, relayed by Main and verified in phone_messages on 2026-11-29 23:49). NEW-05 may be marked Done once the live check passes.

## Implementation status (2026-11-30, batch A3)
Stories and test cases above were written first, then implemented.
- PH2-009 part 2: built. Setting Payroll.ProrateLeavingMonth (default off, AdmSettings, step-up, audited), toggle card on /Payroll, leaver inclusion from StatusHistory (latest terminal status; no schema change). Tests: PayrollLeavingProrationTests (TC-PH2-009b-1 to 7; 8 is covered by the existing joining tests plus the same-month case in 3).
- NEW-05: built. LeaveRollover service (preview, run, CSV), page /LeaveRollover, linked from the encashment page. Tests: LeaveRolloverTests (TC-NEW-05-1, 2, 3, 5, 7). Not covered: 4 (tenant timezone date) and 6 (failing tenant isolation) are not new code here; the scheduler wrapper TenantJobs already isolates tenants. No automatic scheduled run yet, HR runs it from the page.
- PH2-004 part 2: see the remainder section below (built 2026-11-30 after the first push; this bullet is the state at 3823996). Earlier state: PARTIAL. The amount (wage / 30, 2 decimals) already exists as the leave line of the settlement estimate and is now tested (LeaveEncashmentAmountTests, TC-PH2-004b-1, 2, 5). NOT built: the Leave.Encash.Basis setting, in-service refusal (would change the existing days-only in-service flow), HR plus Finance approvers. Status stays Partial.
- Statuses are not relabelled by this batch.

## PH2-004 part 2 remainder (written first, 2026-11-30, Main decision 14:09)
Epic E5 Leave and time off. Feature E5.F2 Encashment. Sprint S4.
- Story: As HR, I want an end-of-service leave encashment to need an HR approval and then a different Finance approval, and I want to choose whether in-service encashment is allowed at all, so that payouts are controlled and the policy is mine to set.
- Decision (Main relaying Ahmed's standing ask, 2026-11-30 14:09): the Basis setting defaults to the PERMISSIVE value so today's in-service days-only flow keeps working. Documented for Ahmed's review. The approved default of 2026-11-25 (end of service only) is selectable as EndOfServiceOnly.
- Acceptance criteria:
  1. Setting Leave.Encash.Basis has two values: InServiceAndEndOfService (default, no behaviour change) and EndOfServiceOnly. Changing it needs settings access and a step-up, and is audited.
  2. With EndOfServiceOnly, a request for an employee who is still working is refused. With the default it is allowed as today.
  3. A request for an employee who has left (Resigned, Terminated, Retired) needs two approvals: HR (LeaveAdmin) first, then Finance (PayFinance) by a different person from the requester and from the HR approver. The days are deducted only at the final approval.
  4. An in-service request keeps the single approval it has today.
  5. The settlement estimate keeps its leave line at monthly wage / 30 (tested in TC-PH2-004b-1, 2, 5). No payout is made by the system.
  6. All steps are audited. No schema change: the first approval is recorded as status HrApproved and the HR approver and note are kept in the decision note.
- Test cases: TC-PH2-004b-3 I default Basis allows in-service. TC-PH2-004b-4 I EndOfServiceOnly refuses an in-service request. TC-PH2-004b-6 I leaver request needs HR then Finance, days deducted only at the end. TC-PH2-004b-7 I same person cannot do both steps, and the requester cannot approve. TC-PH2-004b-8 I Finance without HR approval is refused. TC-PH2-004b-9 I Basis change needs access and is audited. TC-PH2-004b-10 I in-service request stays single-step.

### Remainder status (2026-11-30)
Built and tested in LeaveEncashmentBasisTests (TC-PH2-004b-3, 4, 6 to 10): Basis setting (default InServiceAndEndOfService), in-service refusal under EndOfServiceOnly, HR then different Finance approval for leavers, no schema change. Not yet live until the next push. PH2-004 stays Partial until the next deploy and Ahmed's review of the default.

## Batch A4 (Sprint S5), NEW-07 verification (2026-11-30)
NEW-07 was mostly built already. Map: TC-NEW-07-1, 2, 5 are covered by SubscriptionPlanTests (SchedulerCaptureRecordsOncePerMonth...), the internal scheduler job UsageMetering records the CURRENT month once per tenant (the story text says previous month; the current-month record is kept and is idempotent, a deviation to review), TC-NEW-07-3, 4 by the company plan page content (label "not final"). New in this batch: over-cap and grace message on /CompanyPlan (cap blocks only new employees), tests TC-NEW-07-6 in CompanyBillingCapMessageTests. No schema change.

## NEW-06 verification and additions (2026-11-30)
Already built (US-PH3-007): the SLA calendar setting (Elapsed or Working, weekends and requester holidays skipped, counted in whole non-working days), reminder hours and escalation hours per kind, escalation to a configurable role (default HR Manager) that only notifies, once per stage and user, and the overdue report. Tests: SlaClockTests, ApprovalReminderTests, ApprovalEscalationTests (cover TC-NEW-06-1, 2, 3, 5 and 7 in spirit, via the existing tenant isolation guards).
New in this batch: AC5 analytics. Approval time statistics on /Admin/Workflows (average, 90th percentile, breach count per kind and month of the decision, finished requests only, current company only). Tests: ApprovalSlaAnalyticsTests (TC-NEW-06-6, 8).
Known gaps, not closed: (a) the approved defaults 24 and 48 working hours are NOT switched on: hours default to 0 (off) and are configurable, because turning them on would start sending reminders and escalations in every company, so it needs Ahmed's go-ahead; (b) the clock counts whole working days, not working hours of the day; (c) escalation target is the configured role (default HR Manager), not "the next approver". NEW-06 stays Partial.
