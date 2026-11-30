# Batch A6: SLA reminder and escalation defaults ON (stories written first)

Epic: Approval workflows. Feature: SLA reminders and escalation (US-PH3-007, NEW-06). Sprint: S5.
Decision: Ahmed answered "1" (yes) on 2026-11-30 16:02 to "turn on the default approval reminders (24 working hours reminder, 48 escalation) in all companies". Source: the owner's WhatsApp reply, checked in the phone log. Illustrative defaults, not final. Not legally validated.

## Story NEW-06b: default reminder and escalation hours are on
As an HR admin, I want pending approvals to be reminded after 24 hours and escalated after 48 hours by default, so that requests do not stall, and I can change or switch it off per request kind.

Acceptance criteria
1. AC1: For every request kind with no saved reminder setting, the effective reminder hours are 24. With no saved escalation setting, the effective escalation hours are 48.
2. AC2: A saved value always wins. Saving 0 stores an explicit "off" and the feature stays off for that kind (it never falls back to the default).
3. AC3: The reminder and escalation jobs, the overdue report, the SLA analytics and the /Admin/Workflows page all use the same effective value (one shared rule).
4. AC4: Behaviour is unchanged otherwise: a reminder is an in-app notice to the pending approver, once per stage. Escalation only notifies the configured role (default HR Manager). It never approves or rejects.
5. AC5: No schema change and no new setting key. An absent key means the default. A company can switch it off per kind from /Admin/Workflows (step-up, audited, as today).
6. AC6: /Admin/Workflows shows the effective value and a label "default (24 h)" or "default (48 h)" when no value is saved, and the label "illustrative, not final".
7. AC7: The clock follows the existing SLA calendar setting. Gap kept: the clock counts whole days, not working hours of the day.

Test cases
- TC-NEW-06b-1: no saved settings gives reminder 24 and escalation 48 for every kind (AC1).
- TC-NEW-06b-2: save 0 for one kind: effective 0, and the kind is not reminded or escalated, other kinds keep the defaults (AC2).
- TC-NEW-06b-3: save 10: effective 10 (AC2).
- TC-NEW-06b-4: a request pending 25 hours with no saved settings gets exactly one reminder to the current approver, and a second run sends none (AC1, AC4).
- TC-NEW-06b-5: a request pending 49 hours gets exactly one escalation notice to the escalation role, and it stays pending (AC4).
- TC-NEW-06b-6: the overdue report and the analytics treat default hours as the limit (AC3).
- TC-NEW-06b-7: /Admin/Workflows renders "default" labels in English and Arabic (AC6).
- TC-NEW-06b-8: the full existing suite stays green (tests that assumed "off by default" are updated and listed in the report).

Status: implemented (shared rule ApprovalReminders.Effective, tests ApprovalSlaDefaultsTests TC-NEW-06b-1 to 6 and AC2; the TC-NEW-06b-7 label check is by page review, TC-NEW-06b-8 is the full gate). Also fixed stale text on /Admin/WorkflowDrafts that said the second-person rule was not built. Two older tests that assumed off by default were updated to save an explicit 0.
