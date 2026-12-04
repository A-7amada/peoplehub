# Batch A5 stories (written before code, 2026-11-30)
Illustrative, not legally validated. Epics > Features > Sprints.

## US-PH3-008 part 3: second-person publish rule
- Epic E10 Workflow and approvals. Feature E10.F3 Workflow change control. Sprint S5.
- Gap: the audit row for US-PH3-008 lists "second-person publish rule" as missing. Draft and publish exist (WorkflowDrafts). Today the person who edited a draft can publish it.
- Story: As an owner, I want an option that a workflow change must be published by someone other than the people who edited the draft, so that no single admin can change approval routing alone.
- Decision for the default: OFF (no behaviour change). The setting Workflow.PublishSecondPerson is configurable. Recorded for Ahmed's review.
- Acceptance criteria:
  1. Setting Workflow.PublishSecondPerson (default off). Changing it needs the workflow admin permission and a step-up, and is audited.
  2. When on, publishing a draft is refused if the publisher is the draft creator or the last editor.
  3. When on, a different workflow admin can publish, and the audit row names the draft author and the publisher.
  4. When off, behaviour is exactly as today.
  5. The draft page shows the rule state and, when on and the viewer is the author, that someone else must publish.
- Test cases: TC-PH3-008c-1 I default off, author can publish. TC-PH3-008c-2 I on, author refused. TC-PH3-008c-3 I on, last editor refused even if not the creator. TC-PH3-008c-4 I on, a different admin publishes and the audit names both. TC-PH3-008c-5 I setting change needs access and is audited.
- Not in this part: scheduled (effective-dated) publish. It stays open (owner decision on how the schedule should apply to requests in flight).

## S6 items touched in batch A5 (status, honest)
- NEW-08 (per-story test-case document): PARTIAL. UPDATE 2026-12-04: AC2 and AC3 built. scripts/gen-test-cases-by-epic.py generates docs/TEST-CASES-BY-EPIC.md in Epic > Feature > Sprint order from the backlog structure file (69 stories, each once), with a last-gate line (AC4); TestCaseDocumentTests now checks story order and existing class names for it (TC-NEW-08-1, TC-NEW-08-2, TC-NEW-08-3). Criterion-to-test mapping (AC1) is still story level, so NEW-08 stays Partial. Earlier note follows. Built AC3 in part: TestCaseDocumentTests fails the build when a test class named in docs/TEST-CASES-PER-STORY.md does not exist (TC-NEW-08-2). NOT built: criterion-to-test mapping (AC1), Epic > Feature > Sprint ordering of that document (AC2, TC-NEW-08-3), the generator script (TC-NEW-08-1), last-gate counts in the document (AC4).
- NEW-09 (onboarding smoke runbook): PARTIAL. UPDATE 2026-12-04: script built (scripts/onboarding-smoke.cjs, AC2, AC3 except tenant creation, employee save and tenant suspension, which need the platform staff login and stay manual; AC4 cleanup cancels the smoke leave only). OnboardingSmokeDocsTests covers TC-NEW-09-3 and the step list. Earlier note follows. Runbook written (docs/ONBOARDING-SMOKE-RUNBOOK.md, AC1, AC4, AC5). NOT built: the automated script (AC2, AC3, TC-NEW-09-1, 2).
- PH1-010, PH1-011, PH1-013: not started in this batch (they need GitHub Actions workflows, a second free Render service and Neon branch; to be taken in the next batch with stories first).
